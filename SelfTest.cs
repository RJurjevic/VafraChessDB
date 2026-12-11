using System.Text;

namespace VafraChessDB;

internal static class SelfTest
{
    public static int Run()
    {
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

            Console.WriteLine("Self-test passed: streaming parse, ordered tags, escaped UTF-8, raw PGN, idempotence, and safe replacement.");
            return 0;
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    private static void Assert(bool condition, string name)
    {
        if (!condition) throw new InvalidOperationException("Self-test failed: " + name);
    }
}
