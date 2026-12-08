using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Anthropic.Models.Messages;

namespace LeadSearchPilot;

/// <summary>One page found by one or more approaches, after merging duplicates. Kept under runs/.</summary>
public sealed class Lead
{
    public string Key { get; set; } = "";
    public string Url { get; set; } = "";
    public string Title { get; set; } = "";
    public string Snippet { get; set; } = "";
    public string Claim { get; set; } = "";
    public string? ProviderDate { get; set; }
    public List<string> Approaches { get; set; } = [];
    public List<string> ObjectiveIds { get; set; } = [];
    public int Hits { get; set; }
    public bool? Keep { get; set; }
    public string? TriageReason { get; set; }
}

public sealed class Evidence
{
    public string Field { get; set; } = "";
    public string Quote { get; set; } = "";
    public bool Confirmed { get; set; }
    public string Note { get; set; } = "";
}

/// <summary>A lead checked on its own page. Only what we read on that page is kept.</summary>
public sealed class VerifiedLead
{
    public string Key { get; set; } = "";
    public string Url { get; set; } = "";
    public List<string> Approaches { get; set; } = [];
    public List<string> ObjectiveIds { get; set; } = [];
    public bool Fetched { get; set; }
    public bool PageMatchesClaim { get; set; }
    public bool PrivatePerson { get; set; }
    public string Organisation { get; set; } = "";
    public string Description { get; set; } = "";
    public string Country { get; set; } = "";
    public string City { get; set; } = "";
    public string Service { get; set; } = "";
    public string PublishedDate { get; set; } = "";

    /// <summary><c>page</c> when the date is on the page, <c>estimated</c> when it is the provider's estimate, else empty.</summary>
    public string DateSource { get; set; } = "";

    public string Deadline { get; set; } = "";
    public string Stage { get; set; } = "";
    public string Intent { get; set; } = "";
    public string BusinessContact { get; set; } = "";
    public List<Evidence> Evidence { get; set; } = [];
    public string SuggestedLabel { get; set; } = "";
    public string LabelReason { get; set; } = "";
    public string ClientMatch { get; set; } = "not checked";
    public double Score { get; set; }
    public decimal Usd { get; set; }
    public long Ms { get; set; }
}

public static class Checks
{
    // ---------- prepare: approach B's rewrites ----------

    public static async Task Prepare(RunContext ctx, CancellationToken ct)
    {
        var todo = ctx.Queries.Objectives.Where(o => string.IsNullOrWhiteSpace(o.Rewrite)).ToList();
        Console.WriteLine($"{todo.Count} objectives need a rewrite (about ${todo.Count * Estimates.Rewrite:0.00}).");
        if (ctx.DryRun || todo.Count == 0) return;

        var claude = new Claude(ctx.Settings, ctx.Ledger);
        foreach (var o in todo)
        {
            var user = $"Market: {ctx.Profile.MarketName(o.Market)}. Language: {Prompts.LanguageName(o)}.\nQuery: {o.Text}";
            JsonElement reply;
            try
            {
                (reply, _) = await claude.Structured(ctx.Settings.Models.Light, Prompts.RewriteSystem, user, Prompts.RewriteSchema(),
                    400, 0.01m, "B", "rewrite", o.Id, ct);
            }
            catch (EmptyReplyException e)
            {
                Console.WriteLine($"{o.Id}: skipped, {e.Message}. Run `prepare` again to retry it.");
                continue;
            }

            o.Rewrite = reply.GetProperty("query").GetString();
            Console.WriteLine($"{o.Id}: {o.Rewrite}");
            ctx.Queries.Save(ctx.Paths.Queries);
        }
    }

    // ---------- triage: merge duplicates, then a cheap first read ----------

