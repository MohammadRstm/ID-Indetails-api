using ClosedXML.Excel;

namespace ID_Indetails.api.Services.Boa.Implementation;

/// <summary>
/// The CPM as an Excel workbook, laid out like the sheet it replaces: a title block (company, project, client, days),
/// then one row per entry under a frozen, filterable header: Date, Receipts, Submissions, Minutes of meetings, Client
/// comments, Outside scope. Texts are written as text, never as formulas.
/// </summary>
internal static class BoaExcel
{
    private const int HeaderRow = 6;

    private static readonly string[] Headers = ["Date", "Receipts", "Submissions", "Minutes of meetings", "Client comments", "Outside scope"];
    private static readonly double[] Widths = [14, 48, 52, 42, 42, 13];

    public static byte[] Render(BoaDocument d, string company)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("CPM");

        sheet.Cell(1, 1).Value = "Construction Progress Monitoring";
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 16;
        sheet.Cell(2, 1).Value = $"{d.ProjectTitle} · {d.ProjectCode}";
        sheet.Cell(2, 1).Style.Font.Bold = true;
        sheet.Cell(3, 1).Value = string.Join(" · ", new[] { d.Client is null ? null : $"Client: {d.Client}", d.Location }.Where(s => !string.IsNullOrWhiteSpace(s)));
        sheet.Cell(4, 1).Value = $"{company} · issued {d.Issued:MMM d, yyyy}" + (d.From is { } from && d.To is { } to ? $" · {from:MMM d, yyyy} to {to:MMM d, yyyy}" : "");
        sheet.Range(3, 1, 4, 1).Style.Font.FontColor = XLColor.FromHtml("#6B7674");

        for (var c = 0; c < Headers.Length; c++)
        {
            var cell = sheet.Cell(HeaderRow, c + 1);
            cell.Value = Headers[c];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#F3F5F4");
            sheet.Column(c + 1).Width = Widths[c];
        }

        var at = HeaderRow + 1;
        foreach (var e in d.Entries)
        {
            sheet.Cell(at, 1).Value = e.Date.ToDateTime(TimeOnly.MinValue);
            sheet.Cell(at, 1).Style.DateFormat.Format = "dd mmm yyyy";
            sheet.Cell(at, 2).Value = e.Receipts ?? "";
            sheet.Cell(at, 3).Value = e.Submissions ?? "";
            sheet.Cell(at, 4).Value = e.Minutes ?? "";
            sheet.Cell(at, 5).Value = e.ClientComments ?? "";
            sheet.Cell(at, 6).Value = e.OutsideScope ? "Yes" : "";
            at++;
        }

        var last = Math.Max(at - 1, HeaderRow);
        var table = sheet.Range(HeaderRow, 1, last, Headers.Length);
        table.Style.Alignment.WrapText = true;
        table.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
        table.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        table.Style.Border.InsideBorder = XLBorderStyleValues.Thin;
        table.Style.Border.OutsideBorderColor = XLColor.FromHtml("#DDE2E0");
        table.Style.Border.InsideBorderColor = XLColor.FromHtml("#DDE2E0");
        table.SetAutoFilter();
        sheet.SheetView.FreezeRows(HeaderRow);
        sheet.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        sheet.PageSetup.FitToPages(1, 0);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
