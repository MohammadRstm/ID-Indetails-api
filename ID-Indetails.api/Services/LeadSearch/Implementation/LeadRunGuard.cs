using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Exceptions.Base;
using ID_Indetails.api.Services.Research.Abstraction;

namespace ID_Indetails.api.Services.LeadSearch.Implementation;

/// <summary>A run stopped before its last step, keeping what it found.</summary>
public sealed class LeadRunStoppedException(LeadSearchStopReason reason) : Exception($"The run stopped: {reason}.")
{
    public LeadSearchStopReason Reason { get; } = reason;
}

/// <summary>The run may no longer go ahead: its lead now matches a client, is a private person's, or is gone.</summary>
public sealed class LeadRunNotAllowedException() : Exception("The run may no longer go ahead.");

/// <summary>Someone cancelled the run.</summary>
public sealed class LeadRunCancelledException() : Exception("The run was cancelled.");

/// <summary>
/// Makes each paid call of a run. A cap that would be passed, or a provider that refuses (a bad key, no credit, no key at
/// all), stops the run. A provider that fails or can't be reached skips that one call, and stops the run after
/// <see cref="MaxFailuresInARow"/> failures in a row.
/// </summary>
public sealed class LeadRunGuard
{
    public const int MaxFailuresInARow = 3;

    private int _failures;

    public async Task<(bool Ok, T Value)> TryAsync<T>(Func<Task<T>> call)
    {
        try
        {
            var value = await call();
            _failures = 0;
            return (true, value);
        }
        catch (ResearchCapReachedException e)
        {
            throw new LeadRunStoppedException(e.Scope == ResearchCapScope.Month ? LeadSearchStopReason.MonthCap : LeadSearchStopReason.SearchCap);
        }
        catch (ResearchRefusedException)
        {
            throw new LeadRunStoppedException(LeadSearchStopReason.ProviderRefused);
        }
        catch (ServiceUnavailableException e) when (e.Code == ErrorCodes.ResearchNotConfigured)
        {
            throw new LeadRunStoppedException(LeadSearchStopReason.ProviderRefused);
        }
        catch (ServiceUnavailableException)
        {
            if (++_failures >= MaxFailuresInARow) throw new LeadRunStoppedException(LeadSearchStopReason.ProviderUnavailable);
            return (false, default!);
        }
    }
}
