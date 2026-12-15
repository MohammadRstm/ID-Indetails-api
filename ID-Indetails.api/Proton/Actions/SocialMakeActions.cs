using System.ComponentModel;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Controllers;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.DTO.Response.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Proton.Tools;
using ID_Indetails.api.Services.Social.Abstraction;

namespace ID_Indetails.api.Proton.Actions;

public sealed record SocialMakeInput : ProtonActionInput
{
    [Description("What to make: animate (a short video of the picture: the camera moves slowly, or only nature moves), " +
                 "transition (one continuous move from this picture to a second, such as a render to the house as built), " +
                 "relight (the same picture in another light) or stage (an empty room furnished: it shows what the room could be, never built work).")]
    public required SocialGenerationKind Kind { get; init; }

    [Description("The library picture it is made from (get_social_library): a ready photo, never a video.")]
    public required long PictureId { get; init; }

    [Description("For a transition only: the library picture it ends on.")]
    public long? EndPictureId { get; init; }

    [Description(PresetWords)]
    public required string Preset { get; init; }

    [Description("A video's length: 5 or 10 seconds. Leave out for 5, and for a picture.")]
    public int? Seconds { get; init; }

    [Description("Anything else to ask for, in the user's own words, at most 300 characters. Higgsfield is always told to keep the building as it is.")]
    public string? Note { get; init; }

    /// <summary>Every kind's presets, as <see cref="SocialGenerationRules"/> offers them; a test keeps the two together.</summary>
    public const string PresetWords =
        "The camera move, light or style. animate: push_in, orbit, pan, rise or gentle_life (the camera stays still). transition: smooth. " +
        "relight: golden_hour, dusk, night, overcast or rain. stage: contemporary, warm_minimal, classic or mediterranean.";
}

public sealed record SocialMakeArgs(CreateSocialGenerationRequest Request);

