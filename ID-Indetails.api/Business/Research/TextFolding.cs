using System.Globalization;
using System.Text;

namespace ID_Indetails.api.Business.Research;

/// <summary>
/// Folds text so two spellings of the same words compare equal: lower case, accents and Arabic diacritics and tatweel
/// removed, Arabic letter forms unified (أ إ آ ٱ → ا, ة → ه, ى ئ → ي, ؤ → و), anything that isn't a letter or digit
/// turned into a space, and runs of spaces collapsed.
/// </summary>
public static class TextFolding
{
    public static string Fold(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var decomposed = text.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var folded = new StringBuilder(decomposed.Length);
        var space = true;
        foreach (var c in decomposed)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark || c == 'ـ') continue;
            var mapped = c switch
            {
                'أ' or 'إ' or 'آ' or 'ٱ' => 'ا',
                'ة' => 'ه',
                'ى' or 'ئ' => 'ي',
                'ؤ' => 'و',
                _ => char.IsLetterOrDigit(c) ? c : ' ',
            };
            if (mapped == ' ')
            {
                if (!space) folded.Append(' ');
                space = true;
            }
            else
            {
                folded.Append(mapped);
                space = false;
            }
        }

        return folded.ToString().TrimEnd();
    }
}
