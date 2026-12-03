using System.Globalization;
using System.Text;
using System.Text.Json;
using ID_Indetails.api.Business.Common;
using ID_Indetails.api.Constants;
using ID_Indetails.api.Enums;

namespace ID_Indetails.api.Business.Social;

/// <summary>What ffprobe says of a video, as it plays: turned upright.</summary>
/// <param name="FrameRate">Pictures a second; null when it couldn't be told.</param>
public sealed record VideoFacts(int Width, int Height, double Seconds, double? FrameRate, bool HasSound);

/// <summary>
/// How a post's video is cut for a reel or a story: the part kept, whether it fills the 9:16 frame or sits whole on a
/// black ground, the moment used as its cover, a title shown over its first seconds, and the company's logo.
/// </summary>
/// <param name="Start">Where the kept part starts, in seconds from the video's start.</param>
/// <param name="End">Where it ends; null keeps it to the end.</param>
/// <param name="CoverAt">The moment of the cut used as its cover, in seconds from the cut's start.</param>
public sealed record VideoCut(double Start = 0, double? End = null, bool Fill = false, double? CoverAt = null, string? Title = null, bool Logo = false);

/// <summary>
/// The rules of video in social media (docs/social-media.md, "Video"): what the library keeps of one, how a post's
/// video is cut, and the exact instructions ffmpeg is given. Pure: nothing here runs a program or reads a file.
/// </summary>
public static class SocialVideoRules
{
    /// <summary>The longest video the library takes: Instagram's longest reel.</summary>
    public const int MaxMinutes = 15;

    /// <summary>The shortest video either platform takes.</summary>
    public const double MinSeconds = 3;

    /// <summary>The longest video a story takes.</summary>
    public const int StorySeconds = 60;

    public const int InstagramReelSeconds = MaxMinutes * 60;

    /// <summary>The working copy's longest side: full HD, which is all either platform shows.</summary>
    public const int WorkingEdge = 1920;

    /// <summary>The frame a reel or a story is made ready in.</summary>
    public const int Width = 1080;
    public const int Height = 1920;

    public const int TitleLength = 60;

    /// <summary>How long a title stays on screen.</summary>
    public const double TitleSeconds = 4;

    /// <summary>A ready file's size while it is still being made, and when it couldn't be made (<see cref="Models.SocialRender.SizeBytes"/>).</summary>
    public const long BeingMade = 0;
    public const long CouldNotBeMade = -1;

    public const string UnreadableNote = "This video couldn't be read. Save it as an MP4 (H.264) and add it again.";
    public const string TooLongNote = "A video can be at most 15 minutes long.";
    public const string TooShortNote = "A video has to be at least 3 seconds long.";
    public const string NotSetUpNote = "Videos can't be prepared on this server yet. Ask the developer to set it up.";

    /// <summary>How far a moment may pass the video's end, for the rounding of its length.</summary>
    private const double Slack = 0.05;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly string[] Quiet = ["-nostdin", "-hide_banner", "-loglevel", "error", "-y"];

    /// <summary>Only local files, read as MP4/MOV whatever they claim: a playlist or a reference inside can't reach anything else.</summary>
    private static readonly string[] Video = ["-protocol_whitelist", "file", "-f", "mov"];

    private static readonly string[] Picture = ["-protocol_whitelist", "file", "-f", "image2"];

    /// <summary>H.264 with AAC sound in an MP4 that starts playing before it has fully arrived: what both platforms take.</summary>
    private static readonly string[] Encoding =
    [
        "-c:v", "libx264", "-preset", "veryfast", "-crf", "21", "-maxrate", "10M", "-bufsize", "20M", "-pix_fmt", "yuv420p",
        "-c:a", "aac", "-b:a", "128k", "-ar", "48000", "-ac", "2", "-movflags", "+faststart", "-f", "mp4",
    ];

    /// <summary>Where a new ready video goes in the content store.</summary>
    public static string NewKey() => $"{SocialMediaRules.KeyPrefix}renders/{Guid.NewGuid():N}.mp4";

    /// <summary>The working copy's size: the video's own, made no longer than <see cref="WorkingEdge"/>, in even numbers (H.264 takes no odd side).</summary>
    public static (int Width, int Height) WorkingSize(int width, int height)
    {
        var scale = Math.Min(1d, (double)WorkingEdge / Math.Max(width, height));
        return (Even(width * scale), Even(height * scale));
    }

