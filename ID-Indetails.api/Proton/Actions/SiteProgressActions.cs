using System.ComponentModel;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Controllers;
using ID_Indetails.api.DTO.Request.Execution;
using ID_Indetails.api.DTO.Response.Execution;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Proton.Tools;
using ID_Indetails.api.Proton.Ui;
using ID_Indetails.api.Services.Execution.Abstraction;
using ID_Indetails.api.Services.Projects.Abstraction;

namespace ID_Indetails.api.Proton.Actions;

public enum ProtonSiteProgressStep
{
    /// <summary>Say how far along one of the site's work types is.</summary>
    Correct,

    /// <summary>Set the site up: its deadline, and which work types it has with their dates and weights.</summary>
    SetUp,
}

/// <param name="Before">The site's items as proposed (<see cref="SiteProgressText.Signature"/>): if any changed since, the change is refused.</param>
public sealed record SiteProgressArgs(
    long ProjectId, string Title, ProtonSiteProgressStep Step, string Before, long? ItemId, CorrectWorkItemRequest? Correction, SetSiteWorkItemsRequest? Items);

public sealed record SiteProgressItemInput
{
    [Description("The work type, by its name in Execution's list (HVAC, Paint, ...).")]
    public required string WorkType { get; init; }

    [Description("When it should start, yyyy-MM-dd, if the user said; an existing item keeps its own when left out.")]
    public DateOnly? StartsOn { get; init; }

    [Description("When it should be done, yyyy-MM-dd, on or before the site's deadline. Needed for one being added.")]
    public DateOnly? Deadline { get; init; }

    [Description("Its part of the site as a percentage (25 is 25%), only when the user gave weights: then every work type needs one and they add up to 100.")]
    public decimal? WeightPct { get; init; }

    [Description("How far along one being added already is, 0 to 100, as the user said. Correct one already on the site instead.")]
    public int? ProgressPct { get; init; }
}

public sealed record SiteProgressInput : ProtonActionInput
{
    public required long ProjectId { get; init; }

    [Description("correct: say how far along one work type is. set_up: the site's deadline, and add, change or take off its work types.")]
    public required ProtonSiteProgressStep Step { get; init; }

    [Description("correct: the work type, by name.")]
    public string? WorkType { get; init; }

    [Description("correct: how far along it is now in all, 0 to 100, exactly as the user said it.")]
    public int? ProgressPct { get; init; }

    [Description("correct: why, in the user's words.")]
    public string? Reason { get; init; }

    [Description("set_up: the site's own deadline, yyyy-MM-dd; left out, it keeps the one it has.")]
    public DateOnly? SiteDeadline { get; init; }

    [Description("set_up: work types to add, or to change on the site. The others stay as they are.")]
    public IReadOnlyList<SiteProgressItemInput>? Items { get; init; }

    [Description("set_up: work types to take off the site, by name. What was reported on them is kept.")]
    public IReadOnlyList<string>? Remove { get; init; }

    [Description("set_up: true to give every work type the same weight again.")]
    public bool? EqualWeights { get; init; }
}

