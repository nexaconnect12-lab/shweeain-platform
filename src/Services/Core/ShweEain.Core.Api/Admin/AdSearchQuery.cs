using System.Text;
using System.Text.RegularExpressions;

namespace ShweEain.Core.Api.Admin;

/// <summary>
/// The search box and page of the staff lists of all ads. An ID in the text, also inside a pasted link to an ad, looks
/// for that ad or for the ads of that account; anything else looks for words.
/// </summary>
internal sealed partial record AdSearchQuery(string? Text, Guid? Id, Guid? Before)
{
    public const int MaxLength = 200;

    /// <summary>The query, or the field that is wrong.</summary>
    public static (AdSearchQuery? Query, IResult? Problem) Parse(string? q, string? cursor)
    {
        Guid? before = null;
        if (!string.IsNullOrEmpty(cursor))
        {
            if (!Guid.TryParseExact(cursor, "D", out var id))
            {
                return (null, AdminEndpoints.Invalid("cursor", "The cursor is not valid."));
            }

            before = id;
        }

        var text = q?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return (new AdSearchQuery(null, null, before), null);
        }

        if (text.Length > MaxLength || text.Any(char.IsControl))
        {
            return (null, AdminEndpoints.Invalid("q", $"q has at most {MaxLength} characters and no control characters."));
        }

        var found = AnyId().Match(text);
        return found.Success
            ? (new AdSearchQuery(null, Guid.Parse(found.Value), before), null)
            : (new AdSearchQuery(text.Normalize(NormalizationForm.FormC), null, before), null);
    }

    [GeneratedRegex("[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AnyId();
}