    /// <summary>Whether the platforms take the video's own rate (Instagram: 23 to 60 pictures a second). Otherwise it is made 30.</summary>
    public static bool KeepsRate(double? frameRate) => frameRate is >= 23 and <= 60.5;

    /// <summary>Whether a video isn't 9:16, so it has to be fitted to the frame before it can be a reel or a story.</summary>
    public static bool NeedsFitting(int width, int height)
        => Math.Abs(((double)width / height) - SocialPostRules.Vertical) > SocialPostRules.ShapeTolerance;

    /// <summary>How long the cut plays.</summary>
    public static double LengthOf(VideoCut? cut, double seconds)
        => cut is null ? seconds : Math.Max(0, Math.Min(cut.End ?? seconds, seconds) - cut.Start);

    /// <summary>Whether a cut changes nothing: the whole video, with no cover chosen, no title and no logo.</summary>
    public static bool IsPlain(VideoCut cut, double seconds)
        => cut.Start <= Slack && (cut.End is null || cut.End >= seconds - Slack) && cut.CoverAt is null && cut.Title is null && !cut.Logo;

    /// <summary>Why a cut can't be made of a video this long; null when it can.</summary>
    public static RuleDenial? CheckCut(VideoCut cut, double seconds, bool hasLogo)
    {
        if (cut.Start > seconds - MinSeconds + Slack)
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "start", $"The video is {Clock(seconds)} long, so the cut has to start earlier.");
        }

        if (cut.End > seconds + Slack)
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "end", $"The video is only {Clock(seconds)} long.");
        }

        var length = LengthOf(cut, seconds);
        if (length < MinSeconds - Slack)
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "end", "A cut has to be at least 3 seconds long.");
        }

        if (cut.CoverAt > length)
        {
            return RuleDenial.Invalid(ErrorCodes.ValidationFailed, "coverAt", "The cover has to be a moment of the cut.");
        }

        return cut.Logo && !hasLogo
            ? RuleDenial.Invalid(ErrorCodes.ValidationFailed, "logo", "The company has no logo yet. Choose one in Settings first.")
            : null;
    }

    /// <summary>The longest reel a platform takes. Facebook's is a setting: its own pages disagree.</summary>
    public static int ReelSeconds(SocialPlatform platform, int facebookReelSeconds)
        => platform == SocialPlatform.Facebook ? facebookReelSeconds : InstagramReelSeconds;

    /// <summary>"0:42", "12:05": a length as people read it.</summary>
    public static string Clock(double seconds)
    {
        var whole = (int)Math.Round(seconds);
        return string.Create(CultureInfo.InvariantCulture, $"{whole / 60}:{whole % 60:00}");
    }

    public static string Write(VideoCut cut) => JsonSerializer.Serialize(cut, Json);

    /// <summary>The cut a ready file was made with; null for one fitted automatically, or when what was kept can't be read.</summary>
    public static VideoCut? Read(string? designState)
    {
        if (string.IsNullOrWhiteSpace(designState))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<VideoCut>(designState, Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static IReadOnlyList<string> ProbeArguments(string input) =>
    [
        "-v", "error", .. Video,
        "-show_entries", "stream=codec_type,width,height,avg_frame_rate:stream_side_data=rotation:stream_tags=rotate:format=duration",
        "-of", "json", input,
    ];

    /// <summary>Reads ffprobe's answer to <see cref="ProbeArguments"/>; null when it names no video or no length.</summary>
    public static VideoFacts? ReadProbe(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            if (!root.TryGetProperty("streams", out var streams) || streams.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            JsonElement? video = null;
            var sound = false;
            foreach (var stream in streams.EnumerateArray())
            {
                var type = stream.TryGetProperty("codec_type", out var kind) ? kind.GetString() : null;
                sound |= type == "audio";
                if (type == "video" && video is null)
                {
                    video = stream;
                }
            }

            if (video is not { } found
                || !found.TryGetProperty("width", out var w) || !w.TryGetInt32(out var width) || width <= 0
                || !found.TryGetProperty("height", out var h) || !h.TryGetInt32(out var height) || height <= 0
                || !root.TryGetProperty("format", out var format) || !format.TryGetProperty("duration", out var d)
                || !double.TryParse(d.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) || seconds <= 0)
            {
                return null;
            }

            var sideways = Math.Abs(Rotation(found)) % 180 == 90;
            return new VideoFacts(sideways ? height : width, sideways ? width : height, seconds, Rate(found), sound);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The instructions that make a video's working copy: upright, no larger than full HD, with nothing of the camera's data.</summary>
    public static IReadOnlyList<string> WorkingArguments(string input, string output, VideoFacts video)
    {
        var (width, height) = WorkingSize(video.Width, video.Height);
        var filters = $"scale={width}:{height},setsar=1{(KeepsRate(video.FrameRate) ? "" : ",fps=30")}";
        return
        [
            .. Quiet, .. Video, "-i", input, "-map", "0:v:0", "-map", "0:a:0?", "-sn", "-dn", "-map_metadata", "-1", "-map_chapters", "-1",
            "-vf", filters, .. Encoding, output,
        ];
    }

    /// <summary>The instructions that take one picture of a video, <paramref name="at"/> seconds in.</summary>
    public static IReadOnlyList<string> PosterArguments(string input, string output, double at) =>
        [.. Quiet, "-ss", Number(at), .. Video, "-i", input, "-frames:v", "1", "-q:v", "3", "-f", "image2", output];

    /// <summary>
    /// The instructions that make a cut ready for a reel or a story: the kept part, fitted to 9:16, with the title's and
    /// the logo's pictures laid over it. Both are pictures made beforehand, so no text of a person's ever reaches ffmpeg.
    /// </summary>
    public static IReadOnlyList<string> RenderArguments(string input, string output, VideoCut cut, double seconds, string? titlePicture, string? logoPicture)
    {
        var arguments = new List<string>([.. Quiet, "-ss", Number(cut.Start), "-t", Number(LengthOf(cut, seconds)), .. Video, "-i", input]);
        var graph = new StringBuilder(cut.Fill
            ? $"[0:v]scale={Width}:{Height}:force_original_aspect_ratio=increase,crop={Width}:{Height},setsar=1[v0]"
            : $"[0:v]scale={Width}:{Height}:force_original_aspect_ratio=decrease,pad={Width}:{Height}:(ow-iw)/2:(oh-ih)/2:color=black,setsar=1[v0]");
        var layers = 0;
        void Lay(string picture, string when)
        {
            arguments.AddRange([.. Picture, "-i", picture]);
            graph.Append(CultureInfo.InvariantCulture, $";[v{layers}][{layers + 1}:v]overlay=0:0{when}[v{layers + 1}]");
            layers++;
        }

        if (titlePicture is not null)
        {
            Lay(titlePicture, $":enable='between(t,0,{Number(TitleSeconds)})'");
        }

        if (logoPicture is not null)
        {
            Lay(logoPicture, "");
        }

        arguments.AddRange(["-filter_complex", graph.ToString(), "-map", $"[v{layers}]", "-map", "0:a:0?", "-map_metadata", "-1", .. Encoding, output]);
        return arguments;
    }

    private static int Even(double side)
    {
        var whole = (int)Math.Round(side);
        return Math.Max(2, whole - (whole % 2));
    }

    private static string Number(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>How far the video is turned, from the phone's note on it: newer files say it beside the pictures, older ones in a tag.</summary>
    private static int Rotation(JsonElement stream)
    {
        if (stream.TryGetProperty("side_data_list", out var side) && side.ValueKind == JsonValueKind.Array)
        {
            foreach (var entry in side.EnumerateArray())
            {
                if (entry.TryGetProperty("rotation", out var turned) && turned.TryGetDouble(out var degrees))
                {
                    return (int)Math.Round(degrees);
                }
            }
        }

        return stream.TryGetProperty("tags", out var tags) && tags.TryGetProperty("rotate", out var rotate)
            && int.TryParse(rotate.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var tagged)
            ? tagged
            : 0;
    }

    /// <summary>"30000/1001" as 29.97; null when it isn't a rate.</summary>
    private static double? Rate(JsonElement stream)
    {
        if (!stream.TryGetProperty("avg_frame_rate", out var rate) || rate.GetString() is not { } text)
        {
            return null;
        }

        var parts = text.Split('/');
        return parts.Length == 2
            && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var over)
            && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var under) && under > 0 && over > 0
            ? over / under
            : null;
    }
}
