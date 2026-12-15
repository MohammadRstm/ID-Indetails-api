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
                 "transition (one continuous shot from this picture to a second taken from about the same place: day to night, an empty room furnished, a render to the house as built), " +
                 "relight (the same picture in another light) or stage (an empty room furnished: it shows what the room could be, never built work).")]
    public required SocialGenerationKind Kind { get; init; }

    [Description("The library picture it is made from (get_social_library): a ready photo, never a video.")]
    public required long PictureId { get; init; }

    [Description("For a transition only: the library picture it ends on, taken from about the same place. For day_to_night, this picture's dusk or night relight; for empty_to_furnished, this room staged.")]
    public long? EndPictureId { get; init; }

    [Description(PresetWords)]
    public required string Preset { get; init; }

    [Description("A video's length: 5 or 10 seconds. Leave out for 5, and for a picture.")]
    public int? Seconds { get; init; }

    [Description("Anything else to ask for, in the user's own words, at most 300 characters. Higgsfield is always told to keep the building as it is.")]
    public string? Note { get; init; }

    /// <summary>Every kind's presets, as <see cref="SocialGenerationRules"/> offers them; a test keeps the two together.</summary>
    public const string PresetWords =
        "The camera move, light or style. animate: push_in, orbit (a short arc), pan, rise (a short lift) or gentle_life (the camera stays still, only nature moves). " +
        "transition: smooth (one slow camera move), day_to_night (the camera locked, the light changing) or empty_to_furnished (the camera locked, the furniture appearing). " +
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
        var (request, source, end, estimate) = await SocialMaking.CheckAsync(input, context, assets, generations, cancellationToken);
        var kind = request.Kind!.Value;
        if (SocialGenerationRules.CheckCap(estimate.Month.UsedUsd, estimate.Usd, estimate.Month.CapUsd) is { } over)
        {
            throw new ProtonToolInputException($"{over.Message} Tell the user; the cap is a server setting.");
        }

        var price = $"{MoneyText.Phrase(estimate.Usd)} USD";
        var left = estimate.Month.CapUsd - estimate.Month.UsedUsd - estimate.Usd;
        var changes = new List<ProtonChange>
        {
            new("Make", null, SocialMaking.What(kind, request.Preset, request.DurationSeconds)),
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
            $"Asked Higgsfield to make {SocialMaking.What(job.Kind, job.Preset, job.DurationSeconds).ToLowerInvariant()} from {job.Source.Name}. " +
            "It lands in the library in a few minutes, and the user is told when it's ready.",
            "social_generation", job.Id, []);
    }
}

/// <summary>What the make card and the plan run's tool share: the request built and checked, its pictures, and its price.</summary>
internal static class SocialMaking
{
    /// <summary>
    /// The request from the model's input, validated like the endpoint's, its pictures (ready photos only) and Higgsfield's
    /// price with the month so far. Refuses, in the model's words, a choice Higgsfield doesn't offer and a server without it.
    /// </summary>
    public static async Task<(CreateSocialGenerationRequest Request, SocialAssetResponse Source, SocialAssetResponse? End, SocialGenerationEstimateResponse Estimate)> CheckAsync(
        SocialMakeInput input, ProtonToolContext context, ISocialAssetService assets, ISocialGenerationService generations, CancellationToken cancellationToken)
    {
        var kind = input.Kind;
        var request = new CreateSocialGenerationRequest
        {
            Kind = kind,
            SourceAssetId = input.PictureId,
            SecondAssetId = input.EndPictureId,
            Preset = input.Preset.Trim(),
            DurationSeconds = SocialGenerationRules.IsVideo(kind) ? input.Seconds ?? SocialGenerationRules.Durations[0] : input.Seconds,
            Note = MoneyText.Clean(input.Note),
        };
        await context.ValidateAsync(request, cancellationToken);
        if (SocialGenerationRules.CheckChoice(kind, request.Preset, request.DurationSeconds, request.SecondAssetId.HasValue) is { } wrong)
        {
            throw new ProtonToolInputException(wrong.Message);
        }

        var source = await PictureAsync(assets, input.PictureId, cancellationToken);
        var end = input.EndPictureId is { } endId ? await PictureAsync(assets, endId, cancellationToken) : null;

        // also refuses, with its own words, while Higgsfield isn't set up
        var estimate = await generations.EstimateAsync(
            new SocialGenerationEstimateQuery { Kind = kind, DurationSeconds = request.DurationSeconds }, cancellationToken);
        return (request, source, end, estimate);
    }

