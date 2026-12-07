using System.ComponentModel;
using ID_Indetails.api.Business.Social;
using ID_Indetails.api.Configuration.Options;
using ID_Indetails.api.Services.Files.Implementation;
using Microsoft.Extensions.Options;
using PdfSharp.WPFonts;
using SkiaSharp;

namespace ID_Indetails.api.Services.Social.Implementation;

/// <summary>
/// Reads and makes videos with ffmpeg (docs/social-media.md, "Video"). A video is someone's upload, so ffmpeg is held
/// in as it is for Proton (<c>ProtonVideoFrames</c>): local files only, read as MP4/MOV whatever they claim, a time
/// limit, and the instructions of <see cref="SocialVideoRules"/>, which carry no text of a person's. Every method
/// answers "it couldn't be done" rather than throwing: what to tell people is the caller's to decide.
/// </summary>
public sealed class SocialVideos(IOptions<SocialMediaOptions> options, ILogger<SocialVideos> logger)
{
    private const int TitleSize = 64;
    private const int TitleWidth = 900;
    private const int TitleBottom = 1500;
    private const int LogoBox = 200;
    private const int LogoTop = 260;
    private const int LogoRight = 60;

    private static readonly Lazy<SKTypeface> Bold = new(() => SKTypeface.FromStream(new MemoryStream(FontDataHelper.SegoeWPBold)));

    private SocialMediaOptions Settings => options.Value;

    /// <summary>False when the server isn't told where ffmpeg and ffprobe are: the library then takes no videos.</summary>
    public bool IsAvailable => !string.IsNullOrWhiteSpace(Settings.FfmpegPath) && !string.IsNullOrWhiteSpace(Settings.FfprobePath);

    /// <summary>Whether one of the two programs couldn't be started: it is named but isn't installed, so a video that fails isn't at fault.</summary>
    public bool NotInstalled { get; private set; }

    /// <summary>
    /// Whether a title can be drawn: in letters the server's own typeface has, set left to right. Arabic and Hebrew
    /// would come out backwards and unjoined, so they are refused rather than drawn wrong.
    /// </summary>
    public static bool CanWrite(string title)
    {
        using var font = new SKFont(Bold.Value, TitleSize);
        return !title.Any(IsRightToLeft) && font.ContainsGlyphs(title);
    }

    private static bool IsRightToLeft(char letter) => letter is (>= '\u0590' and <= '\u08FF') or (>= '\uFB1D' and <= '\uFDFF') or (>= '\uFE70' and <= '\uFEFF');

    /// <summary>What the video is; null when it can't be read as one.</summary>
    public async Task<VideoFacts?> ProbeAsync(string input, CancellationToken cancellationToken)
    {
        var (exit, output) = await RunAsync(Settings.FfprobePath, SocialVideoRules.ProbeArguments(input), stdout: true, cancellationToken);
        return exit == 0 ? SocialVideoRules.ReadProbe(output) : null;
    }

    public async Task<bool> WorkingCopyAsync(string input, string output, VideoFacts video, CancellationToken cancellationToken)
        => await MadeAsync(SocialVideoRules.WorkingArguments(input, output, video), output, cancellationToken);

    /// <summary>One picture of the video as a JPEG; null when none could be taken.</summary>
    public async Task<byte[]?> PosterAsync(string input, string folder, double at, CancellationToken cancellationToken)
    {
        var output = Path.Combine(folder, "poster.jpg");
        return await MadeAsync(SocialVideoRules.PosterArguments(input, output, at), output, cancellationToken)
            ? await File.ReadAllBytesAsync(output, cancellationToken)
            : null;
    }

    /// <summary>Makes a cut ready for a reel or a story. The title and the logo are drawn here as pictures and laid over the video.</summary>
    public async Task<bool> RenderAsync(
        string input, string output, string folder, VideoCut cut, double seconds, byte[]? logo, CancellationToken cancellationToken)
    {
        string? titlePicture = null;
        if (cut.Title is { Length: > 0 } title)
        {
            titlePicture = Path.Combine(folder, "title.png");
            await File.WriteAllBytesAsync(titlePicture, TitlePicture(title), cancellationToken);
        }

        string? logoPicture = null;
        if (cut.Logo && logo is not null && LogoPicture(logo) is { } drawn)
        {
            logoPicture = Path.Combine(folder, "logo.png");
            await File.WriteAllBytesAsync(logoPicture, drawn, cancellationToken);
        }

        return await MadeAsync(SocialVideoRules.RenderArguments(input, output, cut, seconds, titlePicture, logoPicture), output, cancellationToken);
    }

