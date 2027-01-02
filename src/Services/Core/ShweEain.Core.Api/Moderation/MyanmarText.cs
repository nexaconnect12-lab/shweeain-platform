using System.Globalization;
using System.Text;

namespace ShweEain.Core.Api.Moderation;

internal static class MyanmarText
{
    /// <summary>Full-width letters become plain ones, invisible characters go.</summary>
    public static string Clean(string text) =>
        string.Concat(text.Normalize(NormalizationForm.FormKC).Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.Format));

    /// <summary>False when what follows still belongs to the last syllable: a sign, or a consonant with asat ("မ" in "မယ်").</summary>
    public static bool EndsSyllable(string text, int next) =>
        next >= text.Length || !(IsSign(text[next]) || (next + 1 < text.Length && text[next + 1] is '\u103A' or '\u1039'));

    private static bool IsSign(char c) => c is >= '\u102B' and <= '\u103E';
}
