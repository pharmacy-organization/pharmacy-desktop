using System.Globalization;
using System.Text;

namespace Pharmacy.Core.Catalog;

/// <summary>
/// Reads a product-import CSV into <see cref="ImportRow"/>s. Port of the
/// column mapping <c>ProductsImport</c>'s <c>WithHeadingRow</c> does — headers
/// are lowercased and non-alphanumeric runs collapsed to one underscore, so
/// "Product Code" and "product_code" land the same. Only CSV/TXT is ported;
/// the web's XLS/XLSX/SpreadsheetML paths need a spreadsheet library this
/// client does not carry (see <c>ProductImportViewModel</c>).
/// </summary>
public static class ProductImportCsv
{
    public static IReadOnlyList<ImportRow> Parse(string csvText)
    {
        var lines = SplitLines(csvText);

        if (lines.Count == 0)
        {
            return [];
        }

        var headers = SplitLine(lines[0]).Select(NormalizeHeader).ToList();
        var rows = new List<ImportRow>();

        for (var i = 1; i < lines.Count; i++)
        {
            if (lines[i].Length == 0)
            {
                continue;
            }

            var cells = SplitLine(lines[i]);
            var map = new Dictionary<string, string>(StringComparer.Ordinal);

            for (var c = 0; c < headers.Count && c < cells.Count; c++)
            {
                map[headers[c]] = cells[c];
            }

            // SkipsEmptyRows: a row every cell of which is blank carries nothing.
            if (map.Values.All(v => v.Trim().Length == 0))
            {
                continue;
            }

            rows.Add(ToRow(map));
        }

        return rows;
    }

    private static ImportRow ToRow(IReadOnlyDictionary<string, string> row)
    {
        var costAmountText = Get(row, "cost_amount");

        if (costAmountText.Length == 0)
        {
            // The web reads a `cost_mount` fallback too — a typo some export
            // templates carry that the source deliberately tolerates.
            costAmountText = Get(row, "cost_mount");
        }

        return new ImportRow(
            Code: Get(row, "product_code"),
            Name: Get(row, "product_name"),
            Formula: NullIfEmpty(Get(row, "formula")),
            Quantity: Math.Max(0, ParseInt(Get(row, "quantity"))),
            RetailPrice: Math.Round(ParseDecimal(Get(row, "retail_price")), 2, MidpointRounding.AwayFromZero),
            CostPrice: Math.Round(ParseDecimal(Get(row, "cost_price")), 2, MidpointRounding.AwayFromZero),
            Amount: Math.Round(ParseDecimal(Get(row, "amount")), 2, MidpointRounding.AwayFromZero),
            CostAmount: Math.Round(ParseDecimal(costAmountText), 2, MidpointRounding.AwayFromZero),
            CategoryId: ParseUlongOrNull(Get(row, "category_id")),
            CompanyId: ParseUlongOrNull(Get(row, "company_id")),
            LowStockThreshold: ParsePositiveIntOrNull(Get(row, "low_stock_threshold")),
            ExpiryDate: ParseExpiryDate(Get(row, "expiry_date")));
    }

    private static string Get(IReadOnlyDictionary<string, string> row, string key) =>
        row.TryGetValue(key, out var value) ? value.Trim() : string.Empty;

    private static string? NullIfEmpty(string value) => value.Length == 0 ? null : value;

    private static int ParseInt(string value) =>
        double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? (int)Math.Round(d) : 0;

    private static decimal ParseDecimal(string value) =>
        decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0m;

    private static ulong? ParseUlongOrNull(string value) =>
        value.Length > 0 && ulong.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : null;

    private static int? ParsePositiveIntOrNull(string value)
    {
        if (value.Length == 0 || !double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
        {
            return null;
        }

        var threshold = (int)Math.Round(d);

        return threshold > 0 ? threshold : null;
    }

    /// <summary>An Excel serial date (numeric, epoch 1899-12-30) or a date string; anything unparseable is null.</summary>
    private static DateOnly? ParseExpiryDate(string value)
    {
        if (value.Length == 0)
        {
            return null;
        }

        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var serial))
        {
            return DateOnly.FromDateTime(new DateTime(1899, 12, 30).AddDays(serial));
        }

        return DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? DateOnly.FromDateTime(date)
            : null;
    }

    private static string NormalizeHeader(string header)
    {
        var builder = new StringBuilder(header.Length);
        var lastWasUnderscore = false;

        foreach (var ch in header.Trim().ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch))
            {
                builder.Append(ch);
                lastWasUnderscore = false;
            }
            else if (!lastWasUnderscore && builder.Length > 0)
            {
                builder.Append('_');
                lastWasUnderscore = true;
            }
        }

        while (builder.Length > 0 && builder[^1] == '_')
        {
            builder.Length--;
        }

        return builder.ToString();
    }

    private static List<string> SplitLines(string text)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').ToList();

        // A trailing blank line from a final newline shouldn't count as a row.
        if (lines.Count > 0 && lines[^1].Length == 0)
        {
            lines.RemoveAt(lines.Count - 1);
        }

        return lines;
    }

    /// <summary>Splits one CSV line on commas, honoring double-quoted fields (embedded commas, embedded "" as an escaped quote).</summary>
    private static List<string> SplitLine(string line)
    {
        var fields = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;

        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];

            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"')
                    {
                        current.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    current.Append(ch);
                }
            }
            else if (ch == '"')
            {
                inQuotes = true;
            }
            else if (ch == ',')
            {
                fields.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(ch);
            }
        }

        fields.Add(current.ToString());

        return fields;
    }
}