    public static List<Lead> Merge(IEnumerable<Candidate> candidates) =>
        candidates
            .Where(c => Uri.TryCreate(c.Url, UriKind.Absolute, out _))
            .GroupBy(c => Urls.Canonical(c.Url))
            .Select(g => new Lead
            {
                Key = g.Key,
                Url = g.First().Url,
                Title = g.Select(c => c.Title).FirstOrDefault(t => t.Length > 0) ?? "",
                Snippet = g.Select(c => c.Snippet).OrderByDescending(s => s.Length).First(),
                Claim = g.Select(c => c.Claim).FirstOrDefault(s => s.Length > 0) ?? "",
                ProviderDate = g.Select(c => c.ProviderDate).FirstOrDefault(d => !string.IsNullOrEmpty(d)),
                Approaches = g.Select(c => c.Approach).Distinct().Order().ToList(),
                ObjectiveIds = g.Select(c => c.ObjectiveId).Distinct().Order().ToList(),
                Hits = g.Count(),
            })
            .OrderBy(l => l.Key, StringComparer.Ordinal)
            .ToList();

    public static async Task Triage(RunContext ctx, CancellationToken ct)
    {
        var candidates = new[] { "A", "B", "C", "C-high", "D" }
            .SelectMany(a => JsonLines.Read<Candidate>(ctx.Paths.Candidates(ctx.RunName, a)))
            .ToList();
        var leads = Merge(candidates);
        var previous = JsonLines.Read<Lead>(ctx.Paths.Leads(ctx.RunName)).ToDictionary(l => l.Key);
        foreach (var lead in leads)
        {
            if (previous.TryGetValue(lead.Key, out var old) && old.Keep is not null)
            {
                lead.Keep = old.Keep;
                lead.TriageReason = old.TriageReason;
            }
        }

        var todo = leads.Where(l => l.Keep is null).ToList();
        var batch = ctx.Settings.Triage.BatchSize;
        Console.WriteLine($"{candidates.Count} candidates merge into {leads.Count} leads; {todo.Count} to triage in {(todo.Count + batch - 1) / batch} batches (about ${(todo.Count + batch - 1) / batch * Estimates.TriageBatch:0.00}).");
        if (ctx.DryRun) return;

        var claude = new Claude(ctx.Settings, ctx.Ledger);
        var system = Prompts.TriageSystem(ctx.Profile, ctx.Queries);
        for (var i = 0; i < todo.Count; i += batch)
        {
            var group = todo.Skip(i).Take(batch).ToList();
            var user = new StringBuilder();
            for (var n = 0; n < group.Count; n++)
            {
                var lead = group[n];
                user.AppendLine($"<result index=\"{n}\">");
                user.AppendLine($"Found for: {Context(ctx, lead)}");
                user.AppendLine($"URL: {lead.Url}");
                user.AppendLine($"Title: {lead.Title}");
                if (lead.ProviderDate is not null) user.AppendLine($"Date: {lead.ProviderDate}");
                if (lead.Claim.Length > 0) user.AppendLine($"Provider's description: {Approaches.Cut(lead.Claim, 300)}");
                user.AppendLine($"Excerpt: {Approaches.Cut(lead.Snippet, 700)}");
                user.AppendLine("</result>");
            }

            JsonElement reply;
            try
            {
                (reply, _) = await claude.Structured(ctx.Settings.Models.Light, system, user.ToString(), Prompts.TriageSchema(),
                    2000, 0.01m, "triage", "triage", $"batch {i / batch + 1}", ct);
            }
            catch (EmptyReplyException e)
            {
                // Left undecided, so the next `triage` takes the batch again.
                Console.WriteLine($"Batch {i / batch + 1}: skipped, {e.Message}. Run `triage` again to retry it.");
                continue;
            }

            foreach (var decision in reply.GetProperty("decisions").EnumerateArray())
            {
                var index = decision.GetProperty("index").GetInt32();
                if (index < 0 || index >= group.Count) continue;
                group[index].Keep = decision.GetProperty("keep").GetBoolean();
                group[index].TriageReason = decision.GetProperty("reason").GetString();
            }

            // A result the model skipped is kept: triage only drops what it has looked at.
            foreach (var lead in group.Where(l => l.Keep is null))
            {
                lead.Keep = true;
                lead.TriageReason = "no decision returned";
            }

            JsonLines.Write(ctx.Paths.Leads(ctx.RunName), leads);
            Console.WriteLine($"Batch {i / batch + 1}: kept {group.Count(l => l.Keep == true)} of {group.Count}.");
        }

        JsonLines.Write(ctx.Paths.Leads(ctx.RunName), leads);
        Console.WriteLine($"Triage done: {leads.Count(l => l.Keep == true)} of {leads.Count} leads kept.");
    }

