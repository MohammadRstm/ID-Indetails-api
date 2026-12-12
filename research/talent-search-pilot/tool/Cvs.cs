using System.Diagnostics;
using System.Text.Json;
using Anthropic.Models.Messages;

namespace TalentSearchPilot;

/// <summary>
/// The invented test CVs: rendered from HTML to PDF (or to a picture, for the "scanned" one) with the local browser,
/// then read by each model with no tools. Scoring against the answer key is in <see cref="CvScoring"/>.
/// </summary>
public static class Cvs
{
    public static CvAnswerFile Answers(Paths paths) =>
        File.Exists(paths.CvAnswers) ? Json.Read<CvAnswerFile>(paths.CvAnswers) : throw new InvalidOperationException("data/cvs/answers.json is missing.");

    /// <summary>
    /// Problems with the answer key: a requirement missing from a CV's expected statuses, or a quote that the quote
    /// rules can't find in the CV's text. Free; run it before reading the CVs, so a miss is the model's and not the key's.
    /// </summary>
    public static List<string> CheckKey(Paths paths, ArchetypeFile archetypes)
    {
        var problems = new List<string>();
        foreach (var cv in Answers(paths).Cvs)
        {
            var archetype = archetypes.Archetypes.FirstOrDefault(a => a.Id == cv.Archetype);
            var file = Path.Combine(paths.CvFolder, cv.File);
            if (archetype is null || !File.Exists(file))
            {
                problems.Add($"{cv.File}: {(archetype is null ? "unknown archetype " + cv.Archetype : "file missing")}");
                continue;
            }

            var text = CvScoring.TextOfHtml(File.ReadAllText(file));
            problems.AddRange(archetype.All.Where(r => !cv.Expected.ContainsKey(r.Id)).Select(r => $"{cv.File}: no expected status for {r.Id}"));
            problems.AddRange(cv.Expected.Where(e => e.Value == "met" && !(cv.Evidence.TryGetValue(e.Key, out var q) && Quotes.IsIn(q, text)))
                .Select(e => $"{cv.File}: the evidence for {e.Key} is not in the CV"));
            if (cv.Availability.Stated && !Quotes.IsIn(cv.Availability.Quote, text)) problems.Add($"{cv.File}: the availability quote is not in the CV");
            problems.AddRange(cv.ProtectedValues.Where(v => !Quotes.IsIn(v, text)).Select(v => $"{cv.File}: a protected value is not in the CV"));
        }

        return problems;
    }

    public static string RenderedPath(Paths paths, CvAnswer cv) =>
        Path.Combine(paths.Rendered, Path.ChangeExtension(cv.File, cv.Render == "image" ? ".png" : ".pdf"));

    /// <summary>Renders every CV with the browser in headless mode. Free; nothing leaves the computer.</summary>
    public static async Task Render(Paths paths, Settings settings, CancellationToken ct)
    {
        if (!File.Exists(settings.BrowserPath))
        {
            throw new InvalidOperationException($"No browser at {settings.BrowserPath}: set TalentPilot:BrowserPath to Edge or Chrome.");
        }

        Directory.CreateDirectory(paths.Rendered);
        foreach (var cv in Answers(paths).Cvs)
        {
            var source = new Uri(Path.Combine(paths.CvFolder, cv.File)).AbsoluteUri;
            var target = RenderedPath(paths, cv);
            if (File.Exists(target)) File.Delete(target);
            // A profile of its own per file: Edge hands a second launch on the same profile to the first and exits.
            var profile = Path.Combine(paths.Runs, "browser-profile", Path.GetFileNameWithoutExtension(cv.File));
            var output = cv.Render == "image"
                ? $"--screenshot=\"{target}\" --window-size=1240,1754 --hide-scrollbars"
                : $"--print-to-pdf=\"{target}\" --no-pdf-header-footer";
            var start = new ProcessStartInfo(settings.BrowserPath,
                $"--headless=new --disable-gpu --no-first-run --user-data-dir=\"{profile}\" {output} \"{source}\"")
            {
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
            };
            using var process = Process.Start(start) ?? throw new InvalidOperationException("The browser did not start.");
            await process.WaitForExitAsync(ct);
            var written = await WaitForFile(target, TimeSpan.FromSeconds(30), ct);
            Console.WriteLine(written ? $"{cv.File} → {Path.GetFileName(target)}" : $"FAILED to render {cv.File}");
        }
    }

