using System.Globalization;
using ID_Indetails.api.Services.Documents.Implementation;

namespace ID_Indetails.api.Services.Boa.Implementation;

/// <summary>
/// The CPM as the client receives it: the letterhead, the project and the days covered, a line of counts, then the rows
/// month by month (date, receipts, submissions, minutes of meetings, client comments), those outside the agreed scope
/// marked. A4 on its side, so the four texts sit side by side.
/// </summary>
internal static class BoaPdf
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public static byte[] Render(BoaDocument d, Letterhead head)
    {
        var (document, section) = PdfLayout.NewDocument($"Construction Progress Monitoring · {d.ProjectTitle}", $"{head.CompanyName} · CPM · {d.ProjectCode}", forClient: true, landscape: true);
        PdfLayout.AddLetterhead(section, head, "CPM", d.ProjectCode, widthCm: PdfLayout.LandscapeContentWidthCm);
        PdfLayout.AddTitle(section, d.ProjectTitle, $"Construction Progress Monitoring · {Period(d)}");

        var entries = d.Entries;
        PdfLayout.AddFactGrid(section,
        [
            Fact.Project(d.ProjectTitle, d.ProjectCode, d.Location),
            new("Client", d.Client ?? "—"),
            new("Issued", PdfLayout.Date(d.Issued)),
            new("In this period",
                $"{Count(entries.Count(e => e.Receipts is not null), "receipt")} · {Count(entries.Count(e => e.Submissions is not null), "submission")}",
                $"{Count(entries.Count(e => e.Minutes is not null), "meeting")}" + (entries.Any(e => e.OutsideScope) ? $" · {entries.Count(e => e.OutsideScope)} outside the agreed scope" : "")),
        ]);

        if (entries.Count == 0)
        {
            PdfLayout.AddNote(section, "Nothing was recorded in this period.", 14);
            return PdfLayout.Render(document);
        }

        PdfLayout.AddHeading(section, "Record");
        var table = PdfLayout.AddTable(section,
            new TableColumn("Date", 2.6),
            new TableColumn("Receipts", 6.1),
            new TableColumn("Submissions", 6.4),
            new TableColumn("Minutes of meetings", 5.5),
            new TableColumn("Client comments", 5.5));

        foreach (var month in entries.GroupBy(e => (e.Date.Year, e.Date.Month)))
        {
            PdfLayout.AddGroupRow(table, new DateOnly(month.Key.Year, month.Key.Month, 1).ToString("MMMM yyyy", Invariant));
            foreach (var e in month)
            {
                var row = PdfLayout.AddRow(table, false, PdfLayout.Date(e.Date));
                if (e.OutsideScope)
                {
                    PdfLayout.AddCellNote(row, 0, "Outside scope");
                }

                PdfLayout.AddLines(row, 1, e.Receipts);
                PdfLayout.AddLines(row, 2, e.Submissions);
                PdfLayout.AddLines(row, 3, e.Minutes);
                PdfLayout.AddLines(row, 4, e.ClientComments);
            }
        }

        if (entries.Any(e => e.OutsideScope))
        {
            PdfLayout.AddNote(section, "Rows marked “Outside scope” record work beyond what was agreed, covered by variation orders.", 10);
        }

        return PdfLayout.Render(document);
    }

    private static string Period(BoaDocument d) => (d.From, d.To) switch
    {
        ({ } from, { } to) when from == to => PdfLayout.Date(from),
        ({ } from, { } to) => $"{PdfLayout.Date(from)} – {PdfLayout.Date(to)}",
        ({ } from, null) => $"From {PdfLayout.Date(from)}",
        (null, { } to) => $"To {PdfLayout.Date(to)}",
        _ => "No rows yet",
    };

    private static string Count(int n, string one) => $"{n} {one}{(n == 1 ? "" : "s")}";
}
