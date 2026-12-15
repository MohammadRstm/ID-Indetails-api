using System.Globalization;
using System.Text.Json.Nodes;
using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Business.Portal;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Social;

/// <summary>What Higgsfield is asked, built from what the person picked, and the line every prompt carries.</summary>
public sealed record HiggsfieldRequest(string EndpointId, JsonObject Body);

/// <summary>
/// What can be made from library pictures with Higgsfield, the prompts it is sent, and the month's cap (docs/social-media.md,
/// "Made with Higgsfield"). Every prompt keeps the building as it is: only the camera, the light or the furniture change.
/// </summary>
public static class SocialGenerationRules
{
    public const int MaxNoteLength = 300;
    public const int MaxErrorLength = 300;

    /// <summary>A video's lengths, in seconds.</summary>
    public static readonly IReadOnlyList<int> Durations = [5, 10];

    /// <summary>Said in every prompt about a building, before anything else is asked.</summary>
    public const string KeepTheBuilding =
        "Keep the architecture exactly as it is in the picture: its proportions, openings, materials, colours and every line. " +
        "Do not add, remove or reshape any part of the building.";

    /// <summary>Said instead when a room is furnished: its architecture stays, only what is put in it is new.</summary>
    public const string KeepTheRoom =
        "Keep the room's architecture exactly as it is in the picture: its walls, windows, doors, ceiling, floor and built-in joinery.";

    private const string NoPeopleOrText = "No people, no text, no logos.";

    private static readonly IReadOnlyDictionary<SocialGenerationKind, IReadOnlyDictionary<string, string>> Presets =
        new Dictionary<SocialGenerationKind, IReadOnlyDictionary<string, string>>
        {
            [SocialGenerationKind.Animate] = new Dictionary<string, string>
            {
                ["push_in"] = "A slow, steady push-in towards the building.",
                ["orbit"] = "A slow, steady orbit around the building.",
                ["pan"] = "A slow, steady pan across the scene from left to right.",
                ["rise"] = "A slow crane move rising upwards.",
                ["gentle_life"] = "The camera stays still; only natural things move gently: leaves, water, clouds and the light.",
            },
            [SocialGenerationKind.Transition] = new Dictionary<string, string>
            {
                ["smooth"] = "A smooth, continuous move from the first picture to the last, as one shot, the camera moving slowly.",
            },
            [SocialGenerationKind.Relight] = new Dictionary<string, string>
            {
                ["golden_hour"] = "The same picture at golden hour, in low, warm sunlight.",
                ["dusk"] = "The same picture at dusk, with the building's lights on.",
                ["night"] = "The same picture at night, lit by the building's own lights.",
                ["overcast"] = "The same picture on a soft, overcast day.",
                ["rain"] = "The same picture in light rain, its wet surfaces reflecting the light.",
            },
            [SocialGenerationKind.Stage] = new Dictionary<string, string>
            {
                ["contemporary"] = "The same room, furnished and lived in, in a contemporary style.",
                ["warm_minimal"] = "The same room, furnished and lived in, in a warm, minimal style with natural materials.",
                ["classic"] = "The same room, furnished and lived in, in a classic style.",
                ["mediterranean"] = "The same room, furnished and lived in, in a Mediterranean style.",
            },
        };

    /// <summary>The picks of one kind, in the order they are offered.</summary>
    public static IReadOnlyList<string> PresetsOf(SocialGenerationKind kind) => [.. Presets[kind].Keys];

    public static bool IsVideo(SocialGenerationKind kind) => kind is SocialGenerationKind.Animate or SocialGenerationKind.Transition;

    /// <summary>Whether the kind takes a second picture: a transition ends on one.</summary>
    public static bool TakesTwoPictures(SocialGenerationKind kind) => kind == SocialGenerationKind.Transition;

    public static bool IsPreset(SocialGenerationKind kind, string preset) => Presets[kind].ContainsKey(preset);

