using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Pharmacy.Core.Catalog;

/// <summary>
/// Port of Laravel's <c>Str::slug()</c>, which the web app's
/// <c>Category::booted()</c> saving hook uses to fill an empty slug.
///
/// The steps below are a line-for-line transcription of the PHP so a name
/// slugged here and a name slugged on the web produce the same string —
/// otherwise the same category typed on the two clients gets two slugs.
///
/// One deviation: Laravel runs the title through its transliteration table
/// (<c>Str::ascii</c>), which maps things like "ß" to "ss". Here the value is
/// Unicode-decomposed and its combining marks dropped, which handles accents
/// ("Créme" to "Creme") but leaves an unmapped letter alone rather than
/// inventing a transliteration for it. Product names are ASCII in practice.
/// </summary>
public static class Slug
{
    public static string Make(string title, string separator = "-")
    {
        var value = StripAccents(title);

        // The other separator collapses into the chosen one, so "a_b" and
        // "a-b" cannot slug differently.
        var flip = separator == "-" ? "_" : "-";
        value = Regex.Replace(value, $"[{Regex.Escape(flip)}]+", separator);

        value = value.Replace("@", $"{separator}at{separator}", StringComparison.Ordinal);

        // Drop everything that is not the separator, a letter, a number or
        // whitespace. \p{L}/\p{N} are the .NET spelling of PHP's \pL/\pN.
        value = Regex.Replace(
            value.ToLowerInvariant(),
            $"[^{Regex.Escape(separator)}\\p{{L}}\\p{{N}}\\s]+",
            string.Empty);

        // Runs of separator or whitespace become a single separator.
        value = Regex.Replace(value, $"[{Regex.Escape(separator)}\\s]+", separator);

        return value.Trim(separator.ToCharArray());
    }

    private static string StripAccents(string value)
    {
        var decomposed = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);

        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(ch);
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }
}
