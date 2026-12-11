namespace VafraChessDB;

internal static class FilePathValidator
{
    public static string RequirePgnPath(string path)
    {
        return RequireExtension(path, ".pgn", "PGN");
    }

    public static string RequireDatabasePath(string path)
    {
        return RequireExtension(path, ".db", "SQLite database");
    }

    private static string RequireExtension(
        string path,
        string extension,
        string description)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new ArgumentException(
                $"{description} path cannot be empty.");
        }

        var fullPath = Path.GetFullPath(path);

        if (!string.Equals(
            Path.GetExtension(fullPath),
            extension,
            StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                $"{description} path must have a {extension} extension: " +
                fullPath);
        }

        return fullPath;
    }
}