    /// <summary>What a request may ask for, before any picture is looked at; null when it is fine.</summary>
    public static RuleDenial? CheckChoice(SocialGenerationKind kind, string preset, int? durationSeconds, bool hasSecondPicture)
    {
        if (!IsPreset(kind, preset))
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "preset", $"Pick one of: {string.Join(", ", PresetsOf(kind))}.");
        }

        if (IsVideo(kind) != durationSeconds.HasValue || (durationSeconds is { } seconds && !Durations.Contains(seconds)))
        {
            return RuleDenial.Invalid(
                ErrorCodes.ValidationFailed, "durationSeconds",
                IsVideo(kind) ? "A video is 5 or 10 seconds long." : "Only a video has a length.");
        }

        return TakesTwoPictures(kind) != hasSecondPicture
            ? RuleDenial.Invalid(
                ErrorCodes.ValidationFailed, "secondAssetId",
                hasSecondPicture ? "Only a transition takes a second picture." : "A transition needs the picture it ends on.")
            : null;
    }

    /// <summary>The prompt Higgsfield is sent: what is made, the line that keeps the building, then the person's own words.</summary>
    public static string Prompt(SocialGenerationKind kind, string preset, string? note)
    {
        var keep = kind == SocialGenerationKind.Stage ? KeepTheRoom : KeepTheBuilding;
        var only = kind switch
        {
            SocialGenerationKind.Animate or SocialGenerationKind.Transition => "Only the camera moves.",
            SocialGenerationKind.Relight => "Change only the light, the sky and the weather.",
            _ => "Add only furniture, rugs, lighting, plants and objects.",
        };
        var prompt = $"{Presets[kind][preset]} {keep} {only} {NoPeopleOrText}";
        return string.IsNullOrWhiteSpace(note) ? prompt : $"{prompt} Also: {note.Trim()}";
    }

    /// <summary>
    /// What Higgsfield is sent. A video starts on the picture (and a transition ends on the second); a picture is edited
    /// in the shape nearest its own, so nothing of it is cropped away.
    /// </summary>
    public static HiggsfieldRequest Request(
        SocialGenerationKind kind, string preset, int? durationSeconds, string? note,
        string pictureUrl, string? secondPictureUrl, int width, int height, string endpointId)
    {
        var prompt = Prompt(kind, preset, note);
        if (IsVideo(kind))
        {
            var body = new JsonObject
            {
                ["image_url"] = pictureUrl,
                ["prompt"] = prompt,
                ["duration"] = durationSeconds ?? Durations[0],
                // Higgsfield adds sound unless told not to; a post's sound is chosen on the platform
                ["sound"] = "off",
            };
            if (secondPictureUrl is not null)
            {
                body["last_image_url"] = secondPictureUrl;
            }

            return new HiggsfieldRequest(endpointId, body);
        }

        return new HiggsfieldRequest(endpointId, new JsonObject
        {
            ["prompt"] = prompt,
            ["image_urls"] = new JsonArray(pictureUrl),
            ["aspect_ratio"] = NearestShape(width, height),
            ["resolution"] = "2k",
        });
    }

    /// <summary>The Higgsfield model a kind is sent to.</summary>
    public static string ModelFor(SocialGenerationKind kind, string videoModel, string editModel) => IsVideo(kind) ? videoModel : editModel;

    /// <summary>The shapes the picture model makes, wide to tall.</summary>
    public static readonly IReadOnlyList<(string Name, double Ratio)> Shapes =
    [
        ("21:9", 21d / 9), ("16:9", 16d / 9), ("3:2", 3d / 2), ("4:3", 4d / 3), ("9:7", 9d / 7), ("1:1", 1),
        ("7:9", 7d / 9), ("3:4", 3d / 4), ("2:3", 2d / 3), ("9:16", 9d / 16),
    ];

    /// <summary>The shape nearest a picture's, compared on a log scale so wide and tall are treated alike.</summary>
    public static string NearestShape(int width, int height)
    {
        if (width <= 0 || height <= 0)
        {
            return "1:1";
        }

        var ratio = Math.Log((double)width / height);
        return Shapes.MinBy(s => Math.Abs(Math.Log(s.Ratio) - ratio)).Name;
    }

    /// <summary>What a kind makes, in words: "a short video".</summary>
    public static string Words(SocialGenerationKind kind) => kind switch
    {
        SocialGenerationKind.Animate => "a short video",
        SocialGenerationKind.Transition => "a move from one picture to another",
        SocialGenerationKind.Relight => "the picture in another light",
        _ => "the room furnished",
    };

    /// <summary>The name the made item takes in the library: its source's, saying what was done.</summary>
    public static string ResultName(SocialGenerationKind kind, string preset, string sourceName)
    {
        var what = kind switch
        {
            SocialGenerationKind.Animate => "animated",
            SocialGenerationKind.Transition => "transition",
            SocialGenerationKind.Relight => preset.Replace('_', ' '),
            _ => "staged",
        };
        var suffix = $" ({what})";
        var room = SocialMediaRules.MaxNameLength - suffix.Length;
        return (sourceName.Length > room ? sourceName[..room].TrimEnd() : sourceName) + suffix;
    }

    /// <summary>
    /// Whether a new job fits the month: what was made this month, the estimates of what is still being made, and
    /// this one together stay within the cap.
    /// </summary>
    public static bool Fits(decimal monthUsedUsd, decimal estimateUsd, decimal capUsd) => monthUsedUsd + estimateUsd <= capUsd;

    public static RuleDenial? CheckCap(decimal monthUsedUsd, decimal estimateUsd, decimal capUsd)
        => Fits(monthUsedUsd, estimateUsd, capUsd)
            ? null
            : RuleDenial.BusinessRule(
                ErrorCodes.SocialGenerationCapExceeded,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"This would take this month's Higgsfield spending to {monthUsedUsd + estimateUsd:0.00} USD, past its cap of {capUsd:0.00} USD."));

    /// <summary>
    /// A job for a "Plan with Proton" run fits what the run was given for media: what its jobs took so far (charged, or
    /// estimated while open) plus this one's estimate.
    /// </summary>
    public static RuleDenial? CheckRunLimit(decimal runUsedUsd, decimal estimateUsd, decimal limitUsd)
        => runUsedUsd + estimateUsd <= limitUsd
            ? null
            : RuleDenial.BusinessRule(
                ErrorCodes.SocialGenerationRunLimit,
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"This would take this plan's media to {runUsedUsd + estimateUsd:0.00} USD, past the {limitUsd:0.00} USD it was given."));

    /// <summary>A job Higgsfield has been making this long is given up on: its estimate stays as its cost, since it may still be charged.</summary>
    public static readonly TimeSpan GiveUpAfter = TimeSpan.FromMinutes(30);

    public static string Trim(string text, int max) => text.Length <= max ? text : text[..max];

    /// <summary>
    /// What a made file is, read from its first bytes, never from what Higgsfield says it is: an MP4 for a video, a JPEG,
    /// PNG or WebP for a picture. Null when it is none of them.
    /// </summary>
    public static PortalContentRules.FileType? ResultTypeOf(bool video, byte[] header)
        => (video ? ["result.mp4"] : new[] { "result.jpg", "result.png", "result.webp" })
            .Select(PortalContentRules.TypeOf)
            .FirstOrDefault(type => type is not null && PortalContentRules.MatchesContent(type, header));

    /// <summary>Whether a made file may be fetched from <paramref name="url"/>: https, on an allowed host or one of its sub-domains.</summary>
    public static bool IsAllowedResult(string url, IReadOnlyList<string> hosts)
        => Uri.TryCreate(url, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && string.IsNullOrEmpty(uri.UserInfo)
            && hosts.Any(host => uri.Host.Equals(host, StringComparison.OrdinalIgnoreCase)
                || uri.Host.EndsWith("." + host, StringComparison.OrdinalIgnoreCase));
}