    /// <summary>What the lead was found for: the market, kind of opportunity and window of its first objective.</summary>
    public static string Context(RunContext ctx, Lead lead)
    {
        var id = lead.ObjectiveIds.First();
        if (ctx.Queries.Objectives.FirstOrDefault(o => o.Id == id) is { } o)
        {
            var window = o.Window == "tender" ? $"open, or published since {ctx.Queries.TendersSince}" : $"published since {ctx.Queries.SignalsSince}";
            return $"{ctx.Profile.MarketName(o.Market)}, {o.Category}, {window}";
        }

        if (ctx.Queries.Websets.FirstOrDefault(w => w.Id == id) is { } w)
        {
            return $"{string.Join(", ", w.Markets.Select(ctx.Profile.MarketName))}, {w.Category} (company search)";
        }

        return id;
    }

    // ---------- verify: each sampled lead on its own page ----------

    /// <summary>
    /// Up to <paramref name="perApproach"/> kept leads for each approach, in a random order fixed by the seed. Each lead's
    /// place comes from a hash of the seed and its key, so it doesn't move when more leads arrive.
    /// </summary>
    public static List<Lead> Sample(IReadOnlyList<Lead> leads, int perApproach, int seed)
    {
        var chosen = new Dictionary<string, Lead>();
        foreach (var approach in leads.SelectMany(l => l.Approaches).Distinct().Order())
        {
            var pool = leads.Where(l => l.Keep == true && l.Approaches.Contains(approach)).OrderBy(l => Rank(seed, l.Key), StringComparer.Ordinal);
            foreach (var lead in pool.Take(perApproach)) chosen[lead.Key] = lead;
        }

        return chosen.Values.OrderBy(l => l.Key, StringComparer.Ordinal).ToList();
    }

