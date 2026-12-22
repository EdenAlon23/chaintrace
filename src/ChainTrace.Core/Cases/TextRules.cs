using System.Globalization;
using System.Text;

namespace ChainTrace.Core.Cases;

/// <summary>
/// Free text from investigators is stored as written, minus characters that can disguise it:
/// control characters, and bidirectional overrides that make Hebrew/English text display in a
/// different order than it was typed. HTML escaping is the UI's job, at output time.
/// </summary>
public static class TextRules
{
    public static string CleanSingleLine(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Clean(text, keepNewlines: false).Trim();
    }

    public static string CleanMultiline(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Clean(text.ReplaceLineEndings("\n"), keepNewlines: true).Trim();
    }

    private static string Clean(string text, bool keepNewlines)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var rune in text.Normalize(NormalizationForm.FormC).EnumerateRunes())
        {
            if (rune.Value == '\n' && keepNewlines)
            {
                builder.Append('\n');
                continue;
            }

            if (rune.Value is '\t' or '\n')
            {
                builder.Append(' ');
                continue;
            }

            var category = Rune.GetUnicodeCategory(rune);
            if (category is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.Surrogate or UnicodeCategory.PrivateUse
                or UnicodeCategory.OtherNotAssigned)
            {
                // Format (Cf) covers the bidi overrides and isolates (U+202A-202E, U+2066-2069) and zero-width characters.
                continue;
            }

            builder.Append(rune.ToString());
        }

        return builder.ToString();
    }
}
