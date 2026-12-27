namespace ShweEain.BuildingBlocks.Infrastructure.Persistence;

/// <summary>Patterns for LIKE and ILIKE from what people type: % and _ are ordinary characters there.</summary>
public static class LikePattern
{
    public const string Escape = "\\";

    public static string Containing(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return "%" + text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
    }
}
