using System.Text;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace ShweEain.BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// Enums are stored as snake_case text with a CHECK constraint (DATABASE_DESIGN.md §1), for example
/// <c>PriceBasis.PerPerson</c> ↔ <c>per_person</c>. The same text is used in datasets, events and API responses.
/// (The Location module keeps its own earlier copy of this helper.)
/// </summary>
public static class EnumText
{
    public static string ToText<TEnum>(TEnum value)
        where TEnum : struct, Enum => ToSnake(value.ToString());

    public static bool TryParse<TEnum>(string? text, out TEnum value)
        where TEnum : struct, Enum
    {
        foreach (var candidate in Enum.GetValues<TEnum>())
        {
            if (string.Equals(ToText(candidate), text?.Trim(), StringComparison.Ordinal))
            {
                value = candidate;
                return true;
            }
        }

        value = default;
        return false;
    }

    public static ValueConverter<TEnum, string> Converter<TEnum>()
        where TEnum : struct, Enum =>
        new(v => ToText(v), s => Parse<TEnum>(s));

    /// <summary>A CHECK constraint body allowing exactly the enum's values.</summary>
    public static string CheckSql<TEnum>(string column)
        where TEnum : struct, Enum =>
        $"{column} IN ({string.Join(", ", Enum.GetValues<TEnum>().Select(v => $"'{ToText(v)}'"))})";

    private static TEnum Parse<TEnum>(string text)
        where TEnum : struct, Enum =>
        TryParse<TEnum>(text, out var value) ? value : throw new InvalidOperationException($"Unknown {typeof(TEnum).Name} value in database.");

    private static string ToSnake(string name)
    {
        var builder = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            var c = name[i];
            if (char.IsUpper(c) && i > 0)
            {
                builder.Append('_');
            }

            builder.Append(char.ToLowerInvariant(c));
        }

        return builder.ToString();
    }
}
