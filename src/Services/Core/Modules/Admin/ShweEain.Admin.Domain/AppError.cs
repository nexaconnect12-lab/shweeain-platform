using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ShweEain.Admin.Domain;

public enum AppPlatform
{
    Android,
    Ios,
}

/// <summary>
/// An error inside the app, counted once per place in the program. It says where the program failed and nothing about
/// who used it: no account, no message of the error (it could repeat what somebody typed), only lines that look like a
/// stack trace. Erased <c>Retention:AppErrorDays</c> after it was last seen.
/// </summary>
public sealed partial class AppError
{
    public const int MaxKindLength = 40;
    public const int MaxPageLength = 100;
    public const int MaxTraceLength = 8000;

    private AppError()
    {
    }

    public Guid Id { get; private set; }

    /// <summary>The same for the same error of the same app version.</summary>
    public string Fingerprint { get; private set; } = string.Empty;

    public AppPlatform Platform { get; private set; }

    /// <summary>The number in the store, needed to read the trace.</summary>
    public int Build { get; private set; }

    /// <summary>What kind of error, for example <c>type_error</c>.</summary>
    public string Kind { get; private set; } = string.Empty;

    /// <summary>The page it happened on first, with names in place of IDs: <c>/search/listing/:id</c>.</summary>
    public string Page { get; private set; } = string.Empty;

    public string Trace { get; private set; } = string.Empty;

    public long Count { get; private set; }

    public DateTimeOffset FirstSeen { get; private set; }

    public DateTimeOffset LastSeen { get; private set; }

    /// <exception cref="AdminDomainException"><c>app_error.invalid</c>: something other than an error report.</exception>
    public static AppError See(Guid id, AppPlatform platform, int build, string? kind, string? page, string? trace, DateTimeOffset now)
    {
        var lines = (trace ?? string.Empty).ReplaceLineEndings("\n").Trim('\n');
        if (build < 1
            || kind is not { Length: <= MaxKindLength } || !KindPattern().IsMatch(kind)
            || page is not { Length: <= MaxPageLength } || !PagePattern().IsMatch(page)
            || lines.Length is 0 or > MaxTraceLength || !lines.Split('\n').All(line => LinePattern().IsMatch(line)))
        {
            throw new AdminDomainException("app_error.invalid", "This is not an error report of the app.");
        }

        var key = string.Create(CultureInfo.InvariantCulture, $"{platform}\n{build}\n{kind}\n{lines}");
        return new AppError
        {
            Id = id,
            Fingerprint = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key))),
            Platform = platform,
            Build = build,
            Kind = kind,
            Page = page,
            Trace = lines,
            Count = 1,
            FirstSeen = now,
            LastSeen = now,
        };
    }

    [GeneratedRegex(@"^[a-z_]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex KindPattern();

    [GeneratedRegex(@"^/[A-Za-z:/-]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex PagePattern();

    /// <summary>The lines of a Dart stack trace: as addresses (release builds) or with names, and the two kinds of lines around them.</summary>
    [GeneratedRegex(
        """
        ^(?:\#\d{1,4}\ abs\ [0-9a-f]{1,16}(?:\ virt\ [0-9a-f]{1,16})?\ _kDart[A-Za-z]{1,40}\+0x[0-9a-f]{1,16}
        |\#\d{1,4}\ {1,10}[A-Za-z0-9_$.<>,&=\ -]{1,200}\ \((?:package|dart):[A-Za-z0-9_./-]{1,200}(?::\d{1,9}){0,2}\)
        |build_id:\ '[0-9a-f]{1,64}'
        |os:\ [a-z]{1,20}\ arch:\ [a-z0-9]{1,20}\ comp:\ [a-z]{1,5}\ sim:\ [a-z]{1,5}
        |(?:\*\*\*\ ?){1,20}
        |<asynchronous\ suspension>)\z
        """, RegexOptions.CultureInvariant | RegexOptions.IgnorePatternWhitespace | RegexOptions.NonBacktracking)]
    private static partial Regex LinePattern();
}
