using ID_Indetails.api.DTO.Response.Common;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.DTO.Response.Social;

/// <summary>The month's Higgsfield spending, for those who see what it costs.</summary>
/// <param name="UsedUsd">What was spent this calendar month, with the estimates of what is still being made.</param>
public sealed record SocialGenerationMonthResponse(decimal UsedUsd, decimal CapUsd);

/// <summary>What making something would cost, and whether it fits the month.</summary>
public sealed record SocialGenerationEstimateResponse(decimal Usd, SocialGenerationMonthResponse Month, bool Fits);

/// <summary>A library item named by a job.</summary>
public sealed record SocialGenerationPictureResponse(long Id, string Name);

/// <summary>Something Higgsfield is asked to make, is making or made.</summary>
/// <param name="Prompt">The person's own prompt, exactly as sent, when the preset is <c>own</c>.</param>
/// <param name="ResultAssetId">The library item it made, once done.</param>
/// <param name="Error">Why it failed or was refused, in words safe to show.</param>
/// <param name="EstimateUsd">What it was expected to cost; null for those who don't see prices.</param>
/// <param name="CostUsd">What it cost: 0 when it failed or was refused. Null for those who don't see prices.</param>
public sealed record SocialGenerationResponse(
    long Id,
    SocialGenerationKind Kind,
    SocialGenerationStatus Status,
    SocialGenerationPictureResponse Source,
    SocialGenerationPictureResponse? Second,
    string Preset,
    int? DurationSeconds,
    string? Note,
    string? Prompt,
    long? ResultAssetId,
    string? Error,
    PersonRefResponse RequestedBy,
    bool ByProton,
    DateTime CreatedAt,
    DateTime? FinishedAt,
    decimal? EstimateUsd,
    decimal? CostUsd);

/// <summary>A kind of thing Higgsfield makes, and its presets in the order they are offered.</summary>
public sealed record SocialGenerationKindResponse(SocialGenerationKind Kind, bool IsVideo, bool TakesTwoPictures, IReadOnlyList<string> Presets);

/// <summary>The newest jobs, and what can be made.</summary>
/// <param name="Available">Whether Higgsfield is set up on this server; nothing can be made while it isn't.</param>
/// <param name="CanMake">Whether the caller may make media.</param>
/// <param name="Month">The month's spending; null for those who don't see prices.</param>
/// <param name="Durations">A video's lengths, in seconds.</param>
public sealed record SocialGenerationsResponse(
    IReadOnlyList<SocialGenerationResponse> Items,
    bool Available,
    bool CanMake,
    SocialGenerationMonthResponse? Month,
    IReadOnlyList<SocialGenerationKindResponse> Kinds,
    IReadOnlyList<int> Durations);