    private static string Rank(int seed, string key) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes($"{seed}:{key}")));

    /// <summary>
    /// The verified leads in the final sample. Leads verified earlier on a smaller pool (the smoke run) and no longer in
    /// it are left out, so every approach is judged on the same number of leads.
    /// </summary>
    public static List<VerifiedLead> InFinalSample(RunContext ctx)
    {
        var keys = Sample(JsonLines.Read<Lead>(ctx.Paths.Leads(ctx.RunName)), ctx.Settings.Verify.PerApproach, ctx.Settings.Verify.Seed)
            .Select(l => l.Key)
            .ToHashSet();
        var verified = JsonLines.Read<VerifiedLead>(ctx.Paths.Verified(ctx.RunName));
        var kept = verified.Where(v => keys.Contains(v.Key)).ToList();
        if (kept.Count < verified.Count)
        {
            Console.WriteLine($"{verified.Count - kept.Count} verified leads are outside the final sample and left out.");
        }

        return kept;
    }

    public static async Task Verify(RunContext ctx, int? perApproach, CancellationToken ct)
    {
        var v = ctx.Settings.Verify;
        var leads = JsonLines.Read<Lead>(ctx.Paths.Leads(ctx.RunName));
        var sample = Sample(leads, perApproach ?? v.PerApproach, v.Seed);
        var done = JsonLines.Read<VerifiedLead>(ctx.Paths.Verified(ctx.RunName)).Select(x => x.Key).ToHashSet();
        var todo = sample.Where(l => !done.Contains(l.Key)).ToList();
        Console.WriteLine($"{sample.Count} leads sampled for verification; {todo.Count} to check (about ${todo.Count * Estimates.Verification:0.00}).");
        if (ctx.DryRun || todo.Count == 0) return;

        var claude = new Claude(ctx.Settings, ctx.Ledger);
        var guard = new FailureGuard(ctx.Settings.Caps);
        var system = Prompts.VerifySystem(ctx.Profile);
        await Parallel.ForEachAsync(todo, new ParallelOptions { MaxDegreeOfParallelism = ctx.Settings.Parallelism, CancellationToken = ct }, async (lead, token) =>
        {
            if (guard.Tripped) return;
            var clock = Stopwatch.StartNew();
            try
            {
                var request = new MessageCreateParams
                {
                    Model = ctx.Settings.Models.Verify,
                    MaxTokens = v.MaxTokens,
                    System = system,
                    Messages = [new MessageParam { Role = Role.User, Content = Prompts.VerifyUser(new VerifyInput(lead.Url, lead.Title, Approaches.Cut(lead.Claim, 600), Context(ctx, lead))) }],
                    Tools =
                    [
                        new ToolUnion(new WebFetchTool20260318 { MaxUses = 2, MaxContentTokens = v.MaxFetchTokens }),
                        Claude.RecordingTool("record_verification", "Record the verification of this candidate, once, at the end.", Prompts.VerificationSchema()),
                    ],
                    OutputConfig = new OutputConfig { Effort = Enum.Parse<Effort>(ctx.Settings.Models.Effort, ignoreCase: true) },
                };
                var result = await claude.RunUntilRecorded(request, "record_verification", v.MaxRoundTrips, 0.12m, 0.40m, "verify", "verify", lead.Key, token);
                if (result.Recorded is not { } recorded)
                {
                    throw new InvalidOperationException(result.Problem ?? "no verification recorded");
                }

                var verified = Rules.Apply(FromRecord(lead, recorded), lead, DateOnly.FromDateTime(DateTime.UtcNow));
                verified.Usd = result.Usd;
                verified.Ms = clock.ElapsedMilliseconds;
                verified.Score = Scoring.Score(verified, ctx.Settings.Scoring, DateOnly.FromDateTime(DateTime.UtcNow));
                JsonLines.Append(ctx.Paths.Verified(ctx.RunName), verified);
                JsonLines.Append(ctx.Paths.Log(ctx.RunName), new LogEntry { Approach = "verify", Step = "verify", ObjectiveId = lead.Key, Ok = true, Ms = clock.ElapsedMilliseconds, Usd = result.Usd, Results = 1 });
                guard.Record(true);
                Console.WriteLine($"verified {lead.Url}: {verified.SuggestedLabel} (${result.Usd:0.000})");
            }
            catch (CapReachedException e)
            {
                Console.WriteLine($"Verification stopped: {e.Message}");
                throw;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                guard.Record(false);
                JsonLines.Append(ctx.Paths.Log(ctx.RunName), new LogEntry { Approach = "verify", Step = "verify", ObjectiveId = lead.Key, Ok = false, Ms = clock.ElapsedMilliseconds, Error = Approaches.Cut(e.Message, 400) });
                Console.WriteLine($"FAILED {lead.Url}: {Approaches.Cut(e.Message, 200)}");
            }
        });

        if (guard.Tripped) Console.WriteLine($"Verification paused: {guard.Describe()}.");
        Console.WriteLine($"Spent so far: Anthropic ${ctx.Ledger.Spent(Provider.Anthropic):0.00}, Exa ${ctx.Ledger.Spent(Provider.Exa):0.00}, total ${ctx.Ledger.TotalSpent:0.00}.");
    }

    private static VerifiedLead FromRecord(Lead lead, JsonElement r) => new()
    {
        Key = lead.Key,
        Url = lead.Url,
        Approaches = lead.Approaches,
        ObjectiveIds = lead.ObjectiveIds,
        Fetched = r.GetProperty("fetched").GetBoolean(),
        PageMatchesClaim = r.GetProperty("page_matches_claim").GetBoolean(),
        PrivatePerson = r.GetProperty("private_person").GetBoolean(),
        Organisation = Approaches.Str(r, "organisation"),
        Description = Approaches.Str(r, "description"),
        Country = Approaches.Str(r, "country"),
        City = Approaches.Str(r, "city"),
        Service = Approaches.Str(r, "service"),
        PublishedDate = Approaches.Str(r, "published_date"),
        Deadline = Approaches.Str(r, "deadline"),
        Stage = Approaches.Str(r, "stage"),
        Intent = Approaches.Str(r, "intent"),
        BusinessContact = Approaches.Str(r, "business_contact"),
        Evidence = r.GetProperty("evidence").EnumerateArray().Select(e => new Evidence
        {
            Field = Approaches.Str(e, "field"),
            Quote = Approaches.Str(e, "quote"),
            Confirmed = e.GetProperty("confirmed").GetBoolean(),
            Note = Approaches.Str(e, "note"),
        }).ToList(),
        SuggestedLabel = Approaches.Str(r, "suggested_label"),
        LabelReason = Approaches.Str(r, "label_reason"),
    };
}

