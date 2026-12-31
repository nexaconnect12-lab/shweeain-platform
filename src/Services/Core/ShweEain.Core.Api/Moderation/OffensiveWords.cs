using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using ShweEain.Listing.Application;
using ShweEain.Messaging.Application;

namespace ShweEain.Core.Api.Moderation;

/// <summary>Section <c>OffensiveWords</c>. The words are reviewed by a native speaker (D-20) and are the owner's decision.</summary>
internal sealed class OffensiveWordsOptions
{
    public const string SectionName = "OffensiveWords";

    /// <summary>
    /// Sexual, hateful and threatening words and phrases. Latin ones match whole words, also with letters drawn out
    /// ("fuuuck"); Myanmar ones match anywhere on whole syllables, because Myanmar puts no spaces between words.
    /// </summary>
    [Required, MinLength(1)] public string[] Words { get; set; } = [];

    /// <summary>Harmless Myanmar words that contain one of <see cref="Words"/>, such as "ဆိုဖာ" (sofa).</summary>
    [Required] public string[] Harmless { get; set; } = [];
}

/// <summary>
/// The filter for offensive content that Apple asks of apps where people write (App Review Guideline 1.2): ads and
/// requests with such a word wait for a moderator, a chat message with one is not sent. It finds words, not meanings;
/// reporting and blocking remain for the rest. Nothing about a hit is stored or logged.
/// </summary>
internal sealed partial class OffensiveWords : IListingTextScreen, IMessagingTextScreen
{
    private readonly Regex? _latin;
    private readonly string[] _myanmar;
    private readonly string[] _harmless;

    public OffensiveWords(IOptions<OffensiveWordsOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var words = options.Value.Words.Select(w => w.Trim()).Where(w => w.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var latin = words.Where(w => w.All(char.IsAscii)).Select(Pattern).ToList();
        // No backtracking: the time grows only with the length of the text (T-22).
        _latin = latin.Count == 0 ? null : new Regex($@"\b(?:{string.Join('|', latin)})\b", RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        _myanmar = [.. words.Where(w => !w.All(char.IsAscii)).Select(Myanmar)];
        _harmless = [.. options.Value.Harmless.Select(Myanmar).Where(w => w.Length > 0)];
    }

    public bool IsOffensive(params string?[] texts)
    {
        ArgumentNullException.ThrowIfNull(texts);
        return texts.Any(t => !string.IsNullOrWhiteSpace(t) && (_latin?.IsMatch(Latin(t)) == true || HasMyanmar(Myanmar(t))));
    }

    private bool HasMyanmar(string text)
    {
        foreach (var word in _harmless)
        {
            text = text.Replace(word, " ", StringComparison.Ordinal);
        }

        return _myanmar.Any(word =>
        {
            for (var at = text.IndexOf(word, StringComparison.Ordinal); at >= 0; at = text.IndexOf(word, at + 1, StringComparison.Ordinal))
            {
                if (EndsSyllable(text, at + word.Length))
                {
                    return true;
                }
            }

            return false;
        });
    }

    /// <summary>False when what follows still belongs to the last syllable: a sign, or a consonant with asat ("မ" in "မယ်").</summary>
    private static bool EndsSyllable(string text, int next) =>
        next >= text.Length || !(IsSign(text[next]) || (next + 1 < text.Length && text[next + 1] is '\u103A' or '\u1039'));

    private static bool IsSign(char c) => c is >= '\u102B' and <= '\u103E';

    /// <summary>Each letter one or more times; a doubled letter at least twice.</summary>
    private static string Pattern(string word)
    {
        var pattern = new StringBuilder();
        var text = Latin(word);
        for (var i = 0; i < text.Length;)
        {
            var run = 1;
            while (i + run < text.Length && text[i + run] == text[i])
            {
                run++;
            }

            pattern.Append(CultureInfo.InvariantCulture, $"{text[i]}{{{run},}}");
            i += run;
        }

        return pattern.ToString();
    }

    /// <summary>Small letters and digits with single spaces for everything else.</summary>
    private static string Latin(string text) => Other().Replace(Clean(text).ToLowerInvariant(), " ").Trim();

    /// <summary>Without spaces between Myanmar letters: people set them where they like.</summary>
    private static string Myanmar(string text) => InnerSpace().Replace(Clean(text), string.Empty).Trim();

    /// <summary>Full-width letters become plain ones, invisible characters go.</summary>
    private static string Clean(string text) =>
        string.Concat(text.Normalize(NormalizationForm.FormKC).Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.Format));

    [GeneratedRegex("[^a-z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex Other();

    [GeneratedRegex(@"(?<=[\u1000-\u109F])\s+(?=[\u1000-\u109F])", RegexOptions.CultureInvariant)]
    private static partial Regex InnerSpace();
}

internal static class OffensiveWordsSetup
{
    public static void AddOffensiveWords(this IHostApplicationBuilder builder)
    {
        builder.Services.AddOptions<OffensiveWordsOptions>().Bind(builder.Configuration.GetSection(OffensiveWordsOptions.SectionName)).ValidateDataAnnotations().ValidateOnStart();
        builder.Services.AddSingleton<OffensiveWords>();
        builder.Services.AddSingleton<IMessagingTextScreen>(sp => sp.GetRequiredService<OffensiveWords>());
        builder.Services.AddSingleton<IListingTextScreen>(sp => sp.GetRequiredService<OffensiveWords>()); // the last one counts, over the module's own
    }
}
