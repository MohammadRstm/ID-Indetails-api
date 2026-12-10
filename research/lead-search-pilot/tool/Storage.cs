using System.Text;
using System.Text.Json;

namespace LeadSearchPilot;

/// <summary>
/// Where things live. <c>data/</c> and <c>results/</c> are committed; <c>runs/</c> (raw responses, candidates, the
/// ledger) is git-ignored and deleted after the report.
/// </summary>
public sealed class PilotPaths(string root)
{
    public string Root { get; } = root;
    public string Queries => Path.Combine(Root, "data", "queries.json");
    public string ProfileAssumptions => Path.Combine(Root, "data", "profile-assumptions.json");
    public string Profile => Path.Combine(Root, "data", "profile.json");
    public string Clients => Path.Combine(Root, "data", "clients.local.csv");
    public string Ledger => Path.Combine(Root, "runs", "ledger.csv");
    public string Results => Path.Combine(Root, "results");

    public string Run(string run) => Path.Combine(Root, "runs", run);
    public string Candidates(string run, string approach) => Path.Combine(Run(run), $"candidates-{approach}.jsonl");
    public string Log(string run) => Path.Combine(Run(run), "log.jsonl");
    public string Leads(string run) => Path.Combine(Run(run), "leads.jsonl");
    public string Verified(string run) => Path.Combine(Run(run), "verified.jsonl");
    public string BlindMap(string run) => Path.Combine(Run(run), "blind-map.csv");

    public string Raw(string run, string approach, string name)
    {
        var dir = Path.Combine(Run(run), "raw", approach);
        Directory.CreateDirectory(dir);
        return Path.Combine(dir, name);
    }

    /// <summary>The pilot's root is the folder holding <c>data/queries.json</c>, found upwards from here or from the build output.</summary>
    public static PilotPaths Find()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "data", "queries.json"))) return new PilotPaths(dir.FullName);
                var nested = Path.Combine(dir.FullName, "research", "lead-search-pilot");
                if (File.Exists(Path.Combine(nested, "data", "queries.json"))) return new PilotPaths(nested);
            }
        }

        throw new InvalidOperationException("Can't find the pilot folder (research/lead-search-pilot with data/queries.json).");
    }
}

public static class JsonLines
{
    private static readonly object Gate = new();

    public static void Append<T>(string path, T item)
    {
        var line = JsonSerializer.Serialize(item, Json.Options) + "\n";
        lock (Gate)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.AppendAllText(path, line, Encoding.UTF8);
        }
    }

    public static void Write<T>(string path, IEnumerable<T> items)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllLines(path, items.Select(i => JsonSerializer.Serialize(i, Json.Options)), Encoding.UTF8);
    }

    public static List<T> Read<T>(string path) =>
        !File.Exists(path)
            ? []
            : File.ReadLines(path).Where(l => l.Length > 0).Select(l => JsonSerializer.Deserialize<T>(l, Json.Options)!).ToList();
}

public static class Csv
{
    public static string Line(params string?[] cells) => string.Join(",", cells.Select(Quote));

    private static string Quote(string? cell)
    {
        var value = (cell ?? "").Replace("\r", " ").Replace("\n", " ");
        return value.IndexOfAny([',', '"']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }

    /// <summary>Splits one CSV line, with quoted cells and doubled quotes.</summary>
    public static List<string> Split(string line)
    {
        var cells = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { cell.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else cell.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { cells.Add(cell.ToString()); cell.Clear(); }
            else cell.Append(c);
        }

        cells.Add(cell.ToString());
        return cells;
    }

    /// <summary>Reads a CSV file with a header row into dictionaries keyed by the header (case-insensitive).</summary>
    public static List<Dictionary<string, string>> Read(string path)
    {
        var lines = File.ReadAllLines(path, Encoding.UTF8).Where(l => l.Trim().Length > 0).ToList();
        if (lines.Count == 0) return [];
        var header = Split(lines[0].TrimStart('﻿')).Select(h => h.Trim()).ToList();
        return lines.Skip(1).Select(line =>
        {
            var cells = Split(line);
            var row = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < header.Count; i++) row[header[i]] = i < cells.Count ? cells[i].Trim() : "";
            return row;
        }).ToList();
    }
}

public static class Urls
{
    private static readonly string[] TrackingPrefixes = ["utm_", "mc_"];
    private static readonly HashSet<string> TrackingNames = new(StringComparer.OrdinalIgnoreCase) { "fbclid", "gclid", "igshid", "mibextid", "ref", "si", "spm" };

    /// <summary>
    /// The key two results share when they are the same page: scheme dropped, host in lower case without <c>www.</c>,
    /// no fragment, no tracking parameters, no trailing slash.
    /// </summary>
    public static string Canonical(string url)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return url.Trim().ToLowerInvariant();
        var host = uri.Host.ToLowerInvariant();
        if (host.StartsWith("www.", StringComparison.Ordinal)) host = host[4..];
        if (host.StartsWith("m.", StringComparison.Ordinal)) host = host[2..];
        var query = string.Join("&", uri.Query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => !IsTracking(p.Split('=')[0]))
            .Order(StringComparer.Ordinal));
        var path = Uri.UnescapeDataString(uri.AbsolutePath).TrimEnd('/');
        return host + path + (query.Length > 0 ? "?" + query : "");
    }

    private static bool IsTracking(string name) =>
        TrackingNames.Contains(name) || TrackingPrefixes.Any(t => name.StartsWith(t, StringComparison.OrdinalIgnoreCase));

    public static string Host(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return "";
        var host = uri.Host.ToLowerInvariant();
        return host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
    }
}
