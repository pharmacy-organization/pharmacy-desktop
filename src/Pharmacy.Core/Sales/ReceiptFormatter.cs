using System.Globalization;
using System.Text;
using Pharmacy.Core.Enums;

namespace Pharmacy.Core.Sales;

/// <summary>
/// Builds the raw ESC/POS byte stream for an 80mm thermal receipt — port of
/// the web app's <c>qz-print.js</c>/<c>pos.js</c> (<c>buildEscpos()</c> and
/// <c>rcptData()</c>). One layout serves both a fresh checkout and a reprint
/// from order history, since both start from the same <see cref="OrderDetail"/>
/// shape.
///
/// Fixed at the web app's own defaults — 48 columns, Font A (regular) item
/// table, normal-height lines — rather than porting the per-till
/// <c>localStorage</c> overrides, which have no desktop equivalent yet.
/// ASCII-only: no raster-bitmap path for a non-Latin tagline (see
/// <see cref="ReceiptSettings.TaglineAscii"/>).
/// </summary>
public static class ReceiptFormatter
{
    private const string Init = "\x1B\x40";
    private const string Left = "\x1B\x61\x00";
    private const string Center = "\x1B\x61\x01";
    private const string BoldOn = "\x1B\x45\x01";
    private const string BoldOff = "\x1B\x45\x00";
    private const string Tall = "\x1D\x21\x01";
    private const string Big = "\x1D\x21\x11";
    private const string Normal = "\x1D\x21\x00";
    private const string SmallFont = "\x1B\x4D\x01";
    private const string RegularFont = "\x1B\x4D\x00";
    private const string Cut = "\x1D\x56\x00";

    /// <summary>Builds the receipt and encodes it as CP437 bytes ready to send straight to the printer.</summary>
    /// <summary>
    /// Every char in the built string is already a raw byte value 0-255 —
    /// printable text is ASCII-only (<see cref="Ascii"/> strips the rest) and
    /// the ESC/POS command bytes are built directly from byte values (see
    /// <see cref="LoHi"/>). A straight per-char cast is what "sends CP437
    /// bytes" actually means here: nothing needs codepage <em>translation</em>
    /// because nothing above 0x7E ever reaches this string as text.
    /// </summary>
    public static byte[] BuildEscPos(OrderDetail order, ReceiptSettings settings)
    {
        var text = BuildText(order, settings);
        var bytes = new byte[text.Length];

        for (var i = 0; i < text.Length; i++)
        {
            bytes[i] = (byte)text[i];
        }

        return bytes;
    }

