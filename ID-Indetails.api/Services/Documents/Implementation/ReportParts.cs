using System.Globalization;
using ID_Indetails.api.Business.Reports;
using ID_Indetails.api.Constants;
using ID_Indetails.api.DTO.Response.Company;
using ID_Indetails.api.DTO.Response.Finance;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Shapes.Charts;
using MigraDoc.DocumentObjectModel.Tables;

namespace ID_Indetails.api.Services.Documents.Implementation;

/// <summary>What the monthly and annual company reports share: the revenue and profit chart, and how they write figures. Black and white.</summary>
internal static class ReportParts
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly Color Black = Colors.Black;
    private static readonly Color Grey = new(0x9A, 0x9A, 0x9A);
    private static readonly Color LightGrey = new(0xE3, 0xE3, 0xE3);

    /// <summary>What clients still owe each business: agreed prices with TVA less what was received, invoiced or not.</summary>
    internal static void WhatClientsOwe(Section section, CompanyOverviewResponse now)
    {
        PdfLayout.AddHeading(section, "What clients still owe, invoiced or not");
        PdfLayout.AddTotals(section,
        [
            .. now.Domains.Select(d => new TotalRow(d.Domain == DomainCodes.Design ? "Design" : "Execution", Whole(d.Owed))),
            new TotalRow("Owed in all", Whole(now.Owed), true),
        ]);
    }

    internal static void TrendChart(Section section, IReadOnlyList<CompanyMonthResponse> trend)
        => TrendChart(section, trend.Select(m => m.Month).ToList(), "Revenue", trend.Select(m => m.Revenue).ToList(), "Net profit", trend.Select(m => m.NetProfit).ToList());

    /// <summary>Months as grey bars with a black line over them.</summary>
    internal static void TrendChart(
        Section section,
        IReadOnlyList<DateOnly> months,
        string barsName,
        IReadOnlyList<decimal> bars,
        string lineName,
        IReadOnlyList<decimal> line)
    {
        var chart = section.AddChart(ChartType.Column2D);
        chart.Width = Unit.FromCentimeter(PdfLayout.ContentWidthCm);
        chart.Height = Unit.FromCentimeter(6.5);
        chart.LineFormat.Visible = false;

        var revenue = chart.SeriesCollection.AddSeries();
        revenue.Name = barsName;
        revenue.Add(bars.Select(b => (double)b).ToArray());
        revenue.FillFormat.Color = Grey;
        revenue.LineFormat.Visible = false;

        var profit = chart.SeriesCollection.AddSeries();
        profit.Name = lineName;
        profit.ChartType = ChartType.Line;
        profit.Add(line.Select(l => (double)l).ToArray());
        profit.LineFormat.Color = Black;
        profit.LineFormat.Width = 1.5;
        profit.MarkerStyle = MarkerStyle.Circle;
        profit.MarkerSize = 5;
        profit.MarkerForegroundColor = Black;
        profit.MarkerBackgroundColor = Black;

        chart.XValues.AddXSeries().Add(months.Select(m => m.ToString("MMM", Invariant)).ToArray());
        chart.XAxis.TickLabels.Font.Size = 7.5;
        chart.XAxis.MajorTickMark = TickMarkType.None;
        chart.YAxis.TickLabels.Format = "$#,##0,'k'";
        chart.YAxis.TickLabels.Font.Size = 7.5;
        chart.YAxis.MajorTickMark = TickMarkType.Outside;
        chart.YAxis.HasMajorGridlines = true;
        chart.YAxis.MajorGridlines.LineFormat.Color = LightGrey;
        chart.YAxis.MajorGridlines.LineFormat.Width = 0.5;
        chart.PlotArea.LineFormat.Visible = false;
    }

    /// <summary>A short table stays on one page rather than leaving a row or two on the next.</summary>
    internal static void KeepTogether(Table table)
    {
        if (table.Rows.Count > 1)
        {
            table.Rows[0].KeepWith = table.Rows.Count - 1;
        }
    }

    /// <summary>+6.5% or -6.5%; for a cost, the change of the cost itself, marked "worse" when it grew.</summary>
    internal static string ChangeText(decimal now, decimal before, bool cost)
    {
        if (MonthlyReportRules.Change(now, before) is not { } c)
        {
            return "-";
        }

        var text = (c >= 0 ? "+" : "-") + MonthlyReportRules.Pct(Math.Abs(c));
        var worse = cost ? c > 0 : c < 0;
        return worse ? text + " (worse)" : text;
    }

    internal static string ChangeNote(decimal now, decimal before)
        => MonthlyReportRules.Change(now, before) is { } c ? $"{(c >= 0 ? "+" : "-")}{MonthlyReportRules.Pct(Math.Abs(c))} on the month before" : "No month before to compare";

    internal static string Margin(decimal profit, decimal revenue) => revenue == 0 ? "No revenue" : $"{MonthlyReportRules.Pct(profit / revenue)} margin";

    internal static string MarginOf(decimal? share) => share is { } s ? MonthlyReportRules.Pct(s) : "-";

    internal static string Whole(decimal amount) => (amount < 0 ? "-$" : "$") + Math.Abs(Math.Round(amount)).ToString("N0", Invariant);

    internal static string Out(decimal amount) => amount == 0 ? "$0" : "-" + Whole(Math.Abs(amount)).TrimStart('-');

    internal static string Signed(decimal amount) => (amount > 0 ? "+" : "") + Whole(amount);

    internal static string Hours(int minutes) => (minutes / 60m).ToString("N0", Invariant) + " h";

    internal static string AgeLabel(AgingResponse a) => a switch
    {
        { FromDays: 0, ToDays: 0 } => "Not yet due",
        { ToDays: null } => $"{a.FromDays - 1}+ days late",
        _ => $"{a.FromDays} to {a.ToDays} days late",
    };
}
