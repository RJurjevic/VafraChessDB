using System.Diagnostics;
using System.Globalization;

namespace VafraChessDB;

internal static class Importer
{
    private const int ProgressInterval = 100_000;

    public static string Import(
        string sourcePath,
        string databasePath,
        bool overwrite)
    {
        var source = FilePathValidator.RequirePgnPath(sourcePath);
        var destination = FilePathValidator.RequireDatabasePath(databasePath);

        if (!File.Exists(source))
            throw new FileNotFoundException(
                "PGN input was not found.", source);

        if (string.Equals(source, destination,
            StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "The database path cannot also be the PGN input path.");
        }

        EnsureDestinationCanBeReplaced(destination, overwrite);

        Directory.CreateDirectory(
            Path.GetDirectoryName(destination)!);

        var temporaryDatabase =
            destination + "." + Guid.NewGuid().ToString("N") + ".tmp.db";

        long gameCount = 0;
        long encodingFallbackCount = 0;

        var stopwatch = Stopwatch.StartNew();

        try
        {
            Console.Error.WriteLine($"Source: {source}");
            Console.Error.WriteLine($"Destination: {destination}");
            Console.Error.WriteLine("Creating temporary database...");

            using (var database = new SqliteDatabase(temporaryDatabase))
            {
                database.Initialize();

                Console.Error.WriteLine("Importing PGN games...");

                using (var file = new FileStream(
                    source,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read,
                    1 << 20,
                    FileOptions.SequentialScan))
                {
                    using var transaction = database.BeginTransaction();

                    using (var writer = database.CreateWriter(transaction))
                    {
                        foreach (var game in PgnParser.ReadGames(file))
                        {
                            writer.InsertGame(game);

                            gameCount++;

                            if (game.UsedEncodingFallback)
                                encodingFallbackCount++;

                            if (gameCount % ProgressInterval == 0)
                            {
                                var seconds = stopwatch.Elapsed.TotalSeconds;
                                var rate = seconds > 0
                                    ? gameCount / seconds
                                    : 0;

                                Console.Error.WriteLine(
                                    $"Imported {gameCount:N0} games " +
                                    $"({rate:N0} games/s)...");
                            }
                        }
                    }

                    if (gameCount == 0)
                    {
                        throw new InvalidOperationException(
                            "No PGN games were found in the input file.");
                    }

                    transaction.Commit();
                }

                Console.Error.WriteLine(
                    $"Game insertion completed: {gameCount:N0} games.");

                Console.Error.WriteLine("Creating database indexes...");

                database.EnsureIndexes();

                Console.Error.WriteLine("Verifying database integrity...");

                database.VerifyIntegrity(gameCount);
            }

            Console.Error.WriteLine("Publishing completed database...");

            EnsureDestinationCanBeReplaced(destination, overwrite);

            File.Move(
                temporaryDatabase,
                destination,
                overwrite);

            stopwatch.Stop();

            var databaseSize = new FileInfo(destination).Length;

            return string.Format(
                CultureInfo.InvariantCulture,
                "Import completed successfully.\n" +
                "Database: {0}\n" +
                "Games: {1:N0}\n" +
                "Windows-1252 fallback games: {2:N0}\n" +
                "Database size: {3:N0} bytes\n" +
                "Elapsed time: {4:F3} seconds\n" +
                "Average import rate: {5:N0} games/s",
                destination,
                gameCount,
                encodingFallbackCount,
                databaseSize,
                stopwatch.Elapsed.TotalSeconds,
                gameCount / Math.Max(
                    stopwatch.Elapsed.TotalSeconds, 0.001));
        }
        finally
        {
            DeleteTemporaryFile(temporaryDatabase);
            DeleteTemporaryFile(temporaryDatabase + "-journal");
            DeleteTemporaryFile(temporaryDatabase + "-wal");
            DeleteTemporaryFile(temporaryDatabase + "-shm");
        }
    }

    private static void EnsureDestinationCanBeReplaced(
        string destination,
        bool overwrite)
    {
        EnsureNoDestinationSidecars(destination);

        if (!File.Exists(destination))
            return;

        if (!overwrite)
        {
            throw new InvalidOperationException(
                "The destination database already exists. " +
                "Use --overwrite to replace it.");
        }

        try
        {
            using var database = new SqliteDatabase(
                destination, readOnly: true);

            database.RequireSchema();

            using var command = database.CreateCommand(
                "SELECT GameId, White, WhiteSurname, WhiteName, " +
                "Black, BlackSurname, BlackName, Year, Event, " +
                "EventNormalized, PGN FROM Games LIMIT 0;");

            using var reader = command.ExecuteReader();
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                "Refusing to overwrite a file that is not a recognized " +
                $"VafraChessDB database: {destination}",
                ex);
        }
    }

    private static void EnsureNoDestinationSidecars(string destination)
    {
        string[] suffixes = ["-journal", "-wal", "-shm"];

        foreach (var suffix in suffixes)
        {
            var sidecar = destination + suffix;

            if (File.Exists(sidecar))
            {
                throw new InvalidOperationException(
                    $"Destination database sidecar file exists: {sidecar}. " +
                    "Close applications using the destination database " +
                    "and resolve the sidecar file before retrying.");
            }
        }
    }

    private static void DeleteTemporaryFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(
                $"Warning: Could not remove temporary file '{path}': " +
                ex.Message);
        }
    }
}