/// <summary>
/// An Execution site's progress by work type, once confirmed: how far along one is (POST …/work-items/{id}/progress), or
/// which ones it has with their dates and weights (PUT …/work-items, which takes them all, so the tool sends them as they
/// are with the change made).
/// </summary>
public sealed class ProposeSiteProgressTool(ISiteProgressService progress, IWorkTypeService workTypes, IProjectService projects)
    : ProtonActionTool<SiteProgressInput, SiteProgressArgs>
{
    public override string Name => "propose_site_progress";

    public override string Description =>
        "Propose a change to how far an Execution site is, which is measured by work type (HVAC, paint, ...): correct how far " +
        "along one work type is, with the reason, or set the site up, meaning its deadline and which work types it has, with " +
        "their dates and weights. For the site's owner and the Execution admins, while the site is open. The site's overall " +
        "percentage is worked out from its work types and can't be set itself.";

    public override string? OnlyInDomain => DomainCodes.Execution;

    public override ProtonActionRisk Risk => ProtonActionRisk.Low;

    // setting the items up shares its policy
    public override ProtonEndpoint Endpoint { get; } = ProtonEndpoint.OfWrite<SiteProgressController>(nameof(SiteProgressController.Correct));

    // the site's timeline, where its work types show
    protected override ProtonResultPlace PlaceOf(SiteProgressArgs args, ProtonActionDone done)
        => ProtonResultPlace.Of(done.Refs[0], ProtonProjectSection.Timeline);

    protected override async Task<(SiteProgressArgs, ProtonPreview, ProtonRef?)> ProposeAsync(
        SiteProgressInput input, ProtonToolContext context, CancellationToken cancellationToken)
    {
        var project = await projects.GetAsync(input.ProjectId, cancellationToken);
        var site = await progress.GetAsync(input.ProjectId, cancellationToken);
        if (!site.CanChange)
        {
            throw new ProtonToolInputException(site.CanManage
                ? "The site is completed or archived: reopen it to change its progress."
                : "Only the site's owner and the Execution admins set its work types and percentages.");
        }

        var (args, preview) = input.Step == ProtonSiteProgressStep.Correct
            ? Correct(input, context, project.Title, site)
            : await SetUpAsync(input, context, project.Title, site, cancellationToken);
        return (args, preview, ProjectText.Ref(project));
    }

    private static (SiteProgressArgs, ProtonPreview) Correct(SiteProgressInput input, ProtonToolContext context, string title, SiteProgressResponse site)
    {
        var item = SiteProgressText.Find(site, input.WorkType ?? string.Empty);
        var pct = input.ProgressPct ?? throw new ProtonToolInputException("How far along is it now, in all? Ask for the percentage.");
        MoneyText.RequireGiven(context, pct);
        if (pct == item.ProgressPct)
        {
            throw new ProtonToolInputException($"{item.WorkType.Name} is already at {pct}%.");
        }

        var reason = SettingsText.Clean(input.Reason ?? string.Empty) ?? throw new ProtonToolInputException("A correction needs its reason: ask why.");
        return (new SiteProgressArgs(site.ProjectId, title, input.Step, SiteProgressText.Signature(site), item.Id,
                new CorrectWorkItemRequest { ProgressPct = pct, Reason = reason }, null),
            new ProtonPreview($"Set {item.WorkType.Name} on {title} to {pct}%",
                [new ProtonChange(item.WorkType.Name, $"{item.ProgressPct}%", $"{pct}%"), new ProtonChange("Why", null, reason)],
                "The site's overall progress follows. Work reported later moves it on from there."));
    }

    private async Task<(SiteProgressArgs, ProtonPreview)> SetUpAsync(
        SiteProgressInput input, ProtonToolContext context, string title, SiteProgressResponse site, CancellationToken cancellationToken)
    {
        var types = await workTypes.ListAsync(false, cancellationToken);
        var changed = input.Items ?? [];
        MoneyText.RequireGiven(context, changed.SelectMany(i => new decimal?[] { i.WeightPct, i.ProgressPct }).ToArray());

        var deadline = input.SiteDeadline ?? site.Deadline ?? throw new ProtonToolInputException("The site has no deadline yet: ask for it first.");
        var removed = (input.Remove ?? []).Select(n => SiteProgressText.Find(site, n)).DistinctBy(i => i.Id).ToList();
        var changes = new List<ProtonChange>();
        if (deadline != site.Deadline)
        {
            changes.Add(new ProtonChange("Site deadline", SiteProgressText.Day(site.Deadline), SiteProgressText.Day(deadline)));
        }

        // every item as it is, with the changes asked for on top
        var next = site.Items.Where(i => removed.All(r => r.Id != i.Id))
            .Select(i => (Name: i.WorkType.Name, Item: new SiteWorkItemRequest { WorkTypeId = i.WorkType.Id, StartsOn = i.StartsOn, Deadline = i.Deadline, Weight = i.Weight }))
            .ToList();
        foreach (var asked in changed)
        {
            var at = next.FindIndex(n => string.Equals(n.Name, asked.WorkType.Trim(), StringComparison.OrdinalIgnoreCase));
            if (at >= 0)
            {
                if (asked.ProgressPct is not null)
                {
                    throw new ProtonToolInputException($"{next[at].Name} is already on the site: use the correct step to say how far along it is.");
                }

                var was = next[at].Item;
                next[at] = (next[at].Name, was with { StartsOn = asked.StartsOn ?? was.StartsOn, Deadline = asked.Deadline ?? was.Deadline });
                changes.Add(new ProtonChange(next[at].Name, SiteProgressText.Dates(was), SiteProgressText.Dates(next[at].Item)));
                continue;
            }

            var type = WorkTypeText.Find(types, asked.WorkType);
            var item = new SiteWorkItemRequest
            {
                WorkTypeId = type.Id,
                StartsOn = asked.StartsOn,
                Deadline = asked.Deadline ?? throw new ProtonToolInputException($"When should {type.Name} be done? It needs a deadline."),
                ProgressPct = asked.ProgressPct,
            };
            next.Add((type.Name, item));
            changes.Add(new ProtonChange(type.Name, null, $"{SiteProgressText.Dates(item)}{(asked.ProgressPct is { } done ? $", {done}% done" : string.Empty)}"));
        }

        changes.AddRange(removed.Select(r => new ProtonChange(r.WorkType.Name, SiteProgressText.Dates(r.StartsOn, r.Deadline), "Taken off the site")));
        var weights = Weights(input, changed, next.Select(n => n.Name).ToList(), site, removed.Count > 0 || next.Count != site.Items.Count);
        if (changed.Any(i => i.WeightPct is not null) || (weights is null && !site.EqualWeights))
        {
            changes.Add(new ProtonChange("Weights", null,
                weights is null ? "the same for every work type" : string.Join(", ", next.Select((n, i) => $"{n.Name} {weights[i] * 100:0.##}%"))));
        }

        if (changes.Count == 0)
        {
            throw new ProtonToolInputException("Say what to change: the site's deadline, or which work types it has with their dates.");
        }

        var request = new SetSiteWorkItemsRequest
        {
            SiteDeadline = deadline,
            Items = next.Select((n, i) => n.Item with { Weight = weights?[i] }).ToList(),
        };
        return (new SiteProgressArgs(site.ProjectId, title, input.Step, SiteProgressText.Signature(site), null, null, request),
            new ProtonPreview(site.IsSetUp ? $"Change {title}'s work types" : $"Set up {title}'s progress", changes,
                site.IsSetUp
                    ? "The site's overall progress is worked out again from its work types."
                    : "From then on the site's progress comes from its work types alone, not from its requirements."));
    }

    /// <summary>
    /// The weights to send, in the items' order: the user's when they gave them, the site's own while it keeps the same
    /// work types, otherwise none, which shares the site equally.
    /// </summary>
    private static IReadOnlyList<decimal>? Weights(
        SiteProgressInput input, IReadOnlyList<SiteProgressItemInput> changed, IReadOnlyList<string> names, SiteProgressResponse site, bool otherItems)
    {
        var given = changed.Where(i => i.WeightPct is not null).ToDictionary(i => i.WorkType.Trim(), i => i.WeightPct!.Value / 100, StringComparer.OrdinalIgnoreCase);
        if (given.Count > 0)
        {
            return names.All(given.ContainsKey) && given.Values.Sum() == 1
                ? names.Select(n => given[n]).ToList()
                : throw new ProtonToolInputException($"Give a weight for each of {string.Join(", ", names)}, adding up to 100%, or none to share the site equally.");
        }

        if (input.EqualWeights == true || site.EqualWeights || !site.IsSetUp)
        {
            return null;
        }

        return otherItems
            ? throw new ProtonToolInputException("This site's weights were set by hand, so adding or taking off a work type needs new ones for all of them, or equal_weights: ask which.")
            : names.Select(n => site.Items.Single(i => i.WorkType.Name == n).Weight).ToList();
    }

    protected override object? RequestOf(SiteProgressArgs args) => (object?)args.Correction ?? args.Items;

    protected override async Task<ProtonActionDone> ExecuteAsync(SiteProgressArgs args, ProtonToolContext context, CancellationToken cancellationToken)
    {
        if (SiteProgressText.Signature(await progress.GetAsync(args.ProjectId, cancellationToken)) != args.Before)
        {
            throw new BusinessRuleException(ErrorCodes.ProtonActionStale, "The site's progress changed since Proton proposed this. Ask again.");
        }

        var saved = args.Step == ProtonSiteProgressStep.Correct
            ? await progress.CorrectAsync(args.ProjectId, args.ItemId!.Value, args.Correction!, cancellationToken)
            : await progress.SetItemsAsync(args.ProjectId, args.Items!, cancellationToken);
        return new ProtonActionDone($"{args.Title} is at {saved.ProgressPct}% overall.", "project", args.ProjectId,
            [new ProtonRef(ProtonRefType.Project, args.ProjectId, args.Title, DomainCodes.Execution)]);
    }
}