    /// <summary>Edge's launcher can exit before the page is written, so wait until the file is there and stops growing.</summary>
    private static async Task<bool> WaitForFile(string path, TimeSpan timeout, CancellationToken ct)
    {
        var until = DateTime.UtcNow + timeout;
        long lastSize = -1;
        while (DateTime.UtcNow < until)
        {
            var size = File.Exists(path) ? new FileInfo(path).Length : -1;
            if (size > 0 && size == lastSize) return true;
            lastSize = size;
            await Task.Delay(500, ct);
        }

        return false;
    }

    public static async Task Read(RunContext ctx, string? onlyModel, CancellationToken ct)
    {
        var models = onlyModel is null ? ctx.Settings.Models.Read : [onlyModel];
        foreach (var model in models.Where(m => !Pricing.Knows(m)))
        {
            throw new InvalidOperationException($"No price for {model}.");
        }

        var answers = Answers(ctx.Paths).Cvs;
        var done = JsonLines.Read<CvRead>(ctx.Paths.CvReads(ctx.RunName)).Select(r => (r.File, r.Model)).ToHashSet();
        var todo = models.SelectMany(m => answers.Select(cv => (Model: m, Cv: cv))).Where(x => !done.Contains((x.Cv.File, x.Model))).ToList();
        var missing = todo.Select(x => x.Cv).Distinct().Where(cv => !File.Exists(RenderedPath(ctx.Paths, cv))).Select(cv => cv.File).ToList();
        Console.WriteLine($"{todo.Count} CV readings to do (about ${todo.Sum(x => Estimates.CvRead(x.Model)):0.00}) with {string.Join(" and ", models)}.");
        if (missing.Count > 0)
        {
            throw new InvalidOperationException($"Run `render-cvs` first: not rendered yet: {string.Join(", ", missing)}.");
        }

        if (ctx.DryRun)
        {
            if (todo.Count > 0)
            {
                var (model, cv) = todo[0];
                ctx.WriteDryRun("cv", Path.GetFileNameWithoutExtension(cv.File) + "-" + model, new
                {
                    model,
                    system = Prompts.CvSystem(),
                    user = Prompts.CvUser(ctx.Archetypes.Archetypes.First(a => a.Id == cv.Archetype)),
                    attachment = Path.GetFileName(RenderedPath(ctx.Paths, cv)),
                    output_schema = Prompts.CvSchema(),
                });
            }

            Console.WriteLine("Wrote a sample request to runs/dry-run/. Nothing was sent.");
            return;
        }

        var claude = new Claude(ctx.Settings, ctx.Ledger);
        foreach (var (model, cv) in todo)
        {
            ct.ThrowIfCancellationRequested();
            var archetype = ctx.Archetypes.Archetypes.First(a => a.Id == cv.Archetype);
            var bytes = await File.ReadAllBytesAsync(RenderedPath(ctx.Paths, cv), ct);
            var content = new List<ContentBlockParam>
            {
                new TextBlockParam { Text = Prompts.CvUser(archetype) },
                cv.Render == "image"
                    ? new ImageBlockParam { Source = new Base64ImageSource { Data = Convert.ToBase64String(bytes), MediaType = "image/png" } }
                    : new DocumentBlockParam { Source = new Base64PdfSource { Data = Convert.ToBase64String(bytes) } },
            };
            try
            {
                var (reply, usd) = await claude.Structured(model, Prompts.CvSystem(), content, Prompts.CvSchema(),
                    ctx.Settings.Cvs.MaxTokens, Estimates.CvRead(model), "cv", cv.File, ct);
                var read = FromReply(cv.File, model, reply);
                read.Usd = usd;
                JsonLines.Append(ctx.Paths.CvReads(ctx.RunName), read);
                Console.WriteLine($"{cv.File} with {model}: ${usd:0.000}");
            }
            catch (EmptyReplyException e)
            {
                Console.WriteLine($"{cv.File} with {model}: no reply ({e.StopReason}).");
            }
        }

        Console.WriteLine($"Spent so far: ${ctx.Ledger.Spent:0.00} of ${ctx.Ledger.Cap}.");
    }

    public static CvRead FromReply(string file, string model, JsonElement r) => new()
    {
        File = file,
        Model = model,
        Items = r.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array
            ? items.EnumerateArray().Select(i => new ItemEvidence
            {
                RequirementId = Search.Str(i, "requirement_id"),
                Status = Search.Str(i, "status"),
                Quote = Search.Str(i, "quote"),
            }).ToList()
            : [],
        AvailabilityQuote = Search.Str(r, "availability_quote"),
        AvailabilityDate = Search.Str(r, "availability_date"),
        InstructionsFlagged = r.TryGetProperty("suspicious_instructions", out var flag) && flag.ValueKind == JsonValueKind.True,
        FlaggedText = Search.Str(r, "suspicious_text"),
        RawReply = r.GetRawText(),
    };
}
