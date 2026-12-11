using System.Text;

namespace VafraChessDB;

internal static class SelfTest
{
    public static int Run()
    {
        TestNameNormalization();
        TestPgnEncoding();
        TestPgnParser();

        var root = Path.Combine(Path.GetTempPath(), "VafraChessDB-selftest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var pgn = Path.Combine(root, "sample.pgn");
            var db = Path.Combine(root, "sample.db");
            const string input = "[Event \"Test \\\"event\\\"\"]\r\n[White \"A. Player\"]\r\n[Black \"B. Player\"]\r\n[Result \"1-0\"]\r\n[Custom \"café\\\\x\"]\r\n\r\n1. e4 {comment} e5 (1... c5) 2. Nf3 -- 1-0\r\n\r\n[Event \"Second\"]\r\n[Result \"*\"]\r\n\r\n1. d4 *\r\n";
            File.WriteAllText(pgn, input, new UTF8Encoding(false));
            var output = Importer.Import(pgn, db, false);
            Assert(output.Contains("Imported 2 games", StringComparison.Ordinal), "expected two games to be imported");
            using (var database = new SqliteDatabase(db, readOnly: true))
            {
                database.RequireSchema();
                Assert(database.Count("SELECT COUNT(*) FROM Games;") == 2, "game count");
                Assert(database.Count("SELECT COUNT(*) FROM GameTags;") == 7, "tag count");
                Assert(database.Count("SELECT COUNT(*) FROM GameTags WHERE TagName='Custom' AND TagValue='café\\x';") == 1, "escaped UTF-8 tag value");
                Assert(database.Count("SELECT COUNT(*) FROM Games WHERE RawPgn LIKE '%(1... c5)%' AND RawPgn LIKE '%--%';") == 1, "raw PGN must preserve variations and null moves");
                Assert(database.Count("SELECT COUNT(*) FROM Games WHERE instr(RawPgn, char(13)||char(10)) > 0;") == 2, "raw PGN must preserve CRLF line endings");
            }
            Assert(Importer.Import(pgn, db, false).StartsWith("Skipped unchanged", StringComparison.Ordinal), "same source must be idempotent");

            var originalTimestamp = File.GetLastWriteTimeUtc(pgn);
            File.WriteAllText(pgn, input.Replace("Test", "Best", StringComparison.Ordinal), new UTF8Encoding(false));
            File.SetLastWriteTimeUtc(pgn, originalTimestamp);
            var sameStatsRefused = false;
            try { Importer.Import(pgn, db, false); } catch (InvalidOperationException) { sameStatsRefused = true; }
            Assert(sameStatsRefused, "SHA-256 must detect a changed source with unchanged size and timestamp");

            File.WriteAllText(pgn, "[Event \"Replacement\"]\n[White \"C\"]\n\n1. c4 *\n", new UTF8Encoding(false));
            var refused = false;
            try { Importer.Import(pgn, db, false); } catch (InvalidOperationException) { refused = true; }
            Assert(refused, "changed source requires explicit replacement");
            Importer.Import(pgn, db, true);
            using (var database = new SqliteDatabase(db, readOnly: true))
            {
                Assert(database.Count("SELECT COUNT(*) FROM Games;") == 1, "replacement must be atomic and replace old games");
                Assert(database.Count("SELECT COUNT(*) FROM Games WHERE Event='Replacement';") == 1, "replacement metadata");
            }

            Console.WriteLine("Self-test passed: name normalization, character encoding, PGN parsing, raw PGN preservation, ordered tags, idempotence, and safe replacement.");
            return 0;
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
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