/// <summary>The rules code applies after the verifier, whatever the verifier said.</summary>
public static class Rules
{
    public const int MaxQuoteWords = 25;

    public static VerifiedLead Apply(VerifiedLead v, Lead lead, DateOnly today)
    {
        if (!v.Fetched)
        {
            v.SuggestedLabel = Labels.Unverifiable;
            v.LabelReason = "The page could not be fetched. " + v.LabelReason;
        }

        if (Labels.IsQualified(v.SuggestedLabel) && DateOnly.TryParse(v.Deadline, System.Globalization.CultureInfo.InvariantCulture, out var deadline) && deadline < today)
        {
            v.SuggestedLabel = Labels.Expired;
            v.LabelReason = $"The deadline ({v.Deadline}) has passed. " + v.LabelReason;
        }

        if (Labels.IsQualified(v.SuggestedLabel) && v.Evidence.All(e => e.Quote.Trim().Length == 0))
        {
            v.SuggestedLabel = Labels.ProspectOnly;
            v.LabelReason = "No quote backs the intent. " + v.LabelReason;
        }

        if (v.PrivatePerson)
        {
            v.Organisation = "private person";
            v.BusinessContact = "";
        }

        if (v.PublishedDate.Length > 0) v.DateSource = "page";
        else if (!string.IsNullOrEmpty(lead.ProviderDate))
        {
            v.PublishedDate = lead.ProviderDate.Length >= 10 ? lead.ProviderDate[..10] : lead.ProviderDate;
            v.DateSource = "estimated";
        }

        foreach (var e in v.Evidence) e.Quote = ShortQuote(e.Quote);
        return v;
    }

    public static string ShortQuote(string quote)
    {
        var words = quote.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return words.Length <= MaxQuoteWords ? string.Join(" ", words) : string.Join(" ", words.Take(MaxQuoteWords)) + " …";
    }
}

/// <summary>A lead's score: intent weight × stage strength × freshness, from 0 to 100. Code, never a model.</summary>
public static class Scoring
{
    public static double Score(VerifiedLead v, ScoringSettings s, DateOnly today)
    {
        var weight = s.IntentWeights.GetValueOrDefault(v.Intent, 0);
        var strength = s.StageStrengths.GetValueOrDefault(v.Stage, s.StageStrengths.GetValueOrDefault("unknown", 0.5));
        var freshness = DateOnly.TryParse(v.PublishedDate, System.Globalization.CultureInfo.InvariantCulture, out var date)
            ? Math.Pow(0.5, Math.Max(0, today.DayNumber - date.DayNumber) / s.FreshnessHalfLifeDays)
            : s.UnknownDateFreshness;
        return Math.Round(100 * weight * strength * freshness, 1);
    }
}
