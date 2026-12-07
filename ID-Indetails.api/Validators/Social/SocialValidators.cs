using FluentValidation;
using ID_Indetails.api.Business.Portal;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.DTO.Request.Social;

namespace ID_Indetails.api.Validators.Social;

public sealed class UpdateSocialSettingsRequestValidator : AbstractValidator<UpdateSocialSettingsRequest>
{
    public UpdateSocialSettingsRequestValidator()
    {
        RuleFor(x => x.RetentionDays)
            .InclusiveBetween(SocialRules.MinRetentionDays, SocialRules.MaxRetentionDays)
            .WithMessage($"Media can be kept from {SocialRules.MinRetentionDays} to {SocialRules.MaxRetentionDays} days.");
    }
}

public sealed class SocialAssetsQueryValidator : AbstractValidator<SocialAssetsQuery>
{
    public SocialAssetsQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1).WithMessage("Pages start at 1.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100).WithMessage("A page holds 1 to 100 items.");
        RuleFor(x => x.Search).MaximumLength(100).WithMessage("Search for at most 100 characters.");
        RuleFor(x => x.Source).IsInEnum().WithMessage("Choose where the items came from.").When(x => x.Source is not null);
        RuleFor(x => x.Status).IsInEnum().WithMessage("Choose a status.").When(x => x.Status is not null);
        RuleFor(x => x.Kind).IsInEnum().WithMessage("Choose pictures or videos.").When(x => x.Kind is not null);
    }
}

public sealed class StartSocialUploadRequestValidator : AbstractValidator<StartSocialUploadRequest>
{
    public StartSocialUploadRequestValidator()
    {
        RuleFor(x => x.ClientToken)
            .NotEmpty().WithMessage("The upload token is missing.")
            .MaximumLength(64).WithMessage("The upload token is invalid.");

        RuleFor(x => x.FileName)
            .NotEmpty().WithMessage("The file has no name.")
            .MaximumLength(1000).WithMessage("The file name is too long.");

        RuleFor(x => x.Size).GreaterThan(0).WithMessage("The file is empty.");
    }
}

public sealed class SocialPartLinksRequestValidator : AbstractValidator<SocialPartLinksRequest>
{
    public SocialPartLinksRequestValidator()
    {
        RuleFor(x => x.PartNumbers)
            .NotEmpty().WithMessage("Ask for at least one part.")
            .Must(p => p.Count <= 100).WithMessage("Ask for at most 100 parts at a time.");

        RuleForEach(x => x.PartNumbers)
            .InclusiveBetween(1, PortalContentRules.MaxParts).WithMessage("That part number doesn't exist.");
    }
}

public sealed class UpdateSocialAssetRequestValidator : AbstractValidator<UpdateSocialAssetRequest>
{
    public UpdateSocialAssetRequestValidator()
    {
        RuleFor(x => x.Name)
            .Must(name => !string.IsNullOrWhiteSpace(name)).WithMessage("Give the item a name.")
            .MaximumLength(SocialMediaRules.MaxNameLength).WithMessage($"A name can be at most {SocialMediaRules.MaxNameLength} characters.");
        RuleFor(x => x.Note).MaximumLength(SocialMediaRules.MaxNoteLength).WithMessage($"A note can be at most {SocialMediaRules.MaxNoteLength} characters.");
        RuleFor(x => x.Credit).MaximumLength(SocialMediaRules.MaxCreditLength).WithMessage($"A credit can be at most {SocialMediaRules.MaxCreditLength} characters.");
    }
}

public sealed class ImportWebsitePicturesRequestValidator : AbstractValidator<ImportWebsitePicturesRequest>
{
    public ImportWebsitePicturesRequestValidator()
    {
        RuleFor(x => x.FileIds)
            .NotEmpty().WithMessage("Choose at least one picture.")
            .Must(ids => ids.Count <= SocialMediaRules.MaxImport).WithMessage($"Bring in at most {SocialMediaRules.MaxImport} pictures at a time.");
    }
}

