using System.Text.Json;
using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Auth;
using ID_Indetails.api.Business.Billing;
using ID_Indetails.api.Business.Clients;
using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Business.Company;
using ID_Indetails.api.Business.Employees;
using ID_Indetails.api.Business.Expenses;
using ID_Indetails.api.Business.Finance;
using ID_Indetails.api.Business.Execution;
using ID_Indetails.api.Business.Projects;
using ID_Indetails.api.Business.WorkEntries;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Request.Billing;
using ID_Indetails.api.DTO.Request.Files;
using ID_Indetails.api.DTO.Request.Projects;
using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.DTO.Response.Expenses;
using ID_Indetails.api.DTO.Response.Finance;
using ID_Indetails.api.DTO.Response.Projects;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Activity.Abstraction;
using ID_Indetails.api.Repositories.Auth.Abstraction;
using ID_Indetails.api.Repositories.Clients.Abstraction;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Company.Abstraction;
using ID_Indetails.api.Repositories.Execution.Abstraction;
using ID_Indetails.api.Repositories.Expenses.Abstraction;
using ID_Indetails.api.Repositories.Labour.Abstraction;
using ID_Indetails.api.Repositories.Projects.Abstraction;
using ID_Indetails.api.Repositories.Reports.Abstraction;
using ID_Indetails.api.Repositories.WorkEntries.Abstraction;
using ID_Indetails.api.Services.Auth.Abstraction;
using ID_Indetails.api.Services.Billing.Abstraction;
using ID_Indetails.api.Services.Portal.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Files.Abstraction;
using ID_Indetails.api.Services.MoneySummaries.Abstraction;
using ID_Indetails.api.Services.MoneySummaries.Implementation;
using ID_Indetails.api.Services.Projects.Abstraction;
using ID_Indetails.api.Services.WorkEntries.Implementation;

namespace ID_Indetails.api.Services.Projects.Implementation;