/// <summary>
/// Asks Higgsfield to make a video or a picture from library pictures: it spends the company's money, so the card shows
/// the price and the month's spending, and names the price to check. Only for someone who makes media (social:manage),
/// with the Social family on. The cap is checked again when it runs, and it is made in the background.
/// </summary>
public sealed class ProposeSocialMediaMakeTool(ISocialAssetService assets, ISocialGenerationService generations)
    : ProtonActionTool<SocialMakeInput, SocialMakeArgs>
{
    public const string ToolName = "propose_social_media_make";

    public override string Name => ToolName;

    public override string Description =>
        "Propose having Higgsfield (AI) make post media from library pictures: a short video of a picture, a transition from one " +
        "picture to another, the picture in another light, or an empty room furnished. It costs money: the card shows the price " +
        "and this month's spending against the cap, and the user checks the price before confirming. It is made in the " +
        "background in a few minutes and lands in the library marked as made with AI; the user is told when it's ready. Prefer " +
        "animating or relighting real pictures to imagining new ones, and never caption a furnished room or a render as built work.";

    public override ProtonActionRisk Risk => ProtonActionRisk.Medium;

    public override string? OnlyInDomain => DomainCodes.Social;

    public override ProtonEndpoint Endpoint { get; } = ProtonEndpoint.OfWrite<SocialGenerationsController>(nameof(SocialGenerationsController.Create));

    protected override async Task<(SocialMakeArgs, ProtonPreview, ProtonRef?)> ProposeAsync(
        SocialMakeInput input, ProtonToolContext context, CancellationToken cancellationToken)
    {
        var kind = input.Kind;
        var video = SocialGenerationRules.IsVideo(kind);
        var request = new CreateSocialGenerationRequest
        {
            Kind = kind,
            SourceAssetId = input.PictureId,
            SecondAssetId = input.EndPictureId,
            Preset = input.Preset.Trim(),
            DurationSeconds = video ? input.Seconds ?? SocialGenerationRules.Durations[0] : input.Seconds,
            Note = MoneyText.Clean(input.Note),
        };
        await context.ValidateAsync(request, cancellationToken);
        if (SocialGenerationRules.CheckChoice(kind, request.Preset, request.DurationSeconds, request.SecondAssetId.HasValue) is { } wrong)
        {
            throw new ProtonToolInputException(wrong.Message);
        }

        var source = await PictureAsync(input.PictureId, cancellationToken);
        var end = input.EndPictureId is { } endId ? await PictureAsync(endId, cancellationToken) : null;

        // also refuses, with its own words, while Higgsfield isn't set up
        var estimate = await generations.EstimateAsync(
            new SocialGenerationEstimateQuery { Kind = kind, DurationSeconds = request.DurationSeconds }, cancellationToken);
        if (SocialGenerationRules.CheckCap(estimate.Month.UsedUsd, estimate.Usd, estimate.Month.CapUsd) is { } over)
        {
            throw new ProtonToolInputException($"{over.Message} Tell the user; the cap is a server setting.");
        }

        var price = $"{MoneyText.Phrase(estimate.Usd)} USD";
        var left = estimate.Month.CapUsd - estimate.Month.UsedUsd - estimate.Usd;
        var changes = new List<ProtonChange>
        {
            new("Make", null, What(kind, request.Preset, request.DurationSeconds)),
            new("From", null, source.Name),
        };
        if (end is not null)
        {
            changes.Add(new ProtonChange("Ends on", null, end.Name));
        }

        if (request.Note is { } note)
        {
            changes.Add(new ProtonChange("Note", null, note));
        }

        changes.Add(new ProtonChange("Costs about", null, price));
        changes.Add(new ProtonChange("This month", null,
            $"{MoneyText.Phrase(estimate.Month.UsedUsd)} of {MoneyText.Phrase(estimate.Month.CapUsd)} USD spent; {MoneyText.Phrase(left)} USD left after this"));

        var made = kind == SocialGenerationKind.Stage
            ? " It shows what the room could be: it is never captioned as built work."
            : "";
        return (new SocialMakeArgs(request),
            new ProtonPreview(
                "Make with Higgsfield",
                changes,
                "Higgsfield makes it in the background in a few minutes, and it lands in the library marked as made with AI. " +
                $"Nothing is charged if it fails or is refused.{made}",
                Confirm: ProtonConfirm.Typed, Phrase: price, Area: DomainCodes.Social),
            null);
    }

    protected override object RequestOf(SocialMakeArgs args) => args.Request;

    protected override async Task<ProtonActionDone> ExecuteAsync(SocialMakeArgs args, ProtonToolContext context, CancellationToken cancellationToken)
    {
        var job = await generations.CreateAsync(args.Request, byProton: true, cancellationToken);
        return new ProtonActionDone(
            $"Asked Higgsfield to make {What(job.Kind, job.Preset, job.DurationSeconds).ToLowerInvariant()} from {job.Source.Name}. " +
            "It lands in the library in a few minutes, and the user is told when it's ready.",
            "social_generation", job.Id, []);
    }

    /// <summary>A ready photo of the library; Higgsfield makes nothing from a video.</summary>
    private async Task<SocialAssetResponse> PictureAsync(long id, CancellationToken cancellationToken)
    {
        var item = (await assets.GetAsync(id, cancellationToken)).Asset;
        return item is { Kind: SocialAssetKind.Photo, Status: SocialAssetStatus.Ready }
            ? item
            : throw new ProtonToolInputException($"{item.Name} (#{item.Id}) isn't a ready picture: Higgsfield makes media from pictures only.");
    }

    /// <summary>"A short video, orbit, 5 seconds".</summary>
    private static string What(SocialGenerationKind kind, string preset, int? seconds)
    {
        var what = kind switch
        {
            SocialGenerationKind.Animate => "A short video",
            SocialGenerationKind.Transition => "A move from one picture to another",
            SocialGenerationKind.Relight => "Another light",
            _ => "The room furnished",
        };
        return $"{what}, {preset.Replace('_', ' ')}{(seconds is { } s ? $", {s} seconds" : "")}";
    }
}
