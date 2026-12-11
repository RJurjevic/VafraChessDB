using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;

namespace VafraChessDB;

internal static class Searcher
{
    public static string Search(
        string databasePath,
        SearchCriteria criteria,
        string? outputPath = null)
    {
        var path = FilePathValidator.RequireDatabasePath(databasePath);

        if (!File.Exists(path))
            throw new FileNotFoundException(
                "Database was not found.", path);

        if (!criteria.HasCriteria)
            throw new ArgumentException(
                "At least one search criterion must be specified.");

        string? destination = null;

        if (outputPath is not null)
        {
            destination = FilePathValidator.RequirePgnPath(outputPath);

            if (string.Equals(path, destination,
                StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "The output PGN path cannot be the database path.");
            }

            if (File.Exists(destination))
            {
                throw new InvalidOperationException(
                    "The output PGN file already exists.");
            }
        }

        var stopwatch = Stopwatch.StartNew();

        using var database = new SqliteDatabase(
            path, readOnly: true);

        database.RequireSchema();

        using var command = CreateSearchCommand(
            database, criteria, destination is not null);

        long gameCount;

        if (destination is null)
        {
            gameCount = Convert.ToInt64(command.ExecuteScalar());
        }
        else
        {
            gameCount = ExportGames(command, destination);
        }

        stopwatch.Stop();

        var result = string.Format(
            CultureInfo.InvariantCulture,
            "Search completed successfully.\n" +
            "Database: {0}\n" +
            "Matching games: {1:N0}\n" +
            "Elapsed time: {2:F3} seconds",
            path,
            gameCount,
            stopwatch.Elapsed.TotalSeconds);

        if (destination is not null)
        {
            result += string.Format(
                CultureInfo.InvariantCulture,
                "\nPGN output: {0}\n" +
                "PGN size: {1:N0} bytes",
                destination,
                new FileInfo(destination).Length);
        }

        return result;
    }

    private static SqliteCommand CreateSearchCommand(
        SqliteDatabase database,
        SearchCriteria criteria,
        bool exportPgn)
    {
        var conditions = new List<string>();

        var command = database.CreateCommand(string.Empty);

        try
        {
            AddPlayerCondition(command, conditions, criteria);

            AddTextCondition(
                command,
                conditions,
                criteria.WhiteSurname,
                "WhiteSurname = $WhiteSurname",
                "$WhiteSurname");

            AddTextCondition(
                command,
                conditions,
                criteria.WhiteName,
                "WhiteName = $WhiteName",
                "$WhiteName");

            AddTextCondition(
                command,
                conditions,
                criteria.BlackSurname,
                "BlackSurname = $BlackSurname",
                "$BlackSurname");

            AddTextCondition(
                command,
                conditions,
                criteria.BlackName,
                "BlackName = $BlackName",
                "$BlackName");

            if (criteria.Year.HasValue)
            {
                var year = criteria.Year.Value;

                if (year is < 1 or > 9999)
                    throw new ArgumentException(
                        "Search year must be between 1 and 9999.");

                conditions.Add("Year = $Year");

                command.Parameters.Add(
                    "$Year", SqliteType.Integer).Value = year;
            }

            AddTextCondition(
                command,
                conditions,
                criteria.Event,
                "EventNormalized = $Event",
                "$Event");

            if (conditions.Count == 0)
                throw new ArgumentException(
                    "At least one search criterion must be specified.");

            var select = exportPgn
                ? "SELECT PGN FROM Games"
                : "SELECT COUNT(*) FROM Games";

            command.CommandText =
                select +
                " WHERE " +
                string.Join(" AND ", conditions);

            if (exportPgn)
                command.CommandText += " ORDER BY GameId";

            command.CommandText += ";";

            return command;
        }
        catch
        {
            command.Dispose();
            throw;
        }
    }

    private static void AddPlayerCondition(
        SqliteCommand command,
        List<string> conditions,
        SearchCriteria criteria)
    {
        if (criteria.Surname is not null &&
            criteria.Name is not null)
        {
            var surname = NameNormalizer.Normalize(criteria.Surname);
            var name = NameNormalizer.Normalize(criteria.Name);

            if (surname is null)
                throw new ArgumentException(
                    "Search criterion $Surname cannot be empty.");

            if (name is null)
                throw new ArgumentException(
                    "Search criterion $Name cannot be empty.");

            conditions.Add(
                "((WhiteSurname = $Surname AND WhiteName = $Name) OR " +
                "(BlackSurname = $Surname AND BlackName = $Name))");

            command.Parameters.Add(
                "$Surname", SqliteType.Text).Value = surname;

            command.Parameters.Add(
                "$Name", SqliteType.Text).Value = name;
        }
        else
        {
            AddTextCondition(
                command,
                conditions,
                criteria.Surname,
                "(WhiteSurname = $Surname OR BlackSurname = $Surname)",
                "$Surname");

            AddTextCondition(
                command,
                conditions,
                criteria.Name,
                "(WhiteName = $Name OR BlackName = $Name)",
                "$Name");
        }
    }

    private static void AddTextCondition(
        SqliteCommand command,
        List<string> conditions,
        string? value,
        string condition,
        string parameter)
    {
        if (value is null)
            return;

        var normalized = NameNormalizer.Normalize(value);

        if (normalized is null)
            throw new ArgumentException(
                $"Search criterion {parameter} cannot be empty.");

        conditions.Add(condition);

        command.Parameters.Add(
            parameter, SqliteType.Text).Value = normalized;
    }

    private static long ExportGames(
        SqliteCommand command,
        string destination)
    {
        Directory.CreateDirectory(
            Path.GetDirectoryName(destination)!);

        var temporaryPath =
            destination + "." +
            Guid.NewGuid().ToString("N") + ".tmp.pgn";

        long gameCount = 0;

        try
        {
            using (var output = new FileStream(
                temporaryPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                1 << 20,
                FileOptions.SequentialScan))
            using (var writer = new StreamWriter(
                output, new UTF8Encoding(false)))
            using (var reader = command.ExecuteReader())
            {
                while (reader.Read())
                {
                    var pgn = reader.GetString(0);

                    writer.Write(pgn);

                    if (!pgn.EndsWith('\n'))
                        writer.Write('\n');

                    writer.Write('\n');

                    gameCount++;
                }
            }

            File.Move(temporaryPath, destination, false);

            return gameCount;
        }
        finally
        {
            try
            {
                if (File.Exists(temporaryPath))
                    File.Delete(temporaryPath);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(
                    $"Warning: Could not remove temporary file " +
                    $"'{temporaryPath}': {ex.Message}");
            }
        }
    }
}
