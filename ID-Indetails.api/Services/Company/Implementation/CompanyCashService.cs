using ID_Indetails.api.Authorization;
using ID_Indetails.api.Business.Company;
using ID_Indetails.api.Business.Finance;
using ID_Indetails.api.Business.Reports;
using ID_Indetails.api.DTO.Request.Company;
using ID_Indetails.api.DTO.Request.Payroll;
using ID_Indetails.api.DTO.Response.Company;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Common.Abstraction;
using ID_Indetails.api.Repositories.Company.Abstraction;
using ID_Indetails.api.Repositories.Finance.Abstraction;
using ID_Indetails.api.Services.Common.Abstraction;
using ID_Indetails.api.Services.Company.Abstraction;
using ID_Indetails.api.Services.Payroll.Abstraction;

namespace ID_Indetails.api.Services.Company.Implementation;

/// <summary>
/// Builds the cash book from what the app already records: Design's client payments and the supervision taken from
/// sites in; salaries handed over, overhead, one-off expenses, advances given and Design's project expenses out; plus
/// the adjustments made by hand. Amounts in another currency are converted at their day's rate (overhead and salaries at
/// the month's), and listed apart when there is no rate. Salaries come from Salaries, which checks salary:view.
/// </summary>
public sealed class CompanyCashService(
    ICompanyCashRepository cash,
    IOverheadRepository overheads,
    IProjectFinanceRepository financeSources,
    ISalaryService salaries,
    ICurrentUser currentUser,
    IUnitOfWork unitOfWork,
    IClock clock) : ICompanyCashService
{
    public async Task<CashBook?> BookAsync(int year, CancellationToken cancellationToken = default)
    {
        if (year < CompanyCashRules.FirstYear || year > clock.CompanyToday.Year)
        {
            return null;
        }

        var set = await cash.OpeningAsync(year, cancellationToken);
        var opening = CompanyCashRules.Opening(set?.Amount, set is null ? (await BookAsync(year - 1, cancellationToken))?.Closing : null);
        if (opening is null)
        {
            return null;
        }

        var rates = new ExchangeRateTable(await financeSources.ExchangeRatesAsync(cancellationToken));
        var unconverted = new Dictionary<string, decimal>();
        var from = new DateOnly(year, 1, 1);
        var through = CompanyCashRules.Through(year, clock.CompanyToday);
        var adjustments = await cash.AdjustmentsAsync(from, through ?? from.AddDays(-1), cancellationToken);
        if (through is not { } to)
        {
            return new CashBook(year, opening.Value, set is not null, set?.Reason, [], [], [], []);
        }

        decimal Usd(CashAmount a)
        {
            if (rates.ToUsd(a.Amount, a.Currency, a.Day) is { } usd)
            {
                return usd;
            }

            unconverted[a.Currency] = unconverted.GetValueOrDefault(a.Currency) + a.Amount;
            return 0;
        }

        decimal InMonth(IEnumerable<CashAmount> amounts, DateOnly month)
            => amounts.Where(a => a.Day.Year == month.Year && a.Day.Month == month.Month).Sum(Usd);

        var payments = await cash.DesignPaymentsAsync(from, to, cancellationToken);
        var supervision = await cash.SupervisionAsync(from, to, cancellationToken);
        var repaid = await cash.AdvancesRepaidInCashAsync(from, to, cancellationToken);
        var given = await cash.AdvancesGivenAsync(from, to, cancellationToken);
        var expenses = await cash.DesignExpensesAsync(from, to, cancellationToken);
        var lines = await overheads.ListAsync(cancellationToken);
        var oneOffs = (await overheads.OneOffsAsync(from, to, cancellationToken))
            .Select(o => (Group: o.Group.Name, Amount: new CashAmount(o.SpentOn, o.Currency, o.Amount)))
            .ToList();
        var moved = adjustments.Select(a => new CashAmount(a.Adjustment.Day, "USD", a.Adjustment.Amount)).ToList();

        var months = new List<CashMonth>();
        var office = new List<(string Group, decimal Usd)>();
        var oneOffGroups = new List<(string Group, decimal Usd)>();
        for (var month = from; month <= to; month = month.AddMonths(1))
        {
            var officeUsd = 0m;
            foreach (var line in lines)
            {
                var amount = OverheadRules.AmountFor(
                    month, line.StartedOn, line.EndedOn, line.Amounts.Select(a => new OverheadRules.Amount(a.EffectiveFrom, a.Amount)));
                if (amount is not null)
                {
                    var usd = Usd(new CashAmount(month, line.Currency, amount.Value));
                    officeUsd += usd;
                    office.Add((line.Group.Name, usd));
                }
            }

            var monthOneOffs = oneOffs.Where(o => o.Amount.Day.Month == month.Month).Select(o => (o.Group, Usd: Usd(o.Amount))).ToList();
            oneOffGroups.AddRange(monthOneOffs);

            months.Add(new CashMonth(
                month,
                PeriodMoney.Round(InMonth(payments, month)),
                PeriodMoney.Round(InMonth(supervision, month)),
                PeriodMoney.Round(InMonth(repaid, month)),
                PeriodMoney.Round(InMonth(moved.Where(m => m.Amount > 0), month)),
                PeriodMoney.Round(await SalariesAsync(month, rates, unconverted, cancellationToken)),
                PeriodMoney.Round(officeUsd),
                PeriodMoney.Round(monthOneOffs.Sum(o => o.Usd)),
                PeriodMoney.Round(InMonth(given, month)),
                PeriodMoney.Round(InMonth(expenses, month)),
                PeriodMoney.Round(-InMonth(moved.Where(m => m.Amount < 0), month))));
        }

        return new CashBook(
            year,
            opening.Value,
            set is not null,
            set?.Reason,
            months,
            CompanyCashRules.Categories(months, office, oneOffGroups),
            adjustments.Select(a => new CashAdjustmentLine(a.Adjustment.Id, a.Adjustment.Day, a.Adjustment.Amount, a.Adjustment.Reason, a.By)).ToList(),
            unconverted.OrderBy(u => u.Key).Select(u => (Currency: u.Key, Total: PeriodMoney.Round(u.Value))).ToList());
    }

    public async Task<CompanyCashYearResponse> YearAsync(int year, CancellationToken cancellationToken = default)
    {
        if (year < CompanyCashRules.FirstYear || year > clock.CompanyToday.Year + 1)
        {
            throw new NotFoundException("The cash book has no such year.");
        }

        var set = await cash.OpeningAsync(year, cancellationToken);
        var lastClosing = year > CompanyCashRules.FirstYear ? (await BookAsync(year - 1, cancellationToken))?.Closing : null;
        var adjustments = await cash.AdjustmentsAsync(new DateOnly(year, 1, 1), new DateOnly(year, 12, 31), cancellationToken);

        return new CompanyCashYearResponse(
            year,
            CompanyCashRules.FirstYear,
            CompanyCashRules.Opening(set?.Amount, lastClosing),
            set is not null,
            set?.Reason,
            set is null ? null : await cash.NameOfAsync(set.SetById, cancellationToken),
            set?.SetAt,
            lastClosing,
            adjustments.Select(a => new CompanyCashAdjustmentResponse(a.Adjustment.Id, a.Adjustment.Day, a.Adjustment.Amount, a.Adjustment.Reason, a.By)).ToList());
    }

    public async Task<CompanyCashYearResponse> SetOpeningAsync(int year, SetCashOpeningRequest request, CancellationToken cancellationToken = default)
    {
        CompanyCashRules.CheckYear(year, clock.CompanyToday).ThrowIfDenied();
        CompanyCashRules.CheckReason(request.Reason).ThrowIfDenied();

        var opening = await cash.OpeningForUpdateAsync(year, cancellationToken);
        if (opening is null)
        {
            opening = new CompanyCashOpening { Year = year };
            cash.AddOpening(opening);
        }

        opening.Amount = PeriodMoney.Round(request.Amount);
        opening.Reason = request.Reason.Trim();
        opening.SetById = currentUser.Id;
        opening.SetAt = clock.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await YearAsync(year, cancellationToken);
    }

    public async Task<CompanyCashYearResponse> AddAdjustmentAsync(AddCashAdjustmentRequest request, CancellationToken cancellationToken = default)
    {
        CompanyCashRules.CheckAdjustment(request.Amount, request.Day, clock.CompanyToday).ThrowIfDenied();
        CompanyCashRules.CheckReason(request.Reason).ThrowIfDenied();

        cash.AddAdjustment(new CompanyCashAdjustment
        {
            Day = request.Day,
            Amount = PeriodMoney.Round(request.Amount),
            Reason = request.Reason.Trim(),
            CreatedById = currentUser.Id,
            CreatedAt = clock.UtcNow,
        });
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await YearAsync(request.Day.Year, cancellationToken);
    }

    public async Task RemoveAdjustmentAsync(long id, CancellationToken cancellationToken = default)
    {
        var adjustment = await cash.AdjustmentForUpdateAsync(id, cancellationToken) ?? throw new NotFoundException("Adjustment not found.");
        cash.RemoveAdjustment(adjustment);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    /// <summary>What was handed over in the month, in USD at the month's rate: salaries less what came off them for advances.</summary>
    private async Task<decimal> SalariesAsync(
        DateOnly month,
        ExchangeRateTable rates,
        Dictionary<string, decimal> unconverted,
        CancellationToken cancellationToken)
    {
        var list = await salaries.ListAsync(new SalaryListQuery { Month = $"{month:yyyy-MM}", PageSize = 1 }, cancellationToken);
        var usd = 0m;
        foreach (var total in list.Totals)
        {
            if (rates.ToUsd(total.ToHandOver, total.Currency, month) is { } converted)
            {
                usd += converted;
            }
            else
            {
                unconverted[total.Currency] = unconverted.GetValueOrDefault(total.Currency) + total.ToHandOver;
            }
        }

        return usd;
    }
}
