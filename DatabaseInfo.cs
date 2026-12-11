using System.Globalization;

namespace VafraChessDB;

internal static class DatabaseInfo
{
    public static string Read(string path)
    {
        var databasePath = FilePathValidator.RequireDatabasePath(path);

        if (!File.Exists(databasePath))
            throw new FileNotFoundException(
                "Database was not found.", databasePath);

        using var database = new SqliteDatabase(
            databasePath, readOnly: true);

        database.RequireSchema();

        var gameCount = database.Count(
            "SELECT COUNT(*) FROM Games;");

        using var command = database.CreateCommand(
            "SELECT sqlite_version();");

        var sqliteVersion = command.ExecuteScalar() as string
            ?? "Unknown";

        var databaseSize = new FileInfo(databasePath).Length;

        return string.Format(
            CultureInfo.InvariantCulture,
            "VafraChessDB database information\n" +
            "Database: {0}\n" +
            "Schema version: {1}\n" +
            "SQLite version: {2}\n" +
            "Games: {3:N0}\n" +
            "Database size: {4:N0} bytes",
            databasePath,
            SqliteDatabase.SchemaVersion,
            sqliteVersion,
            gameCount,
            databaseSize);
    }
}