    private static string BuildText(OrderDetail order, ReceiptSettings settings)
    {
        var w = settings.ColumnWidth;
        var b = w; // item table runs in the default regular font — same column count as everything else
        var cols = ItemColumns(b);
        var vw = Math.Min(12, w - 14);
        var dots = w * 12;

        var rows = BuildRows(order);
        var gross = Money.Round(rows.Sum(r => r.Total));
        var lineDiscount = Money.Round(rows.Sum(r => r.Disc));
        var discount = Money.Round(lineDiscount + order.DiscountAmount);

        var s = new StringBuilder();
        s.Append(Init).Append(LeftMargin(0)).Append(AreaWidth(dots)).Append(Center);
        // Double-width + double-height so the shop name reads as a real banner
        // across most of the roll — wrap width halves since double-width
        // chars only fit half as many per line.
        s.Append(Big).Append(BoldOn).Append(Wrap(Ascii(settings.ShopName).ToUpperInvariant(), w / 2)).Append(Normal).Append(BoldOff);

        var tag = Ascii(settings.TaglineAscii);

        if (tag.Length > 0)
        {
            s.Append(tag).Append('\n');
        }

        var mw = (int)Math.Round(w * 4 / 3.0);

        if (settings.Address.Length > 0)
        {
            s.Append(SmallFont).Append(Wrap(Ascii(settings.Address), mw)).Append(RegularFont);
        }

        if (settings.Phone.Length > 0)
        {
            s.Append("Phone: ").Append(Ascii(settings.Phone)).Append('\n');
        }

        s.Append(Left).Append(Line('=', w));

        s.Append(SmallFont);
        s.Append(Lrb("ID", Ascii(order.Order.Reference), mw));
        s.Append(Lrb("Date", order.Order.CreatedDisplay, mw));
        s.Append(Lrb("Cashier", Ascii(order.Order.CashierDisplay), mw));

        if (!string.IsNullOrWhiteSpace(order.Order.CustomerName))
        {
            s.Append(Lrb("Customer", Ascii(order.Order.CustomerName), mw));
        }

        s.Append(RegularFont);
        s.Append(Line('=', w));

        var head = new List<Cell> { new("#", cols.No, false), new("Item", cols.Name, false), new("Qty", cols.Qty, true) };

        if (cols.Disc > 0)
        {
            head.Add(new Cell("Disc", cols.Disc, true));
        }

        head.Add(new Cell("Value", cols.Total, true));

        s.Append(Row(head, b));
        s.Append(Line('=', b));

        var i = 0;

        foreach (var r in rows)
        {
            i++;

            var name = Ascii(r.Name);
            var no = i + ".";
            var cells = new List<Cell>();

            if (name.Length > cols.Name)
            {
                // A name too long takes its own line so the figures below
                // stay under their headings.
                s.Append(Wrap(no + " " + name, b));
                cells.Add(new Cell(string.Empty, cols.No, false));
                cells.Add(new Cell(string.Empty, cols.Name, false));
            }
            else
            {
                cells.Add(new Cell(no, cols.No, false));
                cells.Add(new Cell(name, cols.Name, false));
            }

            cells.Add(new Cell(r.Qty.ToString(CultureInfo.InvariantCulture), cols.Qty, true));

            if (cols.Disc > 0)
            {
                cells.Add(new Cell(r.Disc > 0.005m ? "-" + RMoney(r.Disc) : "-", cols.Disc, true));
            }

            // The charged (net) amount, not the pre-discount list total —
            // port of pos.js's rcptData() printing r.net rather than r.total.
            cells.Add(new Cell(RMoney(r.Net), cols.Total, true));

            s.Append(Row(cells, b));
        }

        s.Append(Line('=', w));

        s.Append(Row([new Cell("Gross Value", w - vw, false), new Cell(RMoney(gross), vw, true)], w));

        if (discount > 0.005m)
        {
            s.Append(Row([new Cell("Discount", w - vw, false), new Cell("-" + RMoney(discount), vw, true)], w));
        }

        s.Append(Line('=', w));

        s.Append(Tall).Append(BoldOn);
        s.Append(Row([new Cell("TOTAL", w - vw, false), new Cell(RMoney(order.Order.Total), vw, true)], w));
        s.Append(Normal).Append(BoldOff);

        if (order.ShowCreditBlock)
        {
            s.Append(Row([new Cell("Paid", w - vw, false), new Cell(RMoney(order.AmountPaid), vw, true)], w));
            s.Append(BoldOn);
            s.Append(Row([new Cell("Balance Due", w - vw, false), new Cell(RMoney(order.BalanceDue), vw, true)], w));
            s.Append(BoldOff);
        }

        s.Append(Line('-', w));

        s.Append(Center);

        foreach (var note in settings.ReceiptNotes)
        {
            s.Append(Wrap(Ascii(note), w));
        }

        s.Append('\n').Append(Ascii(settings.ReceiptFooter)).Append('\n');
        s.Append(Left).Append(Feed(4)).Append(Cut);

        return s.ToString();
    }

    /// <summary>
    /// Priced-out receipt lines. Per-batch segments of one product+mode
    /// (a FIFO sale split across batches) collapse to a single row, keeping
    /// gross (list) and net (charged) amounts so the line's own discount
    /// survives the average. Port of <c>PosService::receiptData()</c>'s
    /// grouping plus <c>pos.js</c>'s <c>rcptData()</c> pricing.
    /// </summary>
    private static List<ReceiptRow> BuildRows(OrderDetail order)
    {
        var groups = new Dictionary<(string Name, string Mode), (int Qty, decimal Net, decimal Gross)>();

        foreach (var item in order.Items)
        {
            var key = (item.ProductName, item.SaleMode);
            var existing = groups.GetValueOrDefault(key);

            groups[key] = (
                existing.Qty + item.Quantity,
                existing.Net + (item.UnitPrice * item.Quantity),
                existing.Gross + (item.EffectiveBasePrice * item.Quantity));
        }

        var rows = new List<ReceiptRow>();

        foreach (var ((name, mode), g) in groups)
        {
            var qty = g.Qty == 0 ? 1 : g.Qty;
            var price = Money.Round(g.Net / qty);
            var list = Money.Round(g.Gross / qty);
            var rate = Math.Max(list, price);

            rows.Add(new ReceiptRow(
                name + (SaleUnits.IsLoose(mode) ? " (tablet)" : string.Empty),
                g.Qty,
                Money.Round((rate - price) * g.Qty),
                Money.Round(rate * g.Qty),
                Money.Round(price * g.Qty)));
        }

        return rows;
    }

