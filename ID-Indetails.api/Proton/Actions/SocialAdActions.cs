using System.ComponentModel;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Controllers;
using ID_Indetails.api.DTO.Request.Social;
using ID_Indetails.api.Enums;
using ID_Indetails.api.Proton.Tools;
using ID_Indetails.api.Services.Social.Abstraction;

namespace ID_Indetails.api.Proton.Actions;

public sealed record SocialBoostActionInput : ProtonActionInput
{
    [Description("The published post's id.")]
    public required long PostId { get; init; }

    [Description("Which of its places to boost: facebook or instagram. Its post or reel there must have gone out.")]
    public required SocialPlatform Platform { get; init; }

    [Description("What the boost is for: seen (shown to as many people as the budget reaches) or messages (people write to the company). " +
                 "A leads boost needs one of the Page's forms: send the user to the post's Boost window for it.")]
    public required SocialAdGoal Goal { get; init; }

    [Description("A budget per day, exactly as the user gave it, in the ad account's currency. Give this or totalBudget.")]
    public decimal? DailyBudget { get; init; }

    [Description("A budget for the whole boost, exactly as the user gave it. Give this or dailyBudget.")]
    public decimal? TotalBudget { get; init; }

    [Description("How many days it runs from now, 1 to 90.")]
    public required int Days { get; init; }

    [Description("The countries it shows in, as two-letter codes (LB for Lebanon). Cities and radiuses are chosen in the Boost window.")]
    public required IReadOnlyList<string> Countries { get; init; }

    [Description("The youngest age it shows to, 18 to 65. Leave out for 18.")]
    public int? AgeMin { get; init; }

    [Description("The oldest age, 18 to 65 (65 means 65 and over). Leave out for 65.")]
    public int? AgeMax { get; init; }

    [Description("Show it on Facebook too. Leave out for both platforms.")]
    public bool? Facebook { get; init; }

    [Description("Show it on Instagram too. Leave out for both platforms.")]
    public bool? Instagram { get; init; }

    [Description("For a messages boost: messenger or instagram_direct.")]
    public SocialAdChat? Chat { get; init; }

    [Description("True when the ad is about selling or renting homes: Meta then shows it to every age and needs no interests.")]
    public bool? Housing { get; init; }
}

public sealed record SocialBoostArgs(BoostSocialPostRequest Request);

/// <summary>
/// Spends the company's money on a boost of a published post. The strongest card, naming the amount, for someone who
/// manages ads (super admins); the amount is one the user gave. The caps and Meta's rules are checked again when it runs.
/// </summary>
public sealed class ProposeSocialBoostTool(ISocialPostService posts, ISocialAdsService ads) : ProtonActionTool<SocialBoostActionInput, SocialBoostArgs>
{
    public override string Name => "propose_social_boost";

    public override string Description =>
        "Propose boosting a published Facebook or Instagram post with the company's money: what it is for (being seen or " +
        "messages), a daily or total budget the user gave, how many days, the countries, ages and platforms. The user " +
        "checks the amount on the card before confirming. It is a company expense, held to the spending caps. Never propose one the user didn't ask for.";

    public override ProtonActionRisk Risk => ProtonActionRisk.Medium;

    public override string? OnlyInDomain => DomainCodes.Social;

    public override ProtonEndpoint Endpoint { get; } = ProtonEndpoint.OfWrite<SocialAdsController>(nameof(SocialAdsController.Boost));

    protected override async Task<(SocialBoostArgs, ProtonPreview, ProtonRef?)> ProposeAsync(
        SocialBoostActionInput input, ProtonToolContext context, CancellationToken cancellationToken)
    {
        if (input.Goal is not (SocialAdGoal.Seen or SocialAdGoal.Messages))
        {
            throw new ProtonToolInputException("Proton boosts for being seen or for messages. A leads boost is made from the post's Boost window, where the form is chosen.");
        }

        MoneyText.RequireGiven(context, input.DailyBudget, input.TotalBudget);
        var post = await posts.GetAsync(input.PostId, cancellationToken);
        var target = post.Targets.FirstOrDefault(t => t.Platform == input.Platform && t.Placement != SocialPlacement.Story && t.Status == SocialTargetStatus.Published)
            ?? throw new ProtonToolInputException($"This post has no published post or reel on {SocialWords.Of(input.Platform)} to boost.");

        var audience = new SocialAdAudience(
            input.Countries.Select(c => c.Trim().ToUpperInvariant()).Distinct().Select(c => new SocialAdPlace(c, c, SocialAdPlaceKind.Country)).ToList(),
            input.AgeMin ?? SocialAdRules.MinAge,
            input.AgeMax ?? SocialAdRules.MaxAge,
            [],
            input.Facebook ?? true,
            input.Instagram ?? true);
        var request = new BoostSocialPostRequest
        {
            TargetId = target.Id,
            Goal = input.Goal,
            DailyBudget = input.DailyBudget,
            TotalBudget = input.TotalBudget,
            Days = input.Days,
            Audience = audience,
            Housing = input.Housing ?? false,
            Chat = input.Goal == SocialAdGoal.Messages ? input.Chat ?? SocialAdChat.Messenger : null,
        };
        await context.ValidateAsync(request, cancellationToken);

        var caps = await ads.GetCapsAsync(cancellationToken);
        var planned = SocialAdRules.Planned(request.DailyBudget, request.TotalBudget, request.Days);
        var currency = caps.Currency ?? "USD";
        var lines = new List<ProtonChange>
        {
            new("Post", null, SocialWords.Start(post.Caption, 200)),
            new("For", null, input.Goal == SocialAdGoal.Seen ? "Being seen" : $"Messages on {(request.Chat == SocialAdChat.InstagramDirect ? "Instagram" : "Messenger")}"),
            new("Budget", null, request.DailyBudget is { } daily ? $"{MoneyText.Phrase(daily)} {currency} a day for {request.Days} days" : $"{MoneyText.Phrase(request.TotalBudget!.Value)} {currency} in all over {request.Days} days"),
            new("Spends up to", null, $"{MoneyText.Phrase(planned)} {currency}"),
            new("Shown in", null, string.Join(", ", audience.Places.Select(p => p.Key))),
            new("Ages", null, $"{audience.AgeMin} to {audience.AgeMax}{(audience.AgeMax == SocialAdRules.MaxAge ? "+" : "")}"),
            new("On", null, audience is { Facebook: true, Instagram: true } ? "Facebook and Instagram" : audience.Facebook ? "Facebook" : "Instagram"),
        };
        return (new SocialBoostArgs(request),
            new ProtonPreview(
                "Boost a post", lines,
                "Meta reviews the ad, then spends up to this amount from the company's ad account. It is a company expense, held to the spending caps.",
                Confirm: ProtonConfirm.Typed, Phrase: MoneyText.Phrase(planned), Area: DomainCodes.Social),
            null);
    }

    protected override object RequestOf(SocialBoostArgs args) => args.Request;

    protected override async Task<ProtonActionDone> ExecuteAsync(SocialBoostArgs args, ProtonToolContext context, CancellationToken cancellationToken)
    {
        var done = await ads.BoostAsync(args.Request, cancellationToken);
        var message = done.Campaign.Status == SocialAdStatus.Failed
            ? $"The boost couldn't be set up: {done.Campaign.ErrorMessage} It can be tried again from the Ads page."
            : "Boosted the post. Meta reviews the ad before it starts.";
        return new ProtonActionDone(message, "social_ad", done.Campaign.Id, []);
    }
}