public sealed class SocialPostRequestValidator : AbstractValidator<SocialPostRequest>
{
    public SocialPostRequestValidator()
    {
        RuleFor(x => x.Caption)
            .NotNull().WithMessage("The text is missing.")
            .MaximumLength(SocialPostRules.FacebookCaptionLength).WithMessage($"The text can be at most {SocialPostRules.FacebookCaptionLength:N0} characters.");
        RuleFor(x => x.Pillar).MaximumLength(SocialPostRules.PillarLength).WithMessage($"The kind of content can be at most {SocialPostRules.PillarLength} characters.");

        RuleFor(x => x.Media)
            .NotNull().WithMessage("The pictures are missing.")
            .Must(media => media.Count <= SocialPostRules.MaxMedia).WithMessage($"A post holds at most {SocialPostRules.MaxMedia} pictures.")
            .Must(media => media.Select(m => m.AssetId).Distinct().Count() == media.Count).WithMessage("A picture is in the post twice.");
        RuleForEach(x => x.Media).ChildRules(media =>
        {
            media.RuleFor(m => m.AssetId).GreaterThan(0).WithMessage("Choose a picture from the library.");
            media.RuleFor(m => m.AltText).MaximumLength(SocialPostRules.AltTextLength)
                .WithMessage($"A picture's description can be at most {SocialPostRules.AltTextLength:N0} characters.");
        });

        RuleFor(x => x.Targets)
            .NotNull().WithMessage("The places to post to are missing.")
            .Must(targets => targets.Count <= 12).WithMessage("That is too many places to post to.")
            .Must(targets => targets.Select(t => (t.AccountId, t.Placement)).Distinct().Count() == targets.Count)
            .WithMessage("A place to post to is chosen twice.");
        RuleForEach(x => x.Targets).ChildRules(target =>
        {
            target.RuleFor(t => t.AccountId).GreaterThan(0).WithMessage("Choose an account.");
            target.RuleFor(t => t.Placement).IsInEnum().WithMessage("Choose where on the account it goes.");
            target.RuleFor(t => t.Caption).MaximumLength(SocialPostRules.FacebookCaptionLength)
                .WithMessage($"The text can be at most {SocialPostRules.FacebookCaptionLength:N0} characters.");
        });
    }
}

public sealed class ScheduleSocialPostsWithNoticeRequestValidator : AbstractValidator<ScheduleSocialPostsWithNoticeRequest>
{
    public ScheduleSocialPostsWithNoticeRequestValidator()
    {
        RuleFor(x => x.Posts)
            .NotEmpty().WithMessage("Say which posts to schedule.")
            .Must(posts => posts.Count <= SocialPostFlow.MaxNoticePosts).WithMessage($"At most {SocialPostFlow.MaxNoticePosts} posts are scheduled at once.")
            .Must(posts => posts.Select(p => p.PostId).Distinct().Count() == posts.Count).WithMessage("A post is named twice.");
        RuleForEach(x => x.Posts).ChildRules(post => post.RuleFor(p => p.PostId).GreaterThan(0).WithMessage("Say which post."));
    }
}

public sealed class SocialScheduledPostsRequestValidator : AbstractValidator<SocialScheduledPostsRequest>
{
    public SocialScheduledPostsRequestValidator()
    {
        RuleFor(x => x.Posts)
            .NotEmpty().WithMessage("Say which posts to add.")
            .Must(posts => posts.Count <= SocialCampaignRules.MaxPlannedPosts).WithMessage($"A plan holds 1 to {SocialCampaignRules.MaxPlannedPosts} posts.");
        RuleForEach(x => x.Posts).ChildRules(post => post.RuleFor(p => p.Post).NotNull().WithMessage("A post is missing.").SetValidator(new SocialPostRequestValidator()));
    }
}

public sealed class SocialScheduledCampaignRequestValidator : AbstractValidator<SocialScheduledCampaignRequest>
{
    public SocialScheduledCampaignRequestValidator()
    {
        RuleFor(x => x.Campaign).NotNull().WithMessage("The campaign is missing.").SetValidator(new SocialCampaignRequestValidator());
        RuleFor(x => x.Posts)
            .NotEmpty().WithMessage("A campaign made this way has at least one post.")
            .Must(posts => posts.Count <= SocialCampaignRules.MaxPlannedPosts).WithMessage($"A plan holds 1 to {SocialCampaignRules.MaxPlannedPosts} posts.");
        RuleForEach(x => x.Posts).ChildRules(post => post.RuleFor(p => p.Post).NotNull().WithMessage("A post is missing.").SetValidator(new SocialPostRequestValidator()));
    }
}