    private readonly record struct ReceiptRow(string Name, int Qty, decimal Disc, decimal Total, decimal Net);

    private readonly record struct Cell(string Text, int Width, bool Right);

    /// <summary>Item-table column widths for a Font-B roll of <paramref name="width"/> characters.</summary>
    private static (int No, int Name, int Qty, int Disc, int Total) ItemColumns(int width)
    {
        const int no = 3;
        const int qty = 4;
        const int total = 9;
        var disc = width >= 44 ? 8 : 0;

        return (no, width - (no + qty + disc + total), qty, disc, total);
    }

    private static string Lrb(string label, string value, int width) => label + Lr(string.Empty, value, width - label.Length);

    /// <summary>Left text + right text padded to one full line.</summary>
    private static string Lr(string left, string right, int width)
    {
        var space = width - left.Length - right.Length;

        if (space < 1)
        {
            left = left[..Math.Max(0, width - right.Length - 1)];

            return left + " " + right + "\n";
        }

        return left + new string(' ', space) + right + "\n";
    }

    private static string Row(IReadOnlyList<Cell> cells, int width)
    {
        var s = new StringBuilder();

        foreach (var cell in cells)
        {
            s.Append(cell.Right ? PadL(cell.Text, cell.Width) : PadR(cell.Text, cell.Width));
        }

        var line = s.ToString();

        return (line.Length > width ? line[..width] : line) + "\n";
    }

    /// <summary>Left-aligned pad/clip (the field's own text starts at column 0).</summary>
    private static string PadR(string text, int width) =>
        text.Length >= width ? text[..width] : text + new string(' ', width - text.Length);

    /// <summary>Right-aligned pad/clip (used for numeric columns, despite the name mirroring <c>QZP.padL</c>).</summary>
    private static string PadL(string text, int width) =>
        text.Length >= width ? text[^width..] : new string(' ', width - text.Length) + text;

    private static string Line(char ch, int width) => new string(ch, width) + "\n";

    /// <summary>Word-wraps to <paramref name="width"/>; a single word longer than the line is hard-split.</summary>
    private static string Wrap(string text, int width)
    {
        if (text.Length == 0)
        {
            return "\n";
        }

        var s = new StringBuilder();
        var line = new StringBuilder();

        foreach (var word in text.Split(' '))
        {
            var candidate = line.Length == 0 ? word : line + " " + word;

            if (candidate.Length <= width)
            {
                line.Clear().Append(candidate);

                continue;
            }

            if (line.Length > 0)
            {
                s.Append(line).Append('\n');
                line.Clear();
            }

            var remaining = word;

            while (remaining.Length > width)
            {
                s.Append(remaining[..width]).Append('\n');
                remaining = remaining[width..];
            }

            line.Append(remaining);
        }

        if (line.Length > 0)
        {
            s.Append(line);
        }

        s.Append('\n');

        return s.ToString();
    }

    private static string Feed(int n) => "\x1B\x64" + (char)n;

    private static string LeftMargin(int dots) => "\x1D\x4C" + LoHi(dots);

    private static string AreaWidth(int dots) => "\x1D\x57" + LoHi(dots);

    private static string LoHi(int n)
    {
        n = Math.Max(0, n);

        return string.Empty + (char)(n & 0xFF) + (char)((n >> 8) & 0xFF);
    }

    private static string RMoney(decimal value) => Money.Round(value).ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>
    /// The printer has no codepage for anything outside CP437 — fold common
    /// smart punctuation to ASCII and drop what's left, exactly as the web
    /// app's <c>ascii()</c> does before a name/address/phone reaches the head.
    /// </summary>
    private static string Ascii(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var s = text
            .Replace('‘', '\'').Replace('’', '\'').Replace('ʼ', '\'')
            .Replace('“', '"').Replace('”', '"')
            .Replace('–', '-').Replace('—', '-')
            .Replace("…", "...");

        var sb = new StringBuilder(s.Length);

        foreach (var c in s)
        {
            if (c is >= (char)0x20 and <= (char)0x7E)
            {
                sb.Append(c);
            }
        }

        return sb.ToString();
    }
}
