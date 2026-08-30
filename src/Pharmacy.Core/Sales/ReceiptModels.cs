namespace Pharmacy.Core.Sales;

/// <summary>
/// Shop identity printed on the 80mm thermal receipt — port of
/// <c>config/pharmacy.php</c>. ASCII-only: the printer speaks CP437, so a
/// non-Latin tagline needs its transliteration here (the web app's raster
/// bitmap path for the Urdu original is not ported).
/// </summary>
public sealed record ReceiptSettings(
    string ShopName,
    string TaglineAscii,
    string Address,
    string Phone,
    IReadOnlyList<string> ReceiptNotes,
    string ReceiptFooter,
    string? PrinterName,
    int ColumnWidth = 48)
{
    public static ReceiptSettings Default { get; } = new(
        "Pharmacy",
        string.Empty,
        string.Empty,
        string.Empty,
        [],
        "Thank you for your purchase!",
        null);
}
