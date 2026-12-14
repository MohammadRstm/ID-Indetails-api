namespace ID_Indetails.api.DTO.Request.Labour;

public sealed record LabourDayRequest
{
    public DateOnly Date { get; init; }

    public int Workers { get; init; }

    /// <summary>Pay per worker for the day, in USD.</summary>
    public decimal DailyPay { get; init; }
}

/// <summary>Submits a week, or replaces one already reported: day by day, or as one sum.</summary>
public sealed record SubmitLabourWeekRequest
{
    /// <summary>The days worked; empty when <see cref="LumpSum"/> is sent.</summary>
    public IReadOnlyList<LabourDayRequest> Days { get; init; } = [];

    /// <summary>The whole week's ground labour as one sum, in USD, with no days. Only for a week whose Saturday has come.</summary>
    public decimal? LumpSum { get; init; }

    public string? Note { get; init; }

    /// <summary>
    /// The week's <c>version</c> when the sender loaded it (the phone app sends it; the website doesn't). If the week
    /// changed since and this submission differs, it is refused with <c>409 labour_week_changed</c>.
    /// </summary>
    public string? ExpectedVersion { get; init; }
}

/// <summary>The crew size and day rate new weeks start from, applying from today.</summary>
public sealed record SetLabourDefaultsRequest
{
    public int Workers { get; init; }

    public decimal DailyPay { get; init; }
}
