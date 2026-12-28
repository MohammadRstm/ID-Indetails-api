namespace ID_Indetails.api.Services.Company.Abstraction;

public interface IHolidayReminders
{
    /// <summary>Stages the reminders now due; the caller saves them.</summary>
    Task RunAsync(CancellationToken cancellationToken = default);
}