/// <summary>Projects of the caller's visible domains. Projects of any other domain read as not found.</summary>
public sealed class ProjectService(
    ICurrentUser currentUser,
    IPermissionService permissions,
    IProjectRepository projects,
    IClientRepository clients,
    IUserRepository users,
    IExpenseRepository expenses,
    IWorkEntryRepository entries,
    ICompanyRepository company,
    IMoneyRollupService moneyRollups,
    IReportRepository reports,
    IActivityEventRepository activity,
    IProjectNotifier notifier,
    IPortalAccessService portalAccess,
    IPortalPublishingService portalPublishing,
    ISiteTeamRepository siteTeams,
    IProjectDepartmentRepository departments,
    ILabourRepository labour,
    IProjectTypeRepository projectTypes,
    IWorkItemRepository workItems,
    IUnitOfWork unitOfWork,
    IProfitFloor floor,
    IFileClaims fileClaims,
    IClock clock) : IProjectService
{
    private const string NotFoundMessage = "Project not found.";
    public const int ListSparkWeeks = 8;
    public const int ListContributors = 4;
    public const int SiteTeamShown = 5;

    public async Task<PagedResponse<ProjectSummaryResponse>> ListAsync(ProjectListQuery query, CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(cancellationToken);
        // whoever sorts by hours may see them on every project the list can hold
        IReadOnlyList<string> businesses = query.Domain is { } asked ? [asked] : actor.VisibleBusinesses;
        if (query.Sort == ProjectSort.Hours && !businesses.All(actor.SeesHoursOf))
        {
            throw new ForbiddenException(ErrorCodes.Forbidden, "Sorting projects by hours needs work_entry:view_all, or site_hours:view for sites.");
        }

        var period = OpenPeriodOf(query.Year, query.Quarter);
        if (period is { } future && future.From > clock.CompanyToday)
        {
            // Nothing can have been open during a period that hasn't started.
            return new PagedResponse<ProjectSummaryResponse>([], query.Page, query.PageSize, 0);
        }

        var search = SearchOf(actor, query, period, query.Page, query.PageSize);
        if (query.Owing)
        {
            // what is owed is worked out, not stored: find the projects first, then page and sort them as usual
            actor.Require(PermissionCodes.FinancialView);
            var matching = await projects.MatchingAsync(search, cancellationToken);
            search = search with { Ids = StillOwed(matching, await moneyRollups.LoadAsync(matching, cancellationToken)).Select(p => p.Id).ToList() };
        }

        var (items, total) = await projects.SearchAsync(search, cancellationToken);

        // One batched load of each kind for the whole page, never a query per project.
        var work = await ListWorkAsync(items.Where(p => actor.SeesHoursOf(p.DomainCode)).Select(p => p.Id).ToList(), cancellationToken);
        var rollup = actor.Has(PermissionCodes.FinancialView) ? await moneyRollups.LoadAsync(items, cancellationToken) : null;
        var teams = await SiteTeamsAsync(items, cancellationToken);
        var late = await workItems.LateCountsAsync(
            items.Where(p => p.DomainCode == DomainCodes.Execution && p.Status == ProjectStatus.Active).Select(p => p.Id).ToList(),
            clock.CompanyToday, cancellationToken);
        return new PagedResponse<ProjectSummaryResponse>(
            items.Select(p => ToSummary(p) with
            {
                Money = rollup?.ListMoney(p),
                Work = work.GetValueOrDefault(p.Id),
                Team = teams.GetValueOrDefault(p.Id),
                LateWorkTypes = late.GetValueOrDefault(p.Id),
            }).ToList(),
            query.Page,
            query.PageSize,
            total);
    }

    public async Task<ProjectListTotalsResponse> TotalsAsync(ProjectListQuery query, CancellationToken cancellationToken = default)
    {
        var actor = (await ActorAsync(cancellationToken)).Require(PermissionCodes.FinancialView);
        var period = OpenPeriodOf(query.Year, query.Quarter);
        IReadOnlyList<Project> matching = period is { } future && future.From > clock.CompanyToday
            ? []
            : await projects.MatchingAsync(SearchOf(actor, query, period, 1, int.MaxValue), cancellationToken);

        var rollup = await moneyRollups.LoadAsync(matching, cancellationToken);
        if (query.Owing)
        {
            matching = StillOwed(matching, rollup);
        }

        var client = matching.Where(p => p.BillingType == BillingType.Client).ToList();
        var inHouse = matching.Where(p => p.BillingType != BillingType.Client).ToList();
        decimal Sum(IEnumerable<Project> list, Func<ProjectFinance.Summary, decimal> of)
            => PeriodMoney.Round(list.Sum(p => of(rollup.Money(p.Id).Summary)));
        var priced = client
            .Select(p => new ProjectPriceResponse(p.Id, p.Title, p.StartDate, rollup.Money(p.Id).Summary.Revenue))
            .Where(p => p.Price > 0)
            .OrderBy(p => p.StartDate).ThenBy(p => p.ProjectId)
            .ToList();
        var prices = ProjectPrices.Of(priced.Select(p => p.Price).ToList());

        return new ProjectListTotalsResponse(
            matching.Count,
            client.Count,
            inHouse.Count,
            Sum(matching, s => s.Revenue),
            Sum(matching, s => s.Cost),
            Sum(client, s => s.Profit),
            Sum(inHouse, s => s.Cost),
            rollup.HasUnconverted(matching),
            new ProjectPricesResponse(prices.Average, prices.Deviation, prices.UsualFrom, prices.UsualTo, priced),
            PaymentRules.BaseCurrency);
    }

    private static List<Project> StillOwed(IEnumerable<Project> list, MoneyRollup rollup)
        => list.Where(p => ProjectBilling.IsOwed(rollup.Billing([p]).Owed)).ToList();

    /// <summary>Each Execution site's team (Design projects have none), in one load for the whole page.</summary>
    private async Task<IReadOnlyDictionary<long, SiteTeamResponse>> SiteTeamsAsync(IReadOnlyCollection<Project> items, CancellationToken cancellationToken)
    {
        var sites = items.Where(p => p.DomainCode == DomainCodes.Execution).Select(p => p.Id).ToList();
        if (sites.Count == 0)
        {
            return new Dictionary<long, SiteTeamResponse>();
        }

        var staff = (await siteTeams.StaffAsync(sites, cancellationToken)).ToLookup(r => r.ProjectId);
        return sites.ToDictionary(id => id, id =>
        {
            var people = staff[id].ToList();
            return new SiteTeamResponse(people.Take(SiteTeamShown).Select(r => new PersonRefResponse(r.UserId, r.Name)).ToList(), people.Count);
        });
    }

    private ProjectSearch SearchOf(UserAccess actor, ProjectListQuery query, (DateOnly From, DateOnly To)? period, int page, int pageSize)
        => new(
            actor.VisibleDomains,
            query.Search?.Trim(),
            query.Status,
            query.ClientId,
            query.BillingType,
            query.Domain,
            page,
            pageSize,
            query.OwnerId,
            period is { } open ? new OpenPeriod(clock.CompanyDayStartUtc(open.From), open.To) : null,
            query.Sort,
            ExcludeArchived: query.ExcludeArchived);

    public async Task<ProjectResponse> GetAsync(long projectId, CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(cancellationToken);
        return await DescribeAsync(actor, projectId, cancellationToken);
    }

    public async Task<ProjectResponse> CreateAsync(CreateProjectRequest request, CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(cancellationToken);
        var domain = request.DomainCode ?? (actor.VisibleBusinesses.Count == 1 ? actor.VisibleBusinesses[0] : null)
            ?? throw new RequestValidationException(ErrorCodes.ValidationFailed, "domainCode", "Choose the domain the project belongs to.");

        if (!actor.CanSee(domain))
        {
            throw new ForbiddenException(ErrorCodes.Forbidden, "You can only create projects in a domain you work in.");
        }

        Throw(ProjectRules.CheckSetup(new ProjectRules.Setup(
            domain, request.BillingType, request.ClientId, request.Revenue, request.SupervisionRate)));
        // a Design price is written with financial:write; an Execution site's TVA still with financial:view
        var setsMoney = domain == DomainCodes.Design ? PermissionCodes.FinancialWrite : PermissionCodes.FinancialView;
        if ((request.Revenue is not null || request.TvaRate is not null) && !actor.Has(setsMoney))
        {
            throw new ForbiddenException(ErrorCodes.Forbidden, "Setting the customer payment or its TVA needs the permission to write project money.");
        }

        if (request.CfaPrice is not null && !actor.Has(PermissionCodes.FinancialView))
        {
            throw CfaPriceForbidden();
        }

        if (request.SupervisionRate is not null && !actor.Has(PermissionCodes.ProjectPricingManage))
        {
            throw new ForbiddenException(ErrorCodes.Forbidden, "Setting a site's supervision needs the permission to manage pricing.");
        }

        if (request.LabourDefaults is not null)
        {
            if (domain != DomainCodes.Execution)
            {
                throw new RequestValidationException(ErrorCodes.ValidationFailed, "labourDefaults", "Only Execution projects have labour defaults.");
            }

            if (!actor.Has(PermissionCodes.LabourReportManage))
            {
                throw new ForbiddenException(ErrorCodes.Forbidden, "Setting labour defaults needs the permission to manage labour reports.");
            }
        }

        if (domain == DomainCodes.Execution)
        {
            var chosen = request.StaffIds ?? [];
            Throw(SiteTeamRules.CheckStaff(chosen, await siteTeams.CandidatesAsync(chosen, cancellationToken)));
        }
        else if (request.StaffIds is { Count: > 0 })
        {
            throw new RequestValidationException(ErrorCodes.ValidationFailed, "staffIds", "Only Execution sites have staff overseeing them.");
        }

        var departmentIds = request.DepartmentIds ?? [];
        var chosenDepartments = await departments.CandidatesAsync(departmentIds, cancellationToken);
        Throw(ProjectDepartmentRules.CheckChosen(domain, departmentIds, chosenDepartments));

        await EnsureClientAsync(request.ClientId, domain, cancellationToken);
        await EnsureTypePickableAsync(request.ProjectTypeId, null, cancellationToken);
        var ownerId = request.OwnerId ?? actor.UserId;
        await EnsureOwnerAsync(actor, ownerId, domain, cancellationToken);

        var projectCode = request.ProjectCode is { } typed ? ProjectCodeRules.Clean(typed) : await NextCodeAsync(domain, cancellationToken);
        await EnsureCodeFreeAsync(domain, projectCode, null, cancellationToken);

        var now = clock.UtcNow;
        var project = new Project
        {
            DomainCode = domain,
            Title = request.Title.Trim(),
            ProjectCode = projectCode,
            BuildingCode = ProjectCodeRules.Clean(request.BuildingCode ?? ProjectCodeRules.BuildingCodeOf(request.Title)),
            Description = Clean(request.Description),
            Location = Clean(request.Location),
            ProjectTypeId = request.ProjectTypeId,
            AreaM2 = request.AreaM2,
            Icon = Clean(request.Icon),
            Tint = Clean(request.Tint) ?? ProjectColorRules.Pick(await projects.OpenProjectTintsAsync(domain, cancellationToken), Random.Shared),
            Status = ProjectStatus.Active,
            BillingType = request.BillingType,
            ClientId = request.ClientId,
            OwnerId = ownerId,
            StartDate = clock.CompanyToday,
            TargetDate = request.TargetDate,
            Revenue = request.Revenue ?? 0,
            // A site starts with no work price: agreeing a BOQ sets it.
            ProjectFee = domain == DomainCodes.Execution ? 0 : null,
            PermitsPrice = domain == DomainCodes.Execution ? 0 : null,
            SupervisionRate = domain == DomainCodes.Execution ? request.SupervisionRate ?? ExecutionPricing.DefaultSupervisionRate : null,
            // TVA is on what a client pays: internal work has none
            TvaRate = request.BillingType == BillingType.Client ? request.TvaRate ?? Tva.DefaultRate : 0,
            CfaPrice = request.CfaPrice is > 0 ? request.CfaPrice : null,
            CreatedAt = now,
            CreatedById = actor.UserId,
        };

        foreach (var staffId in (request.StaffIds ?? []).Where(_ => domain == DomainCodes.Execution))
        {
            project.Staff.Add(new ProjectStaff { UserId = staffId, AssignedAt = now, AssignedById = actor.UserId });
        }

        // the departments start in equal shares, which whoever sets the money adjusts
        var split = chosenDepartments.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList();
        var shares = ProjectDepartmentRules.EqualShares(split.Count);
        for (var i = 0; i < split.Count; i++)
        {
            project.Departments.Add(new ProjectDepartment { TeamId = split[i].Id, Share = shares[i], AddedAt = now, AddedById = actor.UserId });
        }

        if (project.BillingType == BillingType.Client)
        {
            project.PaymentChanges.Add(PaymentChange(
                domain == DomainCodes.Execution ? project.ProjectFee ?? 0 : project.Revenue, null,
                project.TvaRate, null, ProjectRules.AgreedAtStart, actor.UserId, project.SupervisionRate));
        }

        if (request.LabourDefaults is { } labour)
        {
            project.LabourDefaults.Add(new ProjectLabourDefault
            {
                EffectiveFrom = project.StartDate,
                Workers = labour.Workers,
                DailyPay = labour.DailyPay,
                Currency = PaymentRules.BaseCurrency,
                CreatedAt = now,
                CreatedById = actor.UserId,
            });
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        projects.Add(project);
        // someone else may have taken the code since it was checked
        if (!await unitOfWork.TrySaveChangesAsync(cancellationToken))
        {
            throw CodeTaken(projectCode);
        }

        activity.Add(ProjectEvent(project, ActivityEventKinds.ProjectCreated, actor.UserId));
        if (split.Count > 0)
        {
            departments.AddChange(new ProjectDepartmentChange
            {
                ProjectId = project.Id,
                Kind = ProjectDepartmentChangeKind.Created,
                After = ProjectDepartmentService.Snapshot(split.Select((d, i) => (d.Id, d.Name, shares[i]))),
                ChangedById = actor.UserId,
                ChangedAt = now,
            });
        }

        await notifier.CreatedAsync(project, actor.UserId, cancellationToken);
        if (project.Revenue > 0)
        {
            activity.Add(ProjectEvent(project, ActivityEventKinds.RevenueSet, actor.UserId, amount: project.Revenue));
        }

        if (request.LabourDefaults is { } defaults)
        {
            activity.Add(ProjectEvent(project, ActivityEventKinds.LabourDefaultsSet, actor.UserId,
                new { workers = defaults.Workers, previousWorkers = (int?)null, effectiveFrom = project.StartDate }, amount: defaults.DailyPay));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await DescribeAsync(actor, project.Id, cancellationToken);
    }

    public async Task<ProjectResponse> UpdateAsync(long projectId, UpdateProjectRequest request, CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(cancellationToken);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var project = await VisibleProjectForUpdateAsync(actor, projectId, cancellationToken);
        // only whoever sees the money sends it; the others' forms leave it out, and it stays
        if (request.CfaPrice is not null && !actor.Has(PermissionCodes.FinancialView))
        {
            throw CfaPriceForbidden();
        }

        if (request.OwnerId != project.OwnerId)
        {
            await EnsureOwnerAsync(actor, request.OwnerId, project.DomainCode, cancellationToken);
            activity.Add(ProjectEvent(project, ActivityEventKinds.ProjectOwnerSet, actor.UserId,
                new { ownerId = request.OwnerId, prevOwnerId = project.OwnerId }));
            project.OwnerId = request.OwnerId;
            await notifier.OwnerSetAsync(project, actor.UserId, cancellationToken);
        }

        // left out, the codes stay: the phone app and older callers don't send them
        if (request.ProjectCode is { } typed && ProjectCodeRules.Clean(typed) is var projectCode && projectCode != project.ProjectCode)
        {
            await EnsureCodeFreeAsync(project.DomainCode, projectCode, project.Id, cancellationToken);
            project.ProjectCode = projectCode;
        }

        if (request.BuildingCode is { } buildingCode)
        {
            project.BuildingCode = ProjectCodeRules.Clean(buildingCode);
        }

        project.Title = request.Title.Trim();
        project.Description = Clean(request.Description);
        project.Location = Clean(request.Location);
        // left out, the type and the area stay: the phone app and older callers don't send them; 0 clears them
        if (request.ProjectTypeId is { } typeId)
        {
            await EnsureTypePickableAsync(typeId > 0 ? typeId : null, project.ProjectTypeId, cancellationToken);
            project.ProjectTypeId = typeId > 0 ? typeId : null;
        }

        if (request.AreaM2 is { } area)
        {
            project.AreaM2 = area > 0 ? area : null;
        }

        project.Icon = Clean(request.Icon);
        // every project keeps a colour: left out, it stays
        project.Tint = Clean(request.Tint) ?? project.Tint;
        if (project.DomainCode == DomainCodes.Execution && request.TargetDate != project.TargetDate)
        {
            await FitWorkItemsAsync(project.Id, request.TargetDate, request.MoveWorkItems, cancellationToken);
        }

        project.TargetDate = request.TargetDate;
        if (request.CfaPrice is { } cfaPrice)
        {
            project.CfaPrice = cfaPrice > 0 ? cfaPrice : null;
        }

        if (request.StartDate is { } start && start != project.StartDate)
        {
            var weeks = await labour.ListWeeksAsync(project.Id, cancellationToken);
            Throw(ProjectRules.CheckStartDate(start, clock.CompanyToday, weeks.Count == 0 ? null : weeks.Min(w => w.Week.WeekStart)));
            // a site's first crew and day rate start with it, so the weeks it now has earlier open with them too
            if (start < project.StartDate && await labour.GetDefaultForUpdateAsync(project.Id, project.StartDate, cancellationToken) is { } first)
            {
                first.EffectiveFrom = start;
            }

            project.StartDate = start;
        }

        project.UpdatedAt = clock.UtcNow;
        activity.Add(ProjectEvent(project, ActivityEventKinds.ProjectUpdated, actor.UserId));

        if (!await unitOfWork.TrySaveChangesAsync(cancellationToken))
        {
            throw CodeTaken(project.ProjectCode);
        }

        await transaction.CommitAsync(cancellationToken);

        return await DescribeAsync(actor, project.Id, cancellationToken);
    }

    /// <summary>
    /// A site's work items stay inside its deadline: those that would end after a new one move to it when asked for, and
    /// the date is refused otherwise.
    /// </summary>
    private async Task FitWorkItemsAsync(long siteId, DateOnly? deadline, bool moveItems, CancellationToken cancellationToken)
    {
        var live = (await workItems.AllForUpdateAsync(siteId, cancellationToken)).Where(i => i.RemovedAt is null).ToList();
        Throw(WorkItemRules.CheckSiteDeadline(deadline, live.Select(i => new WorkItemRules.Dated(i.WorkType.Name, i.Deadline)).ToList(), moveItems));
        foreach (var item in live.Where(i => i.Deadline > deadline))
        {
            item.Deadline = deadline!.Value;
            item.StartsOn = item.StartsOn > item.Deadline ? item.Deadline : item.StartsOn;
        }
    }

    /// <summary>A type must exist; an archived one can't be newly picked, though a project that carries it keeps it.</summary>
    private async Task EnsureTypePickableAsync(long? typeId, long? currentTypeId, CancellationToken cancellationToken)
    {
        if (typeId is not { } id)
        {
            return;
        }

        var type = await projectTypes.GetAsync(id, cancellationToken);
        Throw(ProjectTypeRules.CheckPickable(type is not null, type?.ArchivedAt is not null, currentTypeId == id, "projectTypeId"));
    }

    private static ForbiddenException CfaPriceForbidden()
        => new(ErrorCodes.Forbidden, "Setting the CFA price needs the permission to see project money.");

    public async Task<NextProjectCodeResponse> NextCodeAsync(NextProjectCodeQuery query, CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(cancellationToken);
        var domain = query.Domain!;
        if (!actor.CanSee(domain))
        {
            throw new NotFoundException("Domain not found.");
        }

        var holder = query.Check is { } check && ProjectCodeRules.IsProjectCode(check)
            ? await projects.CodeHolderAsync(domain, ProjectCodeRules.Clean(check), query.ProjectId, cancellationToken)
            : null;
        return new NextProjectCodeResponse(
            await NextCodeAsync(domain, cancellationToken),
            holder is { } taken ? new ProjectCodeHolderResponse(taken.Id, taken.Title) : null);
    }

    public async Task<IReadOnlyList<ProjectColorResponse>> ColorsAsync(ProjectColorsQuery query, CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(cancellationToken);
        var domain = query.Domain!;
        if (!actor.CanSee(domain))
        {
            throw new NotFoundException("Domain not found.");
        }

        var open = await projects.OpenProjectColorsAsync(domain, cancellationToken);
        return ProjectColorRules.Palette
            .Select(c =>
            {
                var holder = open.FirstOrDefault(p => string.Equals(p.Tint.Trim(), c.Hex, StringComparison.OrdinalIgnoreCase));
                return new ProjectColorResponse(c.Name, c.Hex, holder.Id == 0 ? null : new ProjectCodeHolderResponse(holder.Id, holder.Title));
            })
            .ToList();
    }

    public async Task<ProjectResponse> SwapColorAsync(long projectId, SwapProjectColorRequest request, CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(cancellationToken);
        if (request.OtherProjectId == projectId)
        {
            throw new RequestValidationException(ErrorCodes.ValidationFailed, "otherProjectId", "Pick another project to swap colours with.");
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        // locked in the same order whoever swaps, so two swaps at once can't wait on each other
        var first = await VisibleProjectForUpdateAsync(actor, Math.Min(projectId, request.OtherProjectId), cancellationToken);
        var second = await VisibleProjectForUpdateAsync(actor, Math.Max(projectId, request.OtherProjectId), cancellationToken);
        if (first.DomainCode != second.DomainCode)
        {
            throw new BusinessRuleException(ErrorCodes.NotForThisDomain, "Colours are swapped between projects of the same business.");
        }

        if (!string.Equals(first.Tint, second.Tint, StringComparison.OrdinalIgnoreCase))
        {
            (first.Tint, second.Tint) = (second.Tint, first.Tint);
            var now = clock.UtcNow;
            foreach (var p in new[] { first, second })
            {
                p.UpdatedAt = now;
                activity.Add(ProjectEvent(p, ActivityEventKinds.ProjectUpdated, actor.UserId, new { change = "color" }));
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return await DescribeAsync(actor, projectId, cancellationToken);
    }

    public async Task<ProjectResponse> UpdateBillingAsync(
        long projectId,
        UpdateProjectBillingRequest request,
        CancellationToken cancellationToken = default)
    {
        // Replaces the revenue, so only someone who can see it may send it.
        var actor = (await ActorAsync(cancellationToken)).Require(PermissionCodes.FinancialView);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var project = await VisibleProjectForUpdateAsync(actor, projectId, cancellationToken);

        if (project.DomainCode == DomainCodes.Execution)
        {
            throw new BusinessRuleException(
                ErrorCodes.NotForThisDomain, "Execution projects are always client work; change their pricing instead.");
        }

        Throw(ProjectRules.CheckMoneyEditable(project.RevenueLockedAt is not null));
        // internal work has no payment; client work keeps the one it has, which is changed on its own
        var revenue = request.BillingType == BillingType.Internal ? 0 : project.Revenue;
        Throw(ProjectRules.CheckSetup(new ProjectRules.Setup(
            project.DomainCode, request.BillingType, request.ClientId, revenue, null)));
        Throw(ProjectRules.CheckClientChange(
            project.ClientId, request.ClientId, await projects.HasBillingRecordsAsync(project.Id, cancellationToken)));

        if (request.ClientId != project.ClientId)
        {
            await EnsureClientAsync(request.ClientId, project.DomainCode, cancellationToken);
            activity.Add(ProjectEvent(project, ActivityEventKinds.ProjectClientSet, actor.UserId,
                new { clientId = request.ClientId, prevClientId = project.ClientId }));

            // The previous client's contacts no longer follow the project in the client portal, and whoever follows it
            // next sees nothing published for them nor what was said with them.
            if (project.ClientId is not null)
            {
                await portalAccess.EndAllForProjectAsync(project.Id, project.DomainCode, project.ClientId, actor.UserId, cancellationToken);
                await portalPublishing.WithdrawForNewClientAsync(project.Id, clock.UtcNow, cancellationToken);
            }
        }

        if (revenue != project.Revenue)
        {
            activity.Add(ProjectEvent(project, ActivityEventKinds.RevenueChanged, actor.UserId, amount: revenue, prevAmount: project.Revenue));
            project.PaymentChanges.Add(PaymentChange(revenue, project.Revenue, 0, project.TvaRate, ProjectRules.MadeInternal, actor.UserId));
        }

        project.BillingType = request.BillingType;
        project.ClientId = request.ClientId;
        project.Revenue = revenue;
        if (request.BillingType == BillingType.Internal)
        {
            project.TvaRate = 0;
        }
        project.UpdatedAt = clock.UtcNow;

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await DescribeAsync(actor, project.Id, cancellationToken);
    }

    public async Task<ProjectResponse> UpdatePricingAsync(
        long projectId,
        UpdateProjectPricingRequest request,
        CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(cancellationToken);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var project = await VisibleProjectForUpdateAsync(actor, projectId, cancellationToken);

        if (project.DomainCode != DomainCodes.Execution)
        {
            throw new BusinessRuleException(ErrorCodes.NotForThisDomain, "Only Execution projects have a supervision rate.");
        }

        Throw(ProjectRules.CheckMoneyEditable(project.RevenueLockedAt is not null));
        var tva = request.TvaRate ?? project.TvaRate;
        var supervision = request.SupervisionRate ?? project.SupervisionRate;
        Throw(ProjectRules.CheckPaymentChanges(supervision != project.SupervisionRate || tva != project.TvaRate, "supervisionRate"));
        var before = await floor.BeforeAsync(project, cancellationToken);
        project.PaymentChanges.Add(PaymentChange(project.ProjectFee ?? 0, project.ProjectFee ?? 0,
            tva, project.TvaRate, request.Description.Trim(), actor.UserId, supervision, project.SupervisionRate));

        // A fraction (0.125 is 12.5%) goes in the payload: the amount columns keep 2 decimals.
        if (supervision != project.SupervisionRate)
        {
            activity.Add(ProjectEvent(project, ActivityEventKinds.SupervisionRateSet, actor.UserId,
                new { rate = supervision, prevRate = project.SupervisionRate }));
        }

        project.SupervisionRate = supervision;
        project.TvaRate = tva;
        project.UpdatedAt = clock.UtcNow;

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await floor.CheckAsync(before, BlockedChangeKind.Pricing, new BlockedRequest<UpdateProjectPricingRequest>(project.Id, request), cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await DescribeAsync(actor, project.Id, cancellationToken);
    }

    public async Task<ProjectResponse> UpdatePaymentAsync(
        long projectId,
        UpdateProjectPaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        var actor = (await ActorAsync(cancellationToken)).Require(PermissionCodes.FinancialWrite);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var project = await VisibleProjectForUpdateAsync(actor, projectId, cancellationToken);

        if (project.DomainCode == DomainCodes.Execution)
        {
            throw new BusinessRuleException(
                ErrorCodes.NotForThisDomain, "An Execution project's payment is its BOQ price, supervision and TVA; change those instead.");
        }

        Throw(ProjectRules.CheckMoneyEditable(project.RevenueLockedAt is not null));
        Throw(ProjectRules.CheckHasPayment(project.BillingType));
        var tva = request.TvaRate ?? project.TvaRate;
        Throw(ProjectRules.CheckPaymentChanges(request.Revenue != project.Revenue || tva != project.TvaRate, "revenue"));
        var before = await floor.BeforeAsync(project, cancellationToken);

        if (request.Revenue != project.Revenue)
        {
            var kind = project.Revenue > 0 ? ActivityEventKinds.RevenueChanged : ActivityEventKinds.RevenueSet;
            activity.Add(ProjectEvent(project, kind, actor.UserId, amount: request.Revenue, prevAmount: project.Revenue));
        }

        project.PaymentChanges.Add(PaymentChange(request.Revenue, project.Revenue, tva, project.TvaRate, request.Description.Trim(), actor.UserId));
        project.Revenue = request.Revenue;
        project.TvaRate = tva;
        project.UpdatedAt = clock.UtcNow;

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await floor.CheckAsync(before, BlockedChangeKind.Payment, new BlockedRequest<UpdateProjectPaymentRequest>(project.Id, request), cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return await DescribeAsync(actor, project.Id, cancellationToken);
    }

    public async Task<ProjectResponse> UpdateStaffAsync(long projectId, UpdateProjectStaffRequest request, CancellationToken cancellationToken = default)
    {
        var actor = await ActorAsync(cancellationToken);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var project = await VisibleProjectForUpdateAsync(actor, projectId, cancellationToken);
        if (project.DomainCode != DomainCodes.Execution)
        {
            throw new BusinessRuleException(ErrorCodes.NotForThisDomain, "Only Execution sites have staff overseeing them.");
        }

        Throw(SiteTeamRules.CheckStaff(request.StaffIds, await siteTeams.CandidatesAsync(request.StaffIds, cancellationToken)));

        // taken off keeps the row, so their past records still say who they were; put back reuses it
        var now = clock.UtcNow;
        var rows = await siteTeams.StaffForUpdateAsync(project.Id, cancellationToken);
        foreach (var row in rows)
        {
            var stays = request.StaffIds.Contains(row.UserId);
            if (stays && row.RemovedAt is not null)
            {
                row.RemovedAt = null;
                row.AssignedAt = now;
                row.AssignedById = actor.UserId;
            }
            else if (!stays && row.RemovedAt is null)
            {
                row.RemovedAt = now;
            }
        }

        foreach (var userId in request.StaffIds.Where(id => rows.All(r => r.UserId != id)))
        {
            siteTeams.AddStaff(new ProjectStaff { ProjectId = project.Id, UserId = userId, AssignedAt = now, AssignedById = actor.UserId });
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await DescribeAsync(actor, project.Id, cancellationToken);
    }

    /// <summary>The project's own photo, from the caller's upload. The one it replaces is attached to nothing any more, so the cleanup deletes it.</summary>
    public Task<ProjectResponse> SetPhotoAsync(long projectId, AttachFileRequest request, CancellationToken cancellationToken = default)
        => ChangePhotoAsync(projectId, request.FileId, cancellationToken);

    public Task<ProjectResponse> RemovePhotoAsync(long projectId, CancellationToken cancellationToken = default)
        => ChangePhotoAsync(projectId, null, cancellationToken);

    private async Task<ProjectResponse> ChangePhotoAsync(long projectId, long? fileId, CancellationToken cancellationToken)
    {
        var actor = await ActorAsync(cancellationToken);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var project = await VisibleProjectForUpdateAsync(actor, projectId, cancellationToken);
        if (project.PhotoFileId != fileId)
        {
            project.PhotoFileId = fileId is { } id ? (await fileClaims.ClaimAsync(id, FileKind.Image, cancellationToken)).Id : null;
            project.UpdatedAt = clock.UtcNow;
            activity.Add(ProjectEvent(project, ActivityEventKinds.ProjectUpdated, actor.UserId, new { change = fileId is null ? "photo_removed" : "photo" }));
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return await DescribeAsync(actor, project.Id, cancellationToken);
    }

    public async Task<IReadOnlyList<ProjectPaymentChangeResponse>> PaymentChangesAsync(long projectId, CancellationToken cancellationToken = default)
    {
        var actor = (await ActorAsync(cancellationToken)).Require(PermissionCodes.FinancialView);
        var project = await projects.GetAsync(projectId, cancellationToken);
        if (project is null || !actor.CanSee(project.DomainCode))
        {
            throw new NotFoundException(NotFoundMessage);
        }

        return (await projects.PaymentChangesAsync(projectId, cancellationToken))
            .Select(r => new ProjectPaymentChangeResponse(
                r.Change.Id, r.Change.Amount, r.Change.PreviousAmount, r.Change.MaterialMarkup, r.Change.PreviousMaterialMarkup,
                r.Change.Description, r.Change.ChangedAt,
                r.Change.ChangedById is { } id && r.ChangedByName is { } name ? new ProjectOwnerResponse(id, name) : null,
                r.Change.TvaRate, r.Change.PreviousTvaRate, r.Change.SupervisionRate, r.Change.PreviousSupervisionRate,
                r.Change.Permits, r.Change.PreviousPermits))
            .ToList();
    }

    private ProjectPaymentChange PaymentChange(
        decimal amount, decimal? previousAmount, decimal tva, decimal? previousTva, string description, long actorId,
        decimal? supervision = null, decimal? previousSupervision = null) => new()
    {
        Amount = amount,
        PreviousAmount = previousAmount,
        TvaRate = tva,
        PreviousTvaRate = previousTva,
        SupervisionRate = supervision,
        PreviousSupervisionRate = previousSupervision,
        Description = description,
        ChangedAt = clock.UtcNow,
        ChangedById = actorId,
    };

    private Task<UserAccess> ActorAsync(CancellationToken cancellationToken)
        => permissions.GetAccessAsync(currentUser.Id, cancellationToken);

    private async Task<Project> VisibleProjectForUpdateAsync(UserAccess actor, long projectId, CancellationToken cancellationToken)
    {
        var project = await projects.GetForUpdateAsync(projectId, cancellationToken);
        return project is not null && actor.CanSee(project.DomainCode) ? project : throw new NotFoundException(NotFoundMessage);
    }

    private async Task EnsureClientAsync(long? clientId, string domain, CancellationToken cancellationToken)
    {
        if (clientId is not { } id)
        {
            return;
        }

        var row = await clients.GetAsync(id, cancellationToken);
        if (row is null || row.Client.DomainCode != domain)
        {
            throw new RequestValidationException(ErrorCodes.ValidationFailed, "clientId", "The client does not exist in this domain.");
        }

        Throw(ProjectRules.CheckClient(row.Client.ArchivedAt is not null));
    }

    /// <summary>The domain's next project code for this quarter (company time).</summary>
    private async Task<string> NextCodeAsync(string domain, CancellationToken cancellationToken)
    {
        var today = clock.CompanyToday;
        return ProjectCodeRules.Next(today, await projects.ProjectCodesAsync(domain, ProjectCodeRules.PeriodOf(today), cancellationToken));
    }

    private async Task EnsureCodeFreeAsync(string domain, string projectCode, long? projectId, CancellationToken cancellationToken)
    {
        if (await projects.CodeHolderAsync(domain, projectCode, projectId, cancellationToken) is { } holder)
        {
            throw new BusinessRuleException(ErrorCodes.ProjectCodeTaken, $"{projectCode} is already the code of {holder.Title}.");
        }
    }

    private static BusinessRuleException CodeTaken(string projectCode)
        => new(ErrorCodes.ProjectCodeTaken, $"{projectCode} is already the code of another project.");

    /// <summary>Someone the caller can't see (a super admin, for a caller in one domain) reads as no one, so ids can't be probed.</summary>
    private async Task EnsureOwnerAsync(UserAccess actor, long ownerId, string domain, CancellationToken cancellationToken)
    {
        var owner = await users.GetRoleSnapshotAsync(ownerId, cancellationToken);
        var visible = owner is not null && (owner.Id == actor.UserId || EmployeeRules.CanSee(actor, owner.DomainCode));
        Throw(ProjectRules.CheckOwner(visible ? new ProjectRules.Person(owner!.RoleCode, owner.DomainCode, owner.Status) : null, domain));
    }

    private async Task<ProjectResponse> DescribeAsync(UserAccess actor, long projectId, CancellationToken cancellationToken)
    {
        var p = await projects.GetAsync(projectId, cancellationToken);
        if (p is null || !actor.CanSee(p.DomainCode))
        {
            throw new NotFoundException(NotFoundMessage);
        }

        var response = new ProjectResponse
        {
            Id = p.Id,
            Domain = p.DomainCode,
            Title = p.Title,
            ProjectCode = p.ProjectCode,
            BuildingCode = p.BuildingCode,
            Code = ProjectCodeRules.Full(p.ProjectCode, p.BuildingCode),
            Description = p.Description,
            Location = p.Location,
            Type = TypeOf(p),
            AreaM2 = p.AreaM2,
            Icon = p.Icon,
            Tint = p.Tint,
            PhotoFileId = p.PhotoFileId,
            Status = p.Status,
            BillingType = p.BillingType,
            Client = ClientOf(p),
            Owner = OwnerOf(p),
            StartDate = p.StartDate,
            TargetDate = p.TargetDate,
            CompletedAt = p.CompletedAt,
            FinalizedAt = p.FinalizedAt,
            HeldSince = p.Status == ProjectStatus.Hold && (await reports.HeldSinceAsync([p.Id], cancellationToken)).TryGetValue(p.Id, out var held)
                ? held
                : null,
            Team = (await SiteTeamsAsync([p], cancellationToken)).GetValueOrDefault(p.Id),
            Staff = p.DomainCode == DomainCodes.Execution
                ? (await siteTeams.StaffAsync([p.Id], cancellationToken)).Select(s => new PersonRefResponse(s.UserId, s.Name)).ToList()
                : null,
            ProgressPct = p.ProgressPct,
            ProgressSetAt = p.ProgressSetAt,
            ProgressSetBy = p.ProgressSetBy is { } setBy
                ? new PersonRefResponse(setBy.Id, $"{setBy.FirstName} {setBy.LastName}".Trim() is { Length: > 0 } name ? name : setBy.Email)
                : null,
            CreatedAt = p.CreatedAt,
            Money = actor.Has(PermissionCodes.FinancialView) ? await MoneyOfAsync(p, cancellationToken) : null,
        };
        return p.DomainCode == DomainCodes.Design ? await WithDepartmentsAsync(response, cancellationToken) : response;
    }

    private async Task<ProjectResponse> WithDepartmentsAsync(ProjectResponse project, CancellationToken cancellationToken)
    {
        var split = await departments.ListAsync([project.Id], cancellationToken);
        var full = ProjectDepartmentRules.IsFullFile(split.Select(d => d.TeamId).ToList(), await departments.AllDesignAsync(cancellationToken));
        return project with
        {
            Departments = split.Select(d => new ProjectDepartmentRefResponse(d.TeamId, d.Name)).ToList(),
            DepartmentsName = full ? ProjectDepartmentRules.FullFile : null,
        };
    }

    /// <summary>The same batched load as the lists and the Financials page, so every page shows the same billing.</summary>
    private async Task<ProjectMoneyResponse> MoneyOfAsync(Project p, CancellationToken cancellationToken)
    {
        var rollup = await moneyRollups.LoadAsync([p], cancellationToken);
        var money = rollup.Money(p.Id);
        var summary = money.Summary;
        var costs = money.Costs;
        var expenseTotals = ExpenseRules.Totals(await expenses.AmountsAsync(p.Id, cancellationToken))
            .Select(t => new CurrencyTotalResponse(t.Currency, t.Total))
            .ToList();

        return new ProjectMoneyResponse
        {
            Currency = p.RevenueCurrency,
            CfaPrice = p.CfaPrice,
            Revenue = summary.Revenue,
            IsLocked = p.RevenueLockedAt is not null,
            TvaRate = p.TvaRate,
            SupervisionRate = p.SupervisionRate,
            SupervisionUsd = money.Supervision,
            PaymentWithTva = p.DomainCode == DomainCodes.Execution
                ? ExecutionPricing.PriceOf(p.ProjectFee ?? 0, p.PermitsPrice ?? 0, p.SupervisionRate ?? 0, p.TvaRate).Gross
                : money.RevenueWithTva,
            RevenueWithTva = money.RevenueWithTva,
            ProjectFee = p.ProjectFee,
            PermitsUsd = p.PermitsPrice,
            ExpenseTotals = expenseTotals,
            Billing = rollup.ProjectBillingOf(p),
            Cost = new ProjectCostResponse(
                costs.Labour, costs.Expenses, costs.SiteExpenses, costs.GroundLabour, costs.Total,
                costs.Unconverted.Select(u => new UnconvertedCostResponse(u.Source, u.Currency, u.Amount)).ToList(),
                money.UnpricedLabourMinutes),
            Profit = summary.Profit,
            Margin = summary.Margin,
            RecognisedToDate = summary.RecognisedToDate,
            Projected = summary.Projected is { } projected
                ? new ProjectProjectionResponse(projected.Cost, projected.Profit, projected.Margin)
                : null,
            LabourHours = Math.Round(money.LabourMinutes / 60m, 2),
            CostPerHour = summary.CostPerHour,
            CashProfit = money.CashProfit,
            ToPocket = p.DomainCode == DomainCodes.Execution ? money.ToPocket : null,
            FromPocket = p.DomainCode == DomainCodes.Execution ? money.FromPocket : null,
            SettledOwedUsd = p.SettledOwedUsd,
            SettledOwedAs = p.SettledOwedAs,
        };
    }

    private ActivityEvent ProjectEvent(
        Project project,
        string kind,
        long actorId,
        object? payload = null,
        decimal? amount = null,
        decimal? prevAmount = null) => new()
    {
        DomainCode = project.DomainCode,
        Kind = kind,
        OccurredAt = clock.UtcNow,
        ActorId = actorId,
        ProjectId = project.Id,
        SubjectType = "project",
        SubjectId = project.Id,
        Amount = amount,
        PrevAmount = prevAmount,
        Payload = payload is null ? null : JsonSerializer.Serialize(payload),
    };

    private static void Throw(RuleDenial? denial)
    {
        if (denial is not null)
        {
            throw denial.ToException();
        }
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>The whole year, or one quarter of it.</summary>
    private static (DateOnly From, DateOnly To)? OpenPeriodOf(int? year, int? quarter)
    {
        if (year is not { } y)
        {
            return null;
        }

        var from = new DateOnly(y, quarter is { } q ? (q - 1) * 3 + 1 : 1, 1);
        return (from, from.AddMonths(quarter is null ? 12 : 3).AddDays(-1));
    }

    /// <summary>The work on the page's projects: one query for totals and contributors, one for the last 8 weeks.</summary>
    private async Task<IReadOnlyDictionary<long, ProjectListWorkResponse>> ListWorkAsync(
        IReadOnlyList<long> ids,
        CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return new Dictionary<long, ProjectListWorkResponse>();
        }

        var today = clock.CompanyToday;
        var firstDay = CompanyCalendar.Of(await company.GetSettingsAsync(cancellationToken: cancellationToken)).FirstDayOfWeek;
        var since = WorkStats.WeekStartOf(today, firstDay).AddDays(-7 * (ListSparkWeeks - 1));
        var people = (await entries.ContributionsAsync(ids, cancellationToken)).ToLookup(c => c.ProjectId);
        var recent = (await projects.RecentWorkAsync(ids, clock.CompanyDayStartUtc(since), cancellationToken))
            .Select(r => new WorkStats.Worked(r.Id, r.UserId, r.ProjectId, clock.ToCompanyTime(r.StartedAt), r.Minutes))
            .ToLookup(w => w.ProjectId);

        return ids.ToDictionary(id => id, id =>
        {
            var contributors = people[id].OrderByDescending(c => c.Minutes).ThenBy(c => c.UserId).ToList();
            var worked = recent[id].ToList();
            var last14 = WorkStats.Minutes(worked, today.AddDays(-13), today);
            return new ProjectListWorkResponse(
                contributors.Sum(c => c.Minutes),
                WorkStats.LevelOf(last14),
                last14,
                WorkStats.Weekly(worked, today, ListSparkWeeks, firstDay).Select(w => w.Minutes).ToList(),
                contributors.Count > 0 ? contributors.Max(c => c.LastStartedAt) : null,
                contributors.Take(ListContributors).Select(c => new PersonRefResponse(c.UserId, c.UserName)).ToList(),
                contributors.Count);
        });
    }

    private static ProjectClientResponse? ClientOf(Project p)
        => p.Client is null ? null : new ProjectClientResponse(p.Client.Id, ClientRules.DisplayName(p.Client.Name, p.Client.Organisation));

    private static ProjectTypeRefResponse? TypeOf(Project p)
        => p.ProjectType is null ? null : new ProjectTypeRefResponse(p.ProjectType.Id, p.ProjectType.Name);

    private static ProjectOwnerResponse OwnerOf(Project p)
        => new(p.Owner.Id, $"{p.Owner.FirstName} {p.Owner.LastName}".Trim() is { Length: > 0 } name ? name : p.Owner.Email);

    private static ProjectSummaryResponse ToSummary(Project p) => new()
    {
        Id = p.Id,
        Domain = p.DomainCode,
        Title = p.Title,
        ProjectCode = p.ProjectCode,
        BuildingCode = p.BuildingCode,
        Code = ProjectCodeRules.Full(p.ProjectCode, p.BuildingCode),
        Description = p.Description,
        Location = p.Location,
        Type = TypeOf(p),
        AreaM2 = p.AreaM2,
        Icon = p.Icon,
        Tint = p.Tint,
        PhotoFileId = p.PhotoFileId,
        Status = p.Status,
        BillingType = p.BillingType,
        Client = ClientOf(p),
        Owner = OwnerOf(p),
        StartDate = p.StartDate,
        TargetDate = p.TargetDate,
        ProgressPct = p.ProgressPct,
    };
}
