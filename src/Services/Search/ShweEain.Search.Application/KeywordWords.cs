namespace ShweEain.Search.Application;

/// <summary>
/// The words of a keyword search (SEARCH_FILTER_SPECIFICATION §3.9). Every word must fit, each in the title of a
/// room, its town or an MRT station near it.
/// </summary>
public static class KeywordWords
{
    /// <summary>Shorter words must be right: in a short word, one other letter is usually another word.</summary>
    public const int MinLengthForTypos = 5;

    private static readonly char[] Separators = [',', ';', '"', '(', ')', '\u104A', '\u104B'];

    public static IReadOnlyList<string> Split(string keywords)
    {
        ArgumentNullException.ThrowIfNull(keywords);
        var spaced = string.Concat(keywords.ToLowerInvariant().Select(c => Separators.Contains(c) ? ' ' : c));
        return [.. spaced.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Whether the word is written in Latin letters or digits. Others (Myanmar, Chinese) are looked for as they are:
    /// they are often written without spaces, and similar letters make other words (man and woman in Myanmar).
    /// </summary>
    public static bool IsLatin(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        return word.All(c => c < '\u0250');
    }
}
