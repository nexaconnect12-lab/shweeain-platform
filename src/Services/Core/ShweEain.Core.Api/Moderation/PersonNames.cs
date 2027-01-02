using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using ShweEain.Listing.Application;

namespace ShweEain.Core.Api.Moderation;

/// <summary>Section <c>PersonNames</c>: the names the check knows (K-89). Latin names match in any case after the first letter.</summary>
internal sealed class PersonNamesOptions
{
    public const string SectionName = "PersonNames";

    /// <summary>Latin names that mean nothing else in an English ad: enough after "call" or "contact", or two in a row.</summary>
    [Required, MinLength(1)] public string[] Names { get; set; } = [];

    /// <summary>Latin names that are also English words ("May", "Win", "Min"): only after "Ko", "Ma" and the like, or three in a row.</summary>
    [Required] public string[] NamesAfterTitle { get; set; } = [];

    /// <summary>First syllables of names in Myanmar script, looked for only directly after ကို, ဦး, ဒေါ်, မောင် and the like.</summary>
    [Required] public string[] MyanmarNames { get; set; } = [];

    /// <summary>The same after မ, which also means "not": only names that do not read as "not …".</summary>
    [Required] public string[] MyanmarNamesAfterMa { get; set; } = [];

    /// <summary>Shops and everyday phrases that look like a name.</summary>
    [Required] public string[] Harmless { get; set; } = [];
}

/// <summary>
/// Finds likely names of people in ads and room requests, which then wait for a moderator: a name that a search engine
/// has copied cannot be taken back (K-89, T-57). It knows common names in usual places ("Ko Aung", "call Jason",
/// "ကိုအောင်"), not every name. Nothing about a hit is stored but the reason.
/// </summary>
internal sealed partial class PersonNames
{
    private static readonly HashSet<string> Titles = new(StringComparer.OrdinalIgnoreCase)
    {
        "ko", "ma", "daw", "mg", "maung", "saya", "sayama", "uncle", "aunty", "auntie", "sai", "nang", "naw",
    };

    // ကို also marks the object and ဦး counts people; as titles they start a word, and a name follows directly.
    private static readonly string[] MyanmarTitles = ["ကိုကို", "ကို", "ဦးလေး", "ဦး", "ဒေါ်", "အဒေါ်", "အန်တီ", "မောင်", "ဆရာမ", "ဆရာ"];
    private static readonly string[] MyanmarOwnName = ["ကျွန်တော့်နာမည်", "ကျွန်တော်နာမည်", "ကျွန်မနာမည်", "ကျွန်မရဲ့နာမည်", "ကျွန်တော့်အမည်", "ကျွန်မအမည်"];
    private static readonly string[] MyanmarBefore = ["ရန်", "ကျွန်တော်", "ကျွန်မ", "နာမည်", "အမည်"];

    private readonly HashSet<string> _names;
    private readonly HashSet<string> _afterTitle;
    private readonly string[] _harmless;
    private readonly string[] _myanmar;
    private readonly string[] _afterMa;

    public PersonNames(IOptions<PersonNamesOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var o = options.Value;
        _names = new HashSet<string>(o.Names, StringComparer.OrdinalIgnoreCase);
        _afterTitle = new HashSet<string>([.. o.Names, .. o.NamesAfterTitle], StringComparer.OrdinalIgnoreCase);
        _harmless = [.. o.Harmless.Select(MyanmarText.Clean).Where(w => w.Length > 0)];
        _myanmar = [.. o.MyanmarNames.Select(MyanmarText.Clean)];
        _afterMa = [.. o.MyanmarNamesAfterMa.Select(MyanmarText.Clean)];
    }

    public bool HasName(params string?[] texts)
    {
        ArgumentNullException.ThrowIfNull(texts);
        foreach (var text in texts.Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => MyanmarText.Clean(t!)))
        {
            var line = string.Join(' ', text.Split(default(char[]), StringSplitOptions.RemoveEmptyEntries));
            foreach (var phrase in _harmless)
            {
                line = line.Replace(phrase, "-", StringComparison.OrdinalIgnoreCase);
            }

            if (HasLatinName(line) || HasMyanmarName(line))
            {
                return true;
            }
        }

