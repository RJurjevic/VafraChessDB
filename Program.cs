using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;

namespace VafraChessDB;

internal static class Program
{
    private const string Version = "1.0.0";

    public static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);

        try
        {
            if (args.Length == 0)
            {
                PrintHelp();
                return 0;
            }

            switch (args[0].ToLowerInvariant())
            {
                case "help":
                case "--help":
                case "-h":
                    RequireArgumentCount(args, 1);
                    PrintHelp();
                    return 0;

                case "version":
                case "--version":
                    RequireArgumentCount(args, 1);
                    Console.WriteLine($"VafraChessDB v{Version}");
                    return 0;

                case "import":
                    return RunImport(args);

                case "info":
                    return RunInfo(args);

                case "search":
                    return RunSearch(args);

                case "--self-test":
                    RequireArgumentCount(args, 1);
                    return SelfTest.Run();

                case "--sqlite-test":
                    RequireArgumentCount(args, 1);
                    return RunSqliteTest();

                default:
                    throw new ArgumentException(
                        $"Unknown command: {args[0]}");
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 1;
        }
    }

    private static int RunImport(string[] args)
    {
        if (args.Length is < 3 or > 4)
        {
            throw new ArgumentException(
                "Usage: VafraChessDB import " +
                "<input.pgn> <database.db> [--overwrite]");
        }

        var overwrite = false;

        if (args.Length == 4)
        {
            if (!args[3].Equals("--overwrite",
                StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException(
                    $"Unknown import option: {args[3]}");
            }

            overwrite = true;
        }

        if (args[1].EndsWith(".zst",
            StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "Compressed PGN files must be decompressed before import.");
        }

        Console.WriteLine(
            Importer.Import(args[1], args[2], overwrite));

        return 0;
    }

    private static int RunInfo(string[] args)
    {
        if (args.Length != 2)
        {
            throw new ArgumentException(
                "Usage: VafraChessDB info <database.db>");
        }

        Console.WriteLine(DatabaseInfo.Read(args[1]));

        return 0;
    }

    private static int RunSearch(string[] args)
    {
        if (args.Length < 4)
        {
            throw new ArgumentException(
                "Usage: VafraChessDB search " +
                "<database.db> <search options>");
        }

        var options = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase);

        for (var i = 2; i < args.Length; i += 2)
        {
            var option = args[i].ToLowerInvariant();

            switch (option)
            {
                case "--surname":
                case "--name":
                case "--white-surname":
                case "--white-name":
                case "--black-surname":
                case "--black-name":
                case "--year":
                case "--event":
                case "--out":
                    break;

                default:
                    throw new ArgumentException(
                        $"Unknown search option: {args[i]}");
            }

            if (i + 1 >= args.Length ||
                args[i + 1].StartsWith("--",
                    StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    $"Missing value for search option: {option}");
            }

            var value = args[i + 1];

            if (string.IsNullOrWhiteSpace(value))
            {
                throw new ArgumentException(
                    $"Empty value for search option: {option}");
            }

            if (!options.TryAdd(option, value))
            {
                throw new ArgumentException(
                    $"Duplicate search option: {option}");
            }
        }

        int? year = null;

        if (options.TryGetValue("--year", out var yearValue))
        {
            if (!int.TryParse(
                yearValue,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var parsedYear) ||
                parsedYear is < 1 or > 9999)
            {
                throw new ArgumentException(
                    "Search year must be between 1 and 9999.");
            }

            year = parsedYear;
        }

        var criteria = new SearchCriteria
        {
            Surname = options.GetValueOrDefault("--surname"),
            Name = options.GetValueOrDefault("--name"),

            WhiteSurname = options.GetValueOrDefault("--white-surname"),
            WhiteName = options.GetValueOrDefault("--white-name"),

            BlackSurname = options.GetValueOrDefault("--black-surname"),
            BlackName = options.GetValueOrDefault("--black-name"),

            Year = year,

            Event = options.GetValueOrDefault("--event")
        };

        if (!criteria.HasCriteria)
        {
            throw new ArgumentException(
                "At least one search criterion must be specified.");
        }

        var outputPath = options.GetValueOrDefault("--out");

        Console.WriteLine(
            Searcher.Search(args[1], criteria, outputPath));

        return 0;
    }

    private static void RequireArgumentCount(
        string[] args, int expectedCount)
    {
        if (args.Length != expectedCount)
        {
            throw new ArgumentException(
                $"Unexpected arguments for command: {args[0]}");
        }
    }

    private static int RunSqliteTest()
    {
        using var connection =
            new SqliteConnection("Data Source=:memory:;Pooling=False");

        connection.Open();

        using var command = connection.CreateCommand();

        command.CommandText = "SELECT sqlite_version();";

        var sqliteVersion = command.ExecuteScalar();

        Console.WriteLine($"SQLite version: {sqliteVersion}");

        command.CommandText = """
            CREATE TABLE Test (
                Id INTEGER PRIMARY KEY,
                Value TEXT NOT NULL
            );
            """;

        command.ExecuteNonQuery();

        command.CommandText =
            "INSERT INTO Test (Value) VALUES ($Value);";

        command.Parameters.AddWithValue(
            "$Value", "VafraChessDB");

        command.ExecuteNonQuery();

        command.Parameters.Clear();

        command.CommandText =
            "SELECT Value FROM Test WHERE Id = 1;";

        var value = command.ExecuteScalar() as string;

        if (value != "VafraChessDB")
        {
            throw new InvalidOperationException(
                "Microsoft.Data.Sqlite runtime test failed.");
        }

        Console.WriteLine(
            "Microsoft.Data.Sqlite runtime test passed.");

        return 0;
    }

    private static void PrintHelp()
    {
        Console.WriteLine($"""
            VafraChessDB v{Version}
            SQLite chess game database utility

            Usage:
              VafraChessDB help
              VafraChessDB version

              VafraChessDB import <input.pgn> <database.db> [--overwrite]
              VafraChessDB info <database.db>
              VafraChessDB search <database.db> <search options>

            Search options:
              --surname <surname>         Either White or Black surname
              --name <name>               Either White or Black given name
              --white-surname <surname>   White player surname
              --white-name <name>         White player given name
              --black-surname <surname>   Black player surname
              --black-name <name>         Black player given name
              --year <year>               Game year
              --event <event>             Event name
              --out <output.pgn>          Export matching games to PGN

            Search rules:
              At least one search criterion is required.
              All supplied criteria are combined using AND.
              --surname and --name match either colour.
              When both are supplied, they must match the same player.
              Text comparisons are case-insensitive through normalization.
              Accents and hyphens are preserved.
              All text comparisons require an exact match.
              Without --out, only the matching game count is reported.
              Existing PGN output files are not overwritten.

            Examples:
              VafraChessDB import Big2027.pgn Big2027.db
              VafraChessDB info Big2027.db
              VafraChessDB search Big2027.db --surname "Carlsen"
              VafraChessDB search Big2027.db --white-surname "Carlsen" --black-surname "Nakamura"
              VafraChessDB search Big2027.db --surname "Kazarian" --out Kazarian.pgn
              VafraChessDB search Big2027.db --surname "Kazarian" --name "Anna Maja" --out AnnaMajaKazarian.pgn

            Diagnostics:
              VafraChessDB --self-test
              VafraChessDB --sqlite-test

            General options:
              --help, -h
              --version
            """);
    }
}
