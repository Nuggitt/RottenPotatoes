using System.Globalization;
using System.Text;

namespace RottenPotatoes.Data.Neo4j;

/// <summary>Indexed keys for lookups and uniqueness independent of case and accents.</summary>
public static class Neo4jUserKeys
{
    public static string Normalize(string value)
    {
        var normalized = value.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        StringBuilder? key = null;
        var offset = 0;
        foreach (var rune in normalized.EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark)
            {
                key ??= new StringBuilder(normalized.Length).Append(normalized.AsSpan(0, offset));
            }
            else
            {
                key?.Append(normalized.AsSpan(offset, rune.Utf16SequenceLength));
            }
            offset += rune.Utf16SequenceLength;
        }
        return key?.ToString() ?? normalized;
    }
}
