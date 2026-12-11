using System.Text;

namespace VafraChessDB;

internal static class SelfTest
{
    public static int Run()
    {
        TestNameNormalization();
        TestPgnEncoding();
        TestPgnParser();

        var root = Path.Combine(
            Path.GetTempPath(),
            "VafraChessDB-selftest-" + Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(root);

        try
        {
            TestDatabase(root);

            Console.WriteLine(
                "Self-test passed: name normalization, character encoding, " +
                "PGN parsing, database creation, metadata preservation, " +
                "search, PGN export and overwrite protection.");

            return 0;
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static void TestDatabase(string root)
    {
        var source = Path.Combine(root, "Test.pgn");
        var databasePath = Path.Combine(root, "Test.db");
        var exportPath = Path.Combine(root, "Export.pgn");
        var emptySource = Path.Combine(root, "Empty.pgn");
        var replacementSource = Path.Combine(root, "Replacement.pgn");

        const string first =
            "[Event \"Zürich Open\"]\r\n" +
            "[White \"Carlsen, Magnus\"]\r\n" +
            "[Black \"Nakamura, Hikaru\"]\r\n" +
            "[Date \"2025.01.01\"]\r\n" +
            "[Result \"1-0\"]\r\n\r\n" +
            "1. e4 e5 {café} (1... c5) 1-0\r\n\r\n";

        const string second =
            "[Event \"London\"]\n" +
            "[White \"Kazarian, Anna-Maja\"]\n" +
            "[Black \"Carlsen, Magnus\"]\n" +
            "[Date \"2026.??.??\"]\n" +
            "[Result \"*\"]\n\n" +
            "1. d4 Nf6 *\n\n";

        const string third =
            "[Event \"Zürich Open\"]\n" +
            "[White \"Jurjević, Robert\"]\n" +
            "[Black \"Kazarian, Anna-Maja\"]\n" +
            "[Date \"????.??.??\"]\n" +
            "[Result \"*\"]\n\n" +
            "1. e4 *\n";

        File.WriteAllText(
            source,
            first + second + third,
            new UTF8Encoding(false));

        var importResult = Importer.Import(
            source, databasePath, overwrite: false);

        Assert(File.Exists(databasePath),
            "database creation");

        Assert(importResult.Contains("Games: 3\n",
            StringComparison.Ordinal),
            "import game count");

        Assert(importResult.Contains(
            "Windows-1252 fallback games: 0",
            StringComparison.Ordinal),
            "import encoding fallback count");

        using (var database = new SqliteDatabase(
            databasePath, readOnly: true))
        {
            database.RequireSchema();

            Assert(database.Count(
                "PRAGMA application_id;") ==
                DatabaseSchema.ApplicationId,
                "database application ID");

            Assert(database.Count(
                "PRAGMA user_version;") ==
                DatabaseSchema.SchemaVersion,
                "database schema version");

            Assert(database.Count(
                """
            SELECT COUNT(*)
            FROM sqlite_master
            WHERE type = 'table'
              AND name NOT LIKE 'sqlite_%';
            """) == 1,
                "single-table database schema");

            Assert(database.Count(
                "SELECT COUNT(*) FROM pragma_table_info('Games');") == 11,
                "Games table column count");

            Assert(database.Count(
                "SELECT COUNT(*) FROM pragma_index_list('Games');") == 4,
                "Games table index count");

            Assert(database.Count(
                "SELECT COUNT(*) FROM Games;") == 3,
                "database game count");

            Assert(database.Count(
                """
            SELECT COUNT(*)
            FROM Games
            WHERE GameId = 1
              AND White = 'Carlsen, Magnus'
              AND WhiteSurname = 'carlsen'
              AND WhiteName = 'magnus'
              AND Black = 'Nakamura, Hikaru'
              AND BlackSurname = 'nakamura'
              AND BlackName = 'hikaru'
              AND Year = 2025
              AND Event = 'Zürich Open'
              AND EventNormalized = 'zürich open';
            """) == 1,
                "original and normalized metadata");

            Assert(database.Count(
                """
            SELECT COUNT(*)
            FROM Games
            WHERE GameId = 3
              AND WhiteSurname = 'jurjević'
              AND Year IS NULL;
            """) == 1,
                "accented surname and nullable year");

            using var command = database.CreateCommand(
                "SELECT PGN FROM Games ORDER BY GameId;");

            using var reader = command.ExecuteReader();

            Assert(reader.Read() && reader.GetString(0) == first,
                "first stored PGN");

            Assert(reader.Read() && reader.GetString(0) == second,
                "second stored PGN");

            Assert(reader.Read() && reader.GetString(0) == third,
                "third stored PGN");

            Assert(!reader.Read(),
                "no additional stored games");
        }

        Console.WriteLine("Database creation and metadata tests passed.");

        var info = DatabaseInfo.Read(databasePath);

        Assert(info.Contains("Games: 3\n",
            StringComparison.Ordinal),
            "database information game count");

        Assert(info.Contains("Schema version: 2\n",
            StringComparison.Ordinal),
            "database information schema version");

        var result = Searcher.Search(
            databasePath,
            new SearchCriteria { Surname = "  CARLSEN  " });

        Assert(result.Contains("Matching games: 2\n",
            StringComparison.Ordinal),
            "general surname search");

        result = Searcher.Search(
            databasePath,
            new SearchCriteria
            {
                WhiteSurname = "Carlsen",
                WhiteName = "Magnus",
                BlackSurname = "Nakamura",
                BlackName = "Hikaru",
                Year = 2025
            });

        Assert(result.Contains("Matching games: 1\n",
            StringComparison.Ordinal),
            "combined player and year search");

        result = Searcher.Search(
            databasePath,
            new SearchCriteria { Event = "  ZÜRICH OPEN  " });

        Assert(result.Contains("Matching games: 2\n",
            StringComparison.Ordinal),
            "normalized event search");

        result = Searcher.Search(
            databasePath,
            new SearchCriteria { Surname = "Jurjević" });

        Assert(result.Contains("Matching games: 1\n",
            StringComparison.Ordinal),
            "accented surname search");

        result = Searcher.Search(
            databasePath,
            new SearchCriteria { Surname = "Jurjevic" });

        Assert(result.Contains("Matching games: 0\n",
            StringComparison.Ordinal),
            "accent-sensitive exact search");

        result = Searcher.Search(
            databasePath,
            new SearchCriteria { Surname = "Carls" });

        Assert(result.Contains("Matching games: 0\n",
            StringComparison.Ordinal),
            "no partial surname matching");

        result = Searcher.Search(
            databasePath,
            new SearchCriteria { Surname = "' OR 1=1 --" });

        Assert(result.Contains("Matching games: 0\n",
            StringComparison.Ordinal),
            "parameterized search");

        Console.WriteLine("Database information and search tests passed.");

        result = Searcher.Search(
            databasePath,
            new SearchCriteria { Surname = "Carlsen" },
            exportPath);

        Assert(File.Exists(exportPath),
            "PGN export creation");

        Assert(result.Contains("Matching games: 2\n",
            StringComparison.Ordinal),
            "PGN export game count");

        var exportedText = File.ReadAllText(
            exportPath, Encoding.UTF8);

        Assert(exportedText == first + "\n" + second + "\n",
            "PGN export text and order");

        using (var stream = File.OpenRead(exportPath))
        {
            var exportedGames = PgnParser.ReadGames(stream).ToArray();

            Assert(exportedGames.Length == 2,
                "exported PGN parsing");

            Assert(exportedGames[0].White == "Carlsen, Magnus",
                "first exported game");

            Assert(exportedGames[1].Black == "Carlsen, Magnus",
                "second exported game");
        }

        var rejected = false;

        try
        {
            Searcher.Search(
                databasePath,
                new SearchCriteria { Surname = "Carlsen" },
                exportPath);
        }
        catch (InvalidOperationException)
        {
            rejected = true;
        }

        Assert(rejected,
            "existing PGN output protection");

        Assert(File.ReadAllText(exportPath, Encoding.UTF8) == exportedText,
            "existing PGN output preservation");

        Console.WriteLine("PGN export tests passed.");

        var originalDatabase = File.ReadAllBytes(databasePath);

        rejected = false;

        try
        {
            Importer.Import(source, databasePath, overwrite: false);
        }
        catch (InvalidOperationException)
        {
            rejected = true;
        }

        Assert(rejected,
            "existing database overwrite protection");

        Assert(File.ReadAllBytes(databasePath)
            .SequenceEqual(originalDatabase),
            "existing database byte preservation");

        File.WriteAllText(
            emptySource, string.Empty, new UTF8Encoding(false));

        rejected = false;

        try
        {
            Importer.Import(emptySource, databasePath, overwrite: true);
        }
        catch (InvalidOperationException)
        {
            rejected = true;
        }

        Assert(rejected,
            "empty replacement import rejection");

        Assert(File.ReadAllBytes(databasePath)
            .SequenceEqual(originalDatabase),
            "failed replacement database preservation");

        File.WriteAllText(
            replacementSource, third, new UTF8Encoding(false));

        string[] sidecarSuffixes = ["-journal", "-wal", "-shm"];

        foreach (var suffix in sidecarSuffixes)
        {
            var sidecarPath = databasePath + suffix;

            byte[] sidecarContents = [0x12, 0x34, 0x56, 0x78];

            File.WriteAllBytes(sidecarPath, sidecarContents);

            try
            {
                rejected = false;

                try
                {
                    Importer.Import(
                        replacementSource,
                        databasePath,
                        overwrite: true);
                }
                catch (InvalidOperationException ex)
                {
                    rejected = ex.Message.StartsWith(
                        "Destination database sidecar file exists:",
                        StringComparison.Ordinal);
                }

                Assert(rejected,
                    $"destination {suffix} protection");

                Assert(File.ReadAllBytes(databasePath)
                    .SequenceEqual(originalDatabase),
                    $"database preservation with {suffix}");

                Assert(File.Exists(sidecarPath),
                    $"destination {suffix} file preservation");

                Assert(File.ReadAllBytes(sidecarPath)
                    .SequenceEqual(sidecarContents),
                    $"destination {suffix} content preservation");
            }
            finally
            {
                File.Delete(sidecarPath);
            }
        }

        Console.WriteLine("Database sidecar protection tests passed.");

        Importer.Import(
            replacementSource, databasePath, overwrite: true);

        using (var database = new SqliteDatabase(
            databasePath, readOnly: true))
        {
            database.RequireSchema();

            Assert(database.Count(
                "SELECT COUNT(*) FROM Games;") == 1,
                "successful database replacement");

            Assert(database.Count(
                """
            SELECT COUNT(*)
            FROM Games
            WHERE GameId = 1
              AND WhiteSurname = 'jurjević';
            """) == 1,
                "replacement metadata and local game ID");
        }

        Assert(!Directory.EnumerateFiles(root)
            .Any(path => Path.GetFileName(path).Contains(
                ".tmp.", StringComparison.Ordinal)),
            "temporary file cleanup");

        Console.WriteLine("Database overwrite protection tests passed.");
    }

    private static void TestNameNormalization()
    {
        Assert(NameNormalizer.Normalize(null) is null,
            "null normalization");

        Assert(NameNormalizer.Normalize("   ") is null,
            "empty normalization");

        Assert(NameNormalizer.Normalize("  Zürich Open  ") == "zürich open",
            "event normalization");

        Assert(NameNormalizer.SplitPlayerName("Carlsen, Magnus") == ("carlsen", "magnus"),
            "conventional player name");

        Assert(NameNormalizer.SplitPlayerName(" Bird , Henry Edward ") == ("bird", "henry edward"),
            "multiple given names");

        Assert(NameNormalizer.SplitPlayerName("Kazarian, Anna-Maja") == ("kazarian", "anna-maja"),
            "hyphenated given name");

        Assert(NameNormalizer.SplitPlayerName("Jurjević, Robert") == ("jurjević", "robert"),
            "accented surname");

        Assert(NameNormalizer.SplitPlayerName("Kasparov") == ("kasparov", null),
            "surname-only player");

        Assert(NameNormalizer.SplitPlayerName("Magnus Carlsen") == ("magnus carlsen", null),
            "no speculative surname extraction");

        Assert(NameNormalizer.SplitPlayerName("Carlsen,") == ("carlsen", null),
            "missing given name");

        Assert(NameNormalizer.SplitPlayerName(null) == (null, null),
            "missing player");

        Console.WriteLine("Name normalization tests passed.");
    }

    private static void TestPgnEncoding()
    {
        const string original = "Jurjević, Robert";

        var utf8 = Encoding.UTF8.GetBytes(original);
        var decoded = PgnEncoding.Decode(utf8, out var usedFallback);

        Assert(decoded == original && !usedFallback,
            "strict UTF-8 decoding");

        byte[] legacy = [0x63, 0x61, 0x66, 0xE9];

        decoded = PgnEncoding.Decode(legacy, out usedFallback);

        Assert(decoded == "café" && usedFallback,
            "Windows-1252 fallback");

        decoded = PgnEncoding.Decode(Array.Empty<byte>(), out usedFallback);

        Assert(decoded == string.Empty && !usedFallback,
            "empty input decoding");

        Console.WriteLine("PGN encoding tests passed.");
    }

    private static void TestPgnParser()
    {
        const string first =
            "[Event \"Zürich Open\"]\r\n" +
            "[White \"Carlsen, Magnus\"]\r\n" +
            "[Black \"Kazarian, Anna-Maja\"]\r\n" +
            "[Date \"2026.??.??\"]\r\n" +
            "[Result \"1-0\"]\r\n\r\n" +
            "1. e4 {Multiline comment\r\n" +
            "[Event \"Not a new game\"]\r\n" +
            "End of comment} e5\r\n" +
            "(1... c5 (1... e6))\r\n" +
            "2. Nf3 -- 1-0\r\n\r\n";

        const string second =
            "[Event \"London\"]\n" +
            "[White \"Bird, Henry Edward\"]\n" +
            "[Black \"Anderssen, Adolf\"]\n" +
            "[Date \"1851.??.??\"]\n" +
            "[Result \"*\"]\n\n" +
            "1. d4 *\n";

        var utf8 = new UTF8Encoding(true);

        using var stream = new MemoryStream();

        stream.Write(utf8.GetPreamble());
        stream.Write(utf8.GetBytes(first));
        stream.Write(utf8.GetBytes(second));

        stream.Position = 0;

        var games = PgnParser.ReadGames(stream).ToArray();

        Assert(games.Length == 2,
            "PGN game boundaries");

        Assert(games[0].Ordinal == 1 && games[1].Ordinal == 2,
            "sequential game ordinals");

        Assert(games[0].RawPgn == first && games[1].RawPgn == second,
            "complete PGN text preservation");

        Assert(games[0].Tags.Count == 5,
            "ignore tag-like text inside comments");

        Assert(games[0].WhitePlayer == ("carlsen", "magnus"),
            "parsed White metadata");

        Assert(games[0].BlackPlayer == ("kazarian", "anna-maja"),
            "parsed Black metadata");

        Assert(games[0].EventNormalized == "zürich open",
            "parsed event normalization");

        Assert(games[0].Year == 2026 && games[1].Year == 1851,
            "partial PGN date extraction");

        Assert(games.All(game => !game.UsedEncodingFallback),
            "valid UTF-8 games");

        using var legacyStream = new MemoryStream();

        legacyStream.Write(Encoding.ASCII.GetBytes(
            "[Event \"Legacy\"]\n[White \"M"));

        legacyStream.WriteByte(0xFC);

        legacyStream.Write(Encoding.ASCII.GetBytes(
            "ller, Hans\"]\n[Date \"????.??.??\"]\n\n1. e4 *\n"));

        legacyStream.Position = 0;

        var legacyGame = PgnParser.ReadGames(legacyStream).Single();

        Assert(legacyGame.UsedEncodingFallback,
            "game-level encoding fallback");

        Assert(legacyGame.White == "Müller, Hans",
            "legacy player name preservation");

        Assert(legacyGame.WhitePlayer == ("müller", "hans"),
            "legacy player name normalization");

        Assert(legacyGame.Year is null,
            "unknown game year");

        Console.WriteLine("PGN parser tests passed.");
    }

    private static void Assert(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException("Self-test failed: " + name);
    }
}