public sealed class SocialVideoCutRequestValidator : AbstractValidator<SocialVideoCutRequest>
{
    public SocialVideoCutRequestValidator()
    {
        RuleFor(x => x.Start).InclusiveBetween(0, SocialVideoRules.MaxMinutes * 60).WithMessage("The cut starts inside the video.");
        RuleFor(x => x.End).GreaterThan(x => x.Start).WithMessage("The cut ends after it starts.").When(x => x.End is not null);
        RuleFor(x => x.CoverAt).GreaterThanOrEqualTo(0).WithMessage("The cover is a moment of the cut.").When(x => x.CoverAt is not null);
        RuleFor(x => x.Title).MaximumLength(SocialVideoRules.TitleLength).WithMessage($"A title can be at most {SocialVideoRules.TitleLength} characters.");
    }
}

public sealed class SocialPostsQueryValidator : AbstractValidator<SocialPostsQuery>
{
    public const int SearchLength = 100;

    public SocialPostsQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1).WithMessage("Pages start at 1.");
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100).WithMessage("A page holds 1 to 100 posts.");
        RuleFor(x => x.Status).IsInEnum().WithMessage("Choose a status.").When(x => x.Status is not null);
        RuleFor(x => x.Platform).IsInEnum().WithMessage("Choose Facebook or Instagram.").When(x => x.Platform is not null);
        RuleFor(x => x.Search).MaximumLength(SearchLength).WithMessage($"Search for at most {SearchLength} characters.");
        RuleFor(x => x).Must(x => x.From is null || x.To is null || x.From <= x.To).WithName("to").WithMessage("The last day comes before the first.");
    }
}

public sealed class ScheduleSocialPostRequestValidator : AbstractValidator<ScheduleSocialPostRequest>
{
    public ScheduleSocialPostRequestValidator()
    {
        RuleFor(x => x.ScheduledAt).NotEqual(default(DateTime)).WithMessage("Choose when it goes out.");
    }
}

public sealed class SubmitSocialPostRequestValidator : AbstractValidator<SubmitSocialPostRequest>
{
    public SubmitSocialPostRequestValidator()
    {
        RuleFor(x => x.ScheduledAt).NotEqual(default(DateTime)).WithMessage("Choose a time, or leave it empty.").When(x => x.ScheduledAt is not null);
    }
}

public sealed class ReturnSocialPostRequestValidator : AbstractValidator<ReturnSocialPostRequest>
{
    public ReturnSocialPostRequestValidator()
    {
        RuleFor(x => x.Note).MaximumLength(SocialPostFlow.ReturnNoteLength).WithMessage($"The note can be at most {SocialPostFlow.ReturnNoteLength} characters.");
    }
}

public sealed class SocialCalendarQueryValidator : AbstractValidator<SocialCalendarQuery>
{
    public SocialCalendarQueryValidator()
    {
        RuleFor(x => x.From).NotEqual(default(DateOnly)).WithMessage("The first day is missing.");
        RuleFor(x => x.To).NotEqual(default(DateOnly)).WithMessage("The last day is missing.");
        RuleFor(x => x.To)
            .Must((query, to) => to >= query.From).WithMessage("The last day comes before the first.")
            .Must((query, to) => to.DayNumber - query.From.DayNumber < SocialPostFlow.MaxCalendarDays)
            .WithMessage($"The calendar shows at most {SocialPostFlow.MaxCalendarDays} days at a time.")
            .When(x => x.From != default && x.To != default);
    }
}

public sealed class UpdateSocialBrandingRequestValidator : AbstractValidator<UpdateSocialBrandingRequest>
{
    public UpdateSocialBrandingRequestValidator()
    {
        RuleFor(x => x.LogoAssetId).GreaterThan(0).WithMessage("Choose a picture from the library.").When(x => x.LogoAssetId is not null);
        RuleFor(x => x.CaptionSignOff).MaximumLength(SocialRules.MaxSignOffLength).WithMessage($"The closing line can be at most {SocialRules.MaxSignOffLength} characters.");
    }
}

public sealed class SocialCampaignRequestValidator : AbstractValidator<SocialCampaignRequest>
{
    public SocialCampaignRequestValidator()
    {
        RuleFor(x => x.Name)
            .Must(name => !string.IsNullOrWhiteSpace(name)).WithMessage("Give the campaign a name.")
            .MaximumLength(SocialCampaignRules.MaxNameLength).WithMessage($"A name can be at most {SocialCampaignRules.MaxNameLength} characters.");
        RuleFor(x => x.Brief).MaximumLength(SocialCampaignRules.MaxBriefLength).WithMessage($"The brief can be at most {SocialCampaignRules.MaxBriefLength:N0} characters.");
        RuleFor(x => x.WebsiteProjectId).GreaterThan(0).WithMessage("Choose a website project.").When(x => x.WebsiteProjectId is not null);
        RuleFor(x => x.ProjectId).GreaterThan(0).WithMessage("Choose a project.").When(x => x.ProjectId is not null);
    }
}