    /// <summary>The title in white on a soft dark band, in the lower part of an otherwise see-through 9:16 frame.</summary>
    public static byte[] TitlePicture(string title)
    {
        using var surface = SKSurface.Create(new SKImageInfo(SocialVideoRules.Width, SocialVideoRules.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        using var font = new SKFont(Bold.Value, TitleSize);
        var lines = Wrap(title, font);
        var lineHeight = TitleSize * 1.25f;
        var height = (lines.Count * lineHeight) + 48;
        var width = lines.Max(line => font.MeasureText(line)) + 96;
        var left = (SocialVideoRules.Width - width) / 2;
        var top = TitleBottom - height;
        using var band = new SKPaint { Color = new SKColor(0, 0, 0, 150), IsAntialias = true };
        canvas.DrawRoundRect(new SKRect(left, top, left + width, top + height), 24, 24, band);
        using var ink = new SKPaint { Color = SKColors.White, IsAntialias = true };
        for (var i = 0; i < lines.Count; i++)
        {
            canvas.DrawText(lines[i], SocialVideoRules.Width / 2f, top + 24 + (lineHeight * i) + TitleSize, SKTextAlign.Center, font, ink);
        }

        using var image = surface.Snapshot();
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    /// <summary>The logo in the upper right corner of an otherwise see-through 9:16 frame; null when it can't be read.</summary>
    public static byte[]? LogoPicture(byte[] logo)
    {
        using var codec = SKCodec.Create(new MemoryStream(logo));
        using var picture = codec is null ? null : SKBitmap.Decode(codec);
        if (picture is null)
        {
            return null;
        }

        var scale = Math.Min((float)LogoBox / picture.Width, (float)LogoBox / picture.Height);
        var (width, height) = (picture.Width * scale, picture.Height * scale);
        using var surface = SKSurface.Create(new SKImageInfo(SocialVideoRules.Width, SocialVideoRules.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
        surface.Canvas.Clear(SKColors.Transparent);
        using var image = SKImage.FromBitmap(picture);
        var left = SocialVideoRules.Width - LogoRight - width;
        surface.Canvas.DrawImage(image, new SKRect(left, LogoTop, left + width, LogoTop + height), new SKSamplingOptions(SKCubicResampler.Mitchell));
        using var snapshot = surface.Snapshot();
        using var png = snapshot.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }

    /// <summary>The title on as many lines as it needs to fit the frame, broken between words.</summary>
    private static List<string> Wrap(string title, SKFont font)
    {
        var lines = new List<string>();
        var line = "";
        foreach (var word in title.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var longer = line.Length == 0 ? word : $"{line} {word}";
            if (line.Length > 0 && font.MeasureText(longer) > TitleWidth)
            {
                lines.Add(line);
                line = word;
            }
            else
            {
                line = longer;
            }
        }

        lines.Add(line);
        return lines;
    }

    /// <summary>Runs ffmpeg and says whether it left a file with something in it.</summary>
    private async Task<bool> MadeAsync(IReadOnlyList<string> arguments, string output, CancellationToken cancellationToken)
    {
        var (exit, error) = await RunAsync(Settings.FfmpegPath, arguments, stdout: false, cancellationToken);
        if (exit == 0 && File.Exists(output) && new FileInfo(output).Length > 0)
        {
            return true;
        }

        logger.LogWarning("ffmpeg couldn't make a video file (exit {Exit}): {Error}", exit, error);
        return false;
    }

    /// <summary>Runs one of the two programs inside the time limit. A program that isn't installed, or runs out of time, is a failure like any other.</summary>
    private async Task<(int Exit, string Output)> RunAsync(string program, IReadOnlyList<string> arguments, bool stdout, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(Settings.VideoTimeoutMinutes));
        try
        {
            return await ToolRunner.RunAsync(program, arguments, timeout.Token, stdout);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("{Program} took longer than {Minutes} minutes and was stopped.", program, Settings.VideoTimeoutMinutes);
            return (-1, "Timed out.");
        }
        catch (Win32Exception exception)
        {
            logger.LogWarning(exception, "{Program} couldn't be started.", program);
            NotInstalled = true;
            return (-1, "Not installed.");
        }
    }
}