internal static class SiteProgressText
{
    /// <summary>What a card was made on: if any of it differs at Confirm, the site's items changed since.</summary>
    public static string Signature(SiteProgressResponse site)
        => $"{site.Deadline:yyyy-MM-dd}|" + string.Join(';', site.Items.OrderBy(i => i.Id)
            .Select(i => FormattableString.Invariant($"{i.Id}:{i.StartsOn:yyyy-MM-dd}:{i.Deadline:yyyy-MM-dd}:{i.Weight}:{i.ProgressPct}")));

    /// <summary>One of the site's work types by name, whatever its case; those it has are named back when it isn't one.</summary>
    public static SiteWorkItemResponse Find(SiteProgressResponse site, string name)
        => site.Items.FirstOrDefault(i => string.Equals(i.WorkType.Name, name.Trim(), StringComparison.OrdinalIgnoreCase))
           ?? throw new ProtonToolInputException(site.IsSetUp
               ? $"\"{name.Trim()}\" isn't one of this site's work types: {string.Join(", ", site.Items.Select(i => i.WorkType.Name))}."
               : "This site has no work types yet: set it up first.");

    public static string Day(DateOnly? day) => day?.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture) ?? "none";

    public static string Dates(SiteWorkItemRequest item) => Dates(item.StartsOn, item.Deadline!.Value);

    public static string Dates(DateOnly? start, DateOnly deadline) => start is null ? $"by {Day(deadline)}" : $"{Day(start)} to {Day(deadline)}";
}