public sealed class ImportProjectPicturesRequestValidator : AbstractValidator<ImportProjectPicturesRequest>
{
    public ImportProjectPicturesRequestValidator()
    {
        RuleFor(x => x.ProjectId).GreaterThan(0).WithMessage("Choose a project.");
        RuleFor(x => x.ItemIds)
            .NotEmpty().WithMessage("Choose at least one picture.")
            .Must(ids => ids.Count <= SocialCampaignRules.MaxProjectPictures)
            .WithMessage($"Bring in at most {SocialCampaignRules.MaxProjectPictures} pictures at a time.");
    }
}

public sealed class SocialAnalyticsQueryValidator : AbstractValidator<SocialAnalyticsQuery>
{
    public SocialAnalyticsQueryValidator()
    {
        RuleFor(x => x.To)
            .Must((query, to) => to >= query.From).WithMessage("The last day comes before the first.")
            .Must((query, to) => to!.Value.DayNumber - query.From!.Value.DayNumber < SocialAnalyticsRules.MaxRangeDays)
            .WithMessage($"The figures cover at most {SocialAnalyticsRules.MaxRangeDays} days at a time.")
            .When(x => x.From is not null && x.To is not null);
    }
}

public sealed class SocialPermissionLetterRequestValidator : AbstractValidator<SocialPermissionLetterRequest>
{
    public SocialPermissionLetterRequestValidator()
    {
        RuleFor(x => x.ClientName)
            .Must(name => !string.IsNullOrWhiteSpace(name)).WithMessage("Say who the letter is to.")
            .MaximumLength(SocialPermissionLetterRules.MaxClientNameLength)
            .WithMessage($"The name can be at most {SocialPermissionLetterRules.MaxClientNameLength} characters.");
        RuleFor(x => x.ProjectTitle)
            .Must(title => !string.IsNullOrWhiteSpace(title)).WithMessage("Name the project.")
            .MaximumLength(SocialPermissionLetterRules.MaxProjectTitleLength)
            .WithMessage($"The project's name can be at most {SocialPermissionLetterRules.MaxProjectTitleLength} characters.");
        RuleFor(x => x.WhatIsShared)
            .Must(shared => !string.IsNullOrWhiteSpace(shared)).WithMessage("Say what would be shared.")
            .MaximumLength(SocialPermissionLetterRules.MaxSharedLength)
            .WithMessage($"What would be shared can be at most {SocialPermissionLetterRules.MaxSharedLength:N0} characters.");
        RuleFor(x => x.Platforms)
            .NotEmpty().WithMessage("Choose where it would be shown.")
            .Must(platforms => platforms.Distinct().Count() == platforms.Count).WithMessage("A platform is chosen twice.");
        RuleForEach(x => x.Platforms).IsInEnum().WithMessage("Choose Facebook or Instagram.");
        RuleFor(x => x.Credit).MaximumLength(SocialPermissionLetterRules.MaxCreditLength)
            .WithMessage($"How the client is named can be at most {SocialPermissionLetterRules.MaxCreditLength} characters.");
    }
}

public sealed class SendSocialPermissionLetterRequestValidator : AbstractValidator<SendSocialPermissionLetterRequest>
{
    public SendSocialPermissionLetterRequestValidator()
    {
        RuleFor(x => x.Letter).NotNull().WithMessage("The letter is missing.").SetValidator(new SocialPermissionLetterRequestValidator());
        RuleFor(x => x.To)
            .Must(to => !string.IsNullOrWhiteSpace(to)).WithMessage("Enter the client's email address.")
            .EmailAddress().WithMessage("Enter a valid email address.")
            .MaximumLength(254).WithMessage("That email address is too long.");
        RuleFor(x => x.Message).MaximumLength(SocialPermissionLetterRules.MaxMessageLength)
            .WithMessage($"The message can be at most {SocialPermissionLetterRules.MaxMessageLength:N0} characters.");
    }
}
