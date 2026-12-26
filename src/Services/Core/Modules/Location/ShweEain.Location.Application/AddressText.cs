namespace ShweEain.Location.Application;

public static class AddressText
{
    /// <summary>"ANG MO KIO AVENUE 3" → "Ang Mo Kio Avenue 3".</summary>
    public static string Title(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var letters = text.ToCharArray();
        var startOfWord = true;
        for (var i = 0; i < letters.Length; i++)
        {
            var c = letters[i];
            if (char.IsAsciiLetter(c))
            {
                letters[i] = startOfWord ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c);
                startOfWord = false;
            }
            else
            {
                // "10A" keeps its letter; the "s" of "George's" is not a new word.
                startOfWord = c != '\'' && c != '’';
            }
        }

        return new string(letters);
    }
}