        return false;
    }

    private bool HasLatinName(string line)
    {
        if (OwnName().IsMatch(line))
        {
            return true;
        }

        var words = Word().Matches(line).Select(m => (Text: m.Value, Start: m.Index, End: m.Index + m.Length)).ToList();
        for (var i = 0; i + 1 < words.Count; i++)
        {
            var (word, next) = (words[i].Text, words[i + 1].Text);
            var between = line[words[i].End..words[i + 1].Start];
            if (between is not (" " or "." or ". "))
            {
                continue;
            }

            var found = word.ToUpperInvariant() switch
            {
                "MR" or "MRS" or "MDM" or "MADAM" => next.Length > 1,                       // Mr Tan, mr. lim
                "MS" => char.IsUpper(word[0]) && next.Length > 1 && char.IsUpper(next[0]) && char.IsLower(next[1]),
                "U" => word == "U" && between == " " && IsName(_names, next),               // U Hla, not "for U May"
                _ => Titles.Contains(word) && char.IsUpper(word[0]) && IsName(_afterTitle, next), // Ko Aung, Ma May
            };
            if (found || (between == " " && IsInRow(line, words, i)))
            {
                return true;
            }
        }

        // "call Jason", "contact ko aung": here small letters count too.
        var starts = words.Select((w, i) => (w.Start, Index: i)).ToDictionary(w => w.Start, w => w.Index);
        foreach (var end in ContactWord().Matches(line).Select(m => m.Index + m.Length))
        {
            if (starts.TryGetValue(end, out var at)
                && (_names.Contains(words[at].Text)
                    || (at + 1 < words.Count && (Titles.Contains(words[at].Text) || words[at].Text is "u" or "U")
                        && line[words[at].End..words[at + 1].Start] is " " or ". " && _names.Contains(words[at + 1].Text))))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>"Zaw Htet" (two sure names) or "Min Min Win" (three that could be words).</summary>
    private bool IsInRow(string line, List<(string Text, int Start, int End)> words, int i) =>
        (IsName(_names, words[i].Text) && IsName(_names, words[i + 1].Text))
        || (i + 2 < words.Count && line[words[i + 1].End..words[i + 2].Start] == " "
            && IsName(_afterTitle, words[i].Text) && IsName(_afterTitle, words[i + 1].Text) && IsName(_afterTitle, words[i + 2].Text));

    /// <summary>With a capital first letter: in small letters most of these are ordinary words.</summary>
    private static bool IsName(HashSet<string> names, string word) => char.IsUpper(word[0]) && names.Contains(word);

    // No backtracking: the time grows only with the length of the text (T-22).
    [GeneratedRegex("[A-Za-z]+", RegexOptions.CultureInvariant)]
    private static partial Regex Word();

    [GeneratedRegex(@"\b(?i:call|contact|whats ?app|viber|telegram|message|msg|text|pm|dm|ask for|look for|looking for|speak to|speak with|talk to|named|name is|this is|i am|i['\u2019]m|regards|thanks)[ :,\-]{1,3}", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex ContactWord();

    [GeneratedRegex(@"\b(?i:my name is|my name['\u2019]s) [A-Za-z]|\b(?i:contact person|contact name|agent name|owner name)(?: ?[:\-] ?| is | )[A-Z][a-z]", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking)]
    private static partial Regex OwnName();

    private bool HasMyanmarName(string text) =>
        MyanmarOwnName.Any(p => text.Contains(p, StringComparison.Ordinal))
            || MyanmarTitles.Any(title => HasTitled(text, title, _myanmar))
            || HasTitled(text, "မ", _afterMa);

    private static bool HasTitled(string text, string title, string[] names)
    {
        for (var at = text.IndexOf(title, StringComparison.Ordinal); at >= 0; at = text.IndexOf(title, at + 1, StringComparison.Ordinal))
        {
            var next = at + title.Length;
            if (StartsWord(text, at) && names.Any(n => string.CompareOrdinal(text, next, n, 0, n.Length) == 0 && MyanmarText.EndsSyllable(text, next + n.Length)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool StartsWord(string text, int at)
    {
        var before = text.AsSpan(0, at);
        var trimmed = before.TrimEnd();
        if (trimmed.Length > 0 && char.IsDigit(trimmed[^1]))
        {
            return false; // "၂ ဦး" are two people
        }

        if (before.Length == 0 || before[^1] is not (>= '\u1000' and <= '\u103F'))
        {
            return true;
        }

        foreach (var word in MyanmarBefore)
        {
            if (before.EndsWith(word, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>What the text of an ad or a room request is checked for beyond contact details, links and unit numbers.</summary>
internal sealed class AdTextScreen(OffensiveWords words, PersonNames names) : IListingTextScreen
{
    public bool IsOffensive(params string?[] texts) => words.IsOffensive(texts);

    public bool HasName(params string?[] texts) => names.HasName(texts);
}
