using ID_Indetails.api.Enums;
using ID_Indetails.api.Models;

namespace ID_Indetails.api.Business.Execution;

/// <summary>
/// Supplier orders: papers an Execution employee drafts to send to a supplier, kept under an Execution project and never
/// part of its money. How a row's amount and the order's totals are worked out, what a new order starts with, and who
/// reads which order.
/// </summary>
public static class SupplierOrderRules
{
    public const string Usd = "USD";
    public const string Lbp = "LBP";
    public static readonly IReadOnlyList<string> Currencies = [Usd, Lbp];

    public const string Series = "PO";
    public const int MaxSupplierNameLength = 200;
    public const int MaxColumns = 21;
    public const int MaxFields = 20;
    public const int MaxRows = 500;
    public const int MaxLabelLength = 80;
    public const int MaxColumnIdLength = 40;
    public const int MaxFieldValueLength = 300;
    public const int MaxCellLength = 500;
    public const int MaxNoteLength = 2000;
    public const decimal MinWidth = 0.5m;
    public const decimal MaxWidth = 12m;

    /// <summary>The largest amount anywhere on an order: totals are kept as decimal(18,2).</summary>
    public const decimal MaxAmount = 999_999_999_999m;

    /// <summary>The columns every order has: they can be renamed and moved, never removed.</summary>
    public static readonly IReadOnlyList<SupplierOrderColumnKind> RequiredKinds =
        [SupplierOrderColumnKind.Quantity, SupplierOrderColumnKind.UnitPrice, SupplierOrderColumnKind.Amount, SupplierOrderColumnKind.MyShare];

    private static readonly SupplierOrderColumn MyShareColumn =
        new("my_share", SupplierOrderColumnKind.MyShare, "% حصتي", "My share %", TextDirection.Ltr, 1.5m);

    /// <summary>The kinds of which an order has at most one column.</summary>
    public static bool IsSingle(SupplierOrderColumnKind kind) => kind is not (SupplierOrderColumnKind.Text or SupplierOrderColumnKind.Number);

    /// <summary>PO-2026-001.</summary>
    public static string Number(int year, int sequence) => $"{Series}-{year}-{sequence:000}";

    /// <summary>The caller reads, changes and deletes their own orders; the manage permission reaches everyone's.</summary>
    public static bool CanReach(bool isOwn, bool canManageAll) => isOwn || canManageAll;

    /// <summary>Whole pounds; cents in dollars.</summary>
    public static int Decimals(string currency) => currency == Lbp ? 0 : 2;

    /// <summary>
    /// A row's amount: quantity × unit price, less its discount, when both are given; otherwise the amount typed in
    /// (null when there is none).
    /// </summary>
    public static decimal? RowAmount(SupplierOrderRow row, string currency)
        => row is { Quantity: { } quantity, UnitPrice: { } price }
            ? Math.Round(quantity * price * (1 - (row.Discount ?? 0) / 100m), Decimals(currency), MidpointRounding.AwayFromZero)
            : row.Amount;

    /// <summary>Whether the rows carry the writer's share. The whole order's is then not used, so nothing counts twice.</summary>
    public static bool HasRowShares(IEnumerable<SupplierOrderRow> rows) => rows.Any(r => r.MyShare > 0);

    /// <summary>What the writer gets of a row's amount.</summary>
    public static decimal RowShare(SupplierOrderRow row, string currency) => Share(RowAmount(row, currency) ?? 0, row.MyShare, currency);

    private static decimal Share(decimal amount, decimal? percent, string currency)
        => Math.Round(amount * (percent ?? 0) / 100m, Decimals(currency), MidpointRounding.AwayFromZero);

    /// <summary>Orders saved before 29 Dec 2026 have no my share column: they get it when they are read.</summary>
    public static SupplierOrderContent WithMyShare(SupplierOrderContent content)
        => content.Columns.Any(c => c.Kind == SupplierOrderColumnKind.MyShare)
            ? content
            : content with { Columns = [.. content.Columns, MyShareColumn] };

    public sealed record Totals(int Rows, decimal ItemCount, decimal Total, decimal MyShare);

    /// <summary>
    /// The item count is the quantities added up (the paper's "عدد الأصناف") and the total is the rows' amounts. The
    /// writer's share is worked out beside them, of the amounts: each row's own percentage, or the whole order's of the
    /// total. It is never part of the total.
    /// </summary>
    public static Totals Compute(SupplierOrderContent content, string currency)
    {
        var total = content.Rows.Sum(r => RowAmount(r, currency) ?? 0);
        var count = content.Rows.Sum(r => r.Quantity ?? 0);
        var myShare = HasRowShares(content.Rows)
            ? content.Rows.Sum(r => RowShare(r, currency))
            : Share(total, content.MyShare, currency);
        return new Totals(content.Rows.Count, count, total, myShare);
    }

    /// <summary>
    /// The total in the other currency at <paramref name="lbpPerUsd"/>: an order in pounds in dollars, and one in
    /// dollars in pounds. Null without a rate.
    /// </summary>
    public static decimal? Converted(decimal total, string currency, decimal? lbpPerUsd)
        => lbpPerUsd is not { } rate || rate <= 0
            ? null
            : currency == Lbp
                ? Math.Round(total / rate, 2, MidpointRounding.AwayFromZero)
                : Math.Round(total * rate, 0, MidpointRounding.AwayFromZero);

    public static string OtherCurrency(string currency) => currency == Lbp ? Usd : Lbp;

    /// <summary>
    /// What a new order starts with: the fields and columns of the paper the company sends today. Any of them can be
    /// changed or taken out, except the columns of <see cref="RequiredKinds"/>.
    /// </summary>
    public static SupplierOrderContent DefaultContent() => new()
    {
        Fields =
        [
            new("العنوان", "Address", null),
            new("الهاتف", "Phone", null, TextDirection.Ltr),
            new("المرجع", "Reference", null),
            new("رقم الحساب", "Account No.", null, TextDirection.Ltr),
        ],
        Columns =
        [
            new("code", SupplierOrderColumnKind.Text, "رمز الصنف", "Product Code", TextDirection.Ltr, 2),
            new("description", SupplierOrderColumnKind.Text, "الوصف", "Description", TextDirection.Auto, 5),
            new("filling", SupplierOrderColumnKind.Number, "تعبئة", "Filling", TextDirection.Ltr),
            new("box", SupplierOrderColumnKind.Number, "صندوق", "Box", TextDirection.Ltr),
            new("part", SupplierOrderColumnKind.Number, "جزء", "Part", TextDirection.Ltr),
            new("quantity", SupplierOrderColumnKind.Quantity, "الكمية", "Quantity", TextDirection.Ltr),
            new("unit_price", SupplierOrderColumnKind.UnitPrice, "السعر الإفرادي", "Unit Price", TextDirection.Ltr, 2),
            new("discount", SupplierOrderColumnKind.Discount, "% حسم", "Discount %", TextDirection.Ltr),
            new("amount", SupplierOrderColumnKind.Amount, "المبلغ الإجمالي", "Amount", TextDirection.Ltr, 2),
            MyShareColumn,
        ],
        Rows = [],
    };
}
