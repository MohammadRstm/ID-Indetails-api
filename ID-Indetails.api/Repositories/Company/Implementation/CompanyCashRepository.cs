using ID_Indetails.api.Constants;
using ID_Indetails.api.Data;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Company.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Repositories.Company.Implementation;

public sealed class CompanyCashRepository(IdIndetailsDbContext db) : ICompanyCashRepository
{
    public Task<CompanyCashOpening?> OpeningAsync(int year, CancellationToken cancellationToken = default)
        => db.CompanyCashOpenings.AsNoTracking().SingleOrDefaultAsync(o => o.Year == year, cancellationToken);

    public Task<CompanyCashOpening?> OpeningForUpdateAsync(int year, CancellationToken cancellationToken = default)
        => db.CompanyCashOpenings.SingleOrDefaultAsync(o => o.Year == year, cancellationToken);

    public void AddOpening(CompanyCashOpening opening) => db.CompanyCashOpenings.Add(opening);

    public async Task<IReadOnlyList<(CompanyCashAdjustment Adjustment, string By)>> AdjustmentsAsync(
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default)
        => (await db.CompanyCashAdjustments
                .AsNoTracking()
                .Where(a => a.Day >= from && a.Day <= to)
                .OrderBy(a => a.Day).ThenBy(a => a.Id)
                .Select(a => new
                {
                    Adjustment = a,
                    By = db.Users.Where(u => u.Id == a.CreatedById).Select(u => ((u.FirstName ?? "") + " " + (u.LastName ?? "")).Trim()).FirstOrDefault(),
                })
                .ToListAsync(cancellationToken))
            .Select(x => (x.Adjustment, string.IsNullOrEmpty(x.By) ? "Someone" : x.By))
            .ToList();

    public Task<CompanyCashAdjustment?> AdjustmentForUpdateAsync(long id, CancellationToken cancellationToken = default)
        => db.CompanyCashAdjustments.SingleOrDefaultAsync(a => a.Id == id, cancellationToken);

    public void AddAdjustment(CompanyCashAdjustment adjustment) => db.CompanyCashAdjustments.Add(adjustment);

    public void RemoveAdjustment(CompanyCashAdjustment adjustment) => db.CompanyCashAdjustments.Remove(adjustment);

    public async Task<IReadOnlyList<CashAmount>> DesignPaymentsAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
        => (await db.Payments
                .AsNoTracking()
                .Where(p => p.VoidedAt == null && p.ReceivedOn >= from && p.ReceivedOn <= to && p.Project.DomainCode == DomainCodes.Design)
                .Select(p => new { p.ReceivedOn, p.AmountUsd })
                .ToListAsync(cancellationToken))
            .Select(p => new CashAmount(p.ReceivedOn, "USD", p.AmountUsd))
            .ToList();

    public async Task<IReadOnlyList<CashAmount>> SupervisionAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
        => (await db.SupervisionWithdrawals
                .AsNoTracking()
                .Where(s => s.DeletedAt == null && s.TakenOn >= from && s.TakenOn <= to)
                .Select(s => new { s.TakenOn, s.AmountUsd })
                .ToListAsync(cancellationToken))
            .Select(s => new CashAmount(s.TakenOn, "USD", s.AmountUsd))
            .ToList();

    public async Task<IReadOnlyList<CashAmount>> DesignExpensesAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
        => (await db.ProjectExpenses
                .AsNoTracking()
                .Where(e => e.DeletedAt == null && e.SpentOn >= from && e.SpentOn <= to && e.Project.DomainCode == DomainCodes.Design)
                .Select(e => new { e.SpentOn, e.Currency, e.Amount })
                .ToListAsync(cancellationToken))
            .Select(e => new CashAmount(e.SpentOn, e.Currency, e.Amount))
            .ToList();

    public async Task<IReadOnlyList<CashAmount>> AdvancesGivenAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
        => (await db.SalaryAdvances
                .AsNoTracking()
                .Where(a => a.Status == SalaryAdvanceStatus.Approved && a.GivenOn != null && a.GivenOn >= from && a.GivenOn <= to)
                .Select(a => new { GivenOn = a.GivenOn!.Value, a.Currency, a.Amount })
                .ToListAsync(cancellationToken))
            .Select(a => new CashAmount(a.GivenOn, a.Currency, a.Amount))
            .ToList();

    public async Task<IReadOnlyList<CashAmount>> AdvancesRepaidInCashAsync(DateOnly from, DateOnly to, CancellationToken cancellationToken = default)
        => (await db.SalaryAdvances
                .AsNoTracking()
                .Where(a => a.Status == SalaryAdvanceStatus.Approved && a.SettledKind == SalaryAdvanceSettlement.Cash
                    && a.SettledOn != null && a.SettledOn >= from && a.SettledOn <= to && a.SettledAmount > 0)
                .Select(a => new { SettledOn = a.SettledOn!.Value, a.Currency, Amount = a.SettledAmount!.Value })
                .ToListAsync(cancellationToken))
            .Select(a => new CashAmount(a.SettledOn, a.Currency, a.Amount))
            .ToList();

    public async Task<string> NameOfAsync(long userId, CancellationToken cancellationToken = default)
    {
        var name = await db.Users.Where(u => u.Id == userId)
            .Select(u => ((u.FirstName ?? "") + " " + (u.LastName ?? "")).Trim())
            .FirstOrDefaultAsync(cancellationToken);
        return string.IsNullOrEmpty(name) ? "Someone" : name;
    }
}
