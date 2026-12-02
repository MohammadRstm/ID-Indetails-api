using ID_Indetails.api.Constants;
using ID_Indetails.api.Data;
using ID_Indetails.api.Models;
using ID_Indetails.api.Repositories.Company.Abstraction;
using Microsoft.EntityFrameworkCore;

namespace ID_Indetails.api.Repositories.Company.Implementation;

public sealed class HolidayRepository(IdIndetailsDbContext db) : IHolidayRepository
{
    public async Task<IReadOnlyList<CompanyHoliday>> ListAsync(CancellationToken cancellationToken = default)
        => await db.CompanyHolidays.AsNoTracking().Include(h => h.Days).ToListAsync(cancellationToken);

    public Task<CompanyHoliday?> GetForUpdateAsync(long id, CancellationToken cancellationToken = default)
        => db.CompanyHolidays.Include(h => h.Days).SingleOrDefaultAsync(h => h.Id == id, cancellationToken);

    public async Task<IReadOnlyList<DateOnly>> TakenAsync(IReadOnlyCollection<DateOnly> days, long? exceptId, CancellationToken cancellationToken = default)
        => await db.CompanyHolidayDays
            .Where(d => days.Contains(d.Day) && d.HolidayId != exceptId)
            .Select(d => d.Day)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<WorkEntry>> DesignEntriesAsync(DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default)
        => await db.WorkEntries
            .Where(e => e.DeletedAt == null && e.StartedAt < toUtc && e.EndedAt > fromUtc
                && e.User.RoleCode == RoleCodes.Employee && e.User.DomainCode == DomainCodes.Design)
            .ToListAsync(cancellationToken);

    public void Add(CompanyHoliday holiday) => db.CompanyHolidays.Add(holiday);

    public void Remove(CompanyHoliday holiday) => db.CompanyHolidays.Remove(holiday);
}