    /// <summary>A ready photo of the library; Higgsfield makes nothing from a video.</summary>
    private static async Task<SocialAssetResponse> PictureAsync(ISocialAssetService assets, long id, CancellationToken cancellationToken)
    {
        var item = (await assets.GetAsync(id, cancellationToken)).Asset;
        return item is { Kind: SocialAssetKind.Photo, Status: SocialAssetStatus.Ready }
            ? item
            : throw new ProtonToolInputException($"{item.Name} (#{item.Id}) isn't a ready picture: Higgsfield makes media from pictures only.");
    }

    /// <summary>"A short video, orbit, 5 seconds".</summary>
    public static string What(SocialGenerationKind kind, string preset, int? seconds)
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

/// <summary>
/// Has Higgsfield make media for the campaign a "Plan with Proton" run is planning, at once and with no card: the person
/// who started the run gave it money for media, and each job is held to that and to the month's cap. Only inside such
/// a run's first question; in the chat it refuses and points to the card (docs/business-rules-review.md S26).
/// </summary>
public sealed class MakeSocialMediaTool(ISocialAssetService assets, ISocialGenerationService generations)
    : ProtonActionTool<SocialMakeInput, MakeSocialMediaArgs>
{
    public const string ToolName = "make_social_media";

    public override string Name => ToolName;

    public override string Description =>
        "Only while planning a campaign in a Plan with Proton run that was given money for media: have Higgsfield (AI) make " +
        "a video or a picture from library pictures for the campaign's posts, at once and with no card. Each costs money " +
        "from what the run was given and from the month's cap. It is made in a few minutes and lands in the library marked " +
        "as made with AI. Make only what the posts need, from the campaign project's own pictures, preferring animating or " +
        "relighting real pictures. In a chat it refuses: use propose_social_media_make there.";

    public override ProtonActionRisk Risk => ProtonActionRisk.Medium;

    public override bool RunsAtOnce => true;

    public override string? OnlyInDomain => DomainCodes.Social;

    public override ProtonEndpoint Endpoint { get; } = ProtonEndpoint.OfWrite<SocialGenerationsController>(nameof(SocialGenerationsController.Create));

    protected override async Task<(MakeSocialMediaArgs, ProtonPreview, ProtonRef?)> ProposeAsync(
        SocialMakeInput input, ProtonToolContext context, CancellationToken cancellationToken)
    {
        if (context.PlanMedia is not { LimitUsd: > 0 } run)
        {
            throw new ProtonToolInputException(
                "make_social_media works only while planning a Plan with Proton run that was given money for media. " +
                "Here, propose it with propose_social_media_make, so the user sees the price first.");
        }

        var (request, source, end, estimate) = await SocialMaking.CheckAsync(input, context, assets, generations, cancellationToken);
        var kind = request.Kind!.Value;
        if (SocialGenerationRules.CheckCap(estimate.Month.UsedUsd, estimate.Usd, estimate.Month.CapUsd) is { } over)
        {
            throw new ProtonToolInputException($"{over.Message} Make nothing more; plan the posts with the pictures there are.");
        }

        var price = $"{MoneyText.Phrase(estimate.Usd)} USD";
        var changes = new List<ProtonChange>
        {
            new("Make", null, SocialMaking.What(kind, request.Preset, request.DurationSeconds)),
            new("From", null, source.Name),
        };
        if (end is not null)
        {
            changes.Add(new ProtonChange("Ends on", null, end.Name));
        }

        changes.Add(new ProtonChange("Costs about", null, price));
        return (new MakeSocialMediaArgs(request, run.RunId, run.LimitUsd),
            new ProtonPreview("Make with Higgsfield for the plan", changes,
                "Made for a Plan with Proton run, within the money it was given for media.", Area: DomainCodes.Social),
            null);
    }

    protected override object RequestOf(MakeSocialMediaArgs args) => args.Request;

    protected override async Task<ProtonActionDone> ExecuteAsync(MakeSocialMediaArgs args, ProtonToolContext context, CancellationToken cancellationToken)
    {
        // past the run's money or the month's cap, it is refused in the service's words, under the cap's lock
        var job = await generations.CreateForPlanAsync(args.Request, args.RunId, args.LimitUsd, cancellationToken);
        return new ProtonActionDone(
            $"Asked Higgsfield to make {SocialMaking.What(job.Kind, job.Preset, job.DurationSeconds).ToLowerInvariant()} from {job.Source.Name} " +
            $"(job {job.Id}). It is made before the posts are planned; what is ready by then is named to you.",
            "social_generation", job.Id, []);
    }
}

/// <param name="RunId">The run it is made for.</param>
/// <param name="LimitUsd">What the run was given for media.</param>
public sealed record MakeSocialMediaArgs(CreateSocialGenerationRequest Request, long RunId, decimal LimitUsd);
