namespace VafraChessDB;

internal static class NameNormalizer
{
    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        return value.Trim().ToLowerInvariant();
    }

    public static (string? Surname, string? Name) SplitPlayerName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return (null, null);

        var comma = value.IndexOf(',');

        if (comma < 0)
            return (Normalize(value), null);

        return (
            Normalize(value[..comma]),
            Normalize(value[(comma + 1)..])
        );
    }
}
