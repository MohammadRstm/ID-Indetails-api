namespace ID_Indetails.api.Enums;

/// <summary>Why a Lead Search run ended before its last step. Stored as snake_case.</summary>
public enum LeadSearchStopReason
{
    /// <summary>The next call would have gone past the run's own cap.</summary>
    SearchCap,

    /// <summary>The next call would have gone past the month's cap.</summary>
    MonthCap,

    /// <summary>A provider failed or couldn't be reached.</summary>
    ProviderUnavailable,

    /// <summary>A provider refused the call (a missing or bad key, an exhausted account).</summary>
    ProviderRefused,
}
