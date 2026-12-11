using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace VafraChessDB;

internal static class Program
{
    private const int SchemaVersion = 1;

    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 1 && args[0] == "--sqlite-test")
            {
                using var connection = new SqliteConnection("Data Source=:memory:");
                connection.Open();

                using var command = connection.CreateCommand();
                command.CommandText = "SELECT sqlite_version();";

                Console.WriteLine($"SQLite version: {command.ExecuteScalar()}");

                command.CommandText = "CREATE TABLE Test (Id INTEGER PRIMARY KEY, Value TEXT NOT NULL);";
                command.ExecuteNonQuery();

                command.CommandText = "INSERT INTO Test (Value) VALUES ($value);";
                command.Parameters.AddWithValue("$value", "VafraChessDB");
                command.ExecuteNonQuery();

                command.Parameters.Clear();
                command.CommandText = "SELECT Value FROM Test WHERE Id = 1;";

                if (!string.Equals(command.ExecuteScalar() as string, "VafraChessDB", StringComparison.Ordinal))
                    throw new InvalidOperationException("SQLite runtime test failed.");

                Console.WriteLine("Microsoft.Data.Sqlite runtime test passed.");
                return 0;
            }

            if (args.Length == 1 && args[0] == "--self-test")
                return SelfTest.Run();

            if (args.Length == 0 || args[0] is "help" or "--help" or "-h")
            {
                PrintUsage();
                return args.Length == 0 ? 2 : 0;
            }

            switch (args[0].ToLowerInvariant())
            {
                case "import":
                    if (args.Length is < 3 or > 4 || (args.Length == 4 && args[3] != "--replace-source"))
                        throw new ArgumentException("Use: import <input.pgn[.zst]> <database.db> [--replace-source]");
                    if (args[1].EndsWith(".zst", StringComparison.OrdinalIgnoreCase))
                        throw new NotSupportedException("Direct .zst import is not available in v1.0.0. Decompress with the bundled zstd.exe and import the resulting .pgn.");
                    var imported = Importer.Import(args[1], args[2], args.Length == 4);
                    Console.WriteLine(imported);
                    return 0;

                case "info":
                    if (args.Length != 2)
                        throw new ArgumentException("Use: info <database.db>");
                    Console.WriteLine(DatabaseInfo.Read(args[1]));
                    return 0;

                default:
                    throw new ArgumentException($"Unknown command '{args[0]}'. Use 'help' to see commands.");
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 1;
        }
    }

    private static void PrintUsage()
    {
        Console.WriteLine("VafraChessDB 1.0.0 — streaming PGN archive for SQLite");
        Console.WriteLine();
        Console.WriteLine("  import <input.pgn> <database.db> [--replace-source]");
        Console.WriteLine("  info <database.db>");
        Console.WriteLine("  --self-test");
        Console.WriteLine();
        Console.WriteLine("Imports preserve each complete game's PGN text and all tag pairs.");
        Console.WriteLine("Repeated imports of an unchanged source are skipped. A changed source needs --replace-source.");
    }
}

internal sealed record PgnTag(int Ordinal, string Name, string Value);

internal sealed record PgnGame(int Ordinal, string RawPgn, IReadOnlyList<PgnTag> Tags)
{
    public string? Get(string name) => Tags.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;
}

internal static class PgnParser
{
    private static readonly Regex TagRegex = new(
        "^\\s*\\[(?<name>[^\\s\\]]+)\\s+\"(?<value>(?:\\\\.|[^\"])*)\"\\s*\\]\\s*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static IEnumerable<PgnGame> ReadGames(Stream source)
    {
        using var reader = new RawLineReader(source);
        var current = new StringBuilder();
        var pendingBlank = new StringBuilder();
        var tags = new List<PgnTag>();
        var hasMovetext = false;
        var ordinal = 0;
        string? line;

        while ((line = reader.ReadLine()) is not null)
        {
            var parseLine = line.StartsWith('\uFEFF') ? line[1..] : line;
            var content = parseLine.TrimEnd('\r', '\n');
            var isBlank = string.IsNullOrWhiteSpace(content);
            var match = isBlank ? Match.Empty : TagRegex.Match(content);
            var isTag = match.Success;

            if (isTag && current.Length > 0 && hasMovetext)
            {
                current.Append(pendingBlank);
                yield return Build(++ordinal, current, tags);
                current.Clear();
                pendingBlank.Clear();
                tags.Clear();
                hasMovetext = false;
            }

            if (isBlank)
            {
                if (current.Length > 0)
                    pendingBlank.Append(line);
                continue;
            }

            if (pendingBlank.Length > 0)
            {
                current.Append(pendingBlank);
                pendingBlank.Clear();
            }

            current.Append(line);
            if (isTag)
            {
                var value = UnescapeTag(match.Groups["value"].Value);
                tags.Add(new PgnTag(tags.Count, match.Groups["name"].Value, value));
            }
            else
            {
                hasMovetext = true;
            }
        }

        if (current.Length > 0)
        {
            current.Append(pendingBlank);
            yield return Build(++ordinal, current, tags);
        }
    }

    private static PgnGame Build(int ordinal, StringBuilder raw, IReadOnlyList<PgnTag> tags) =>
        new(ordinal, raw.ToString(), tags.ToArray());

    private static string UnescapeTag(string value) =>
        Regex.Replace(value, "\\\\([\\\\\"])", "$1", RegexOptions.CultureInvariant);
}

/// <summary>Reads PGN lines while retaining the source's original CR/LF bytes after UTF-8 decoding.</summary>
internal sealed class RawLineReader : IDisposable
{
    private readonly Stream _stream;
    private readonly byte[] _buffer = new byte[1 << 20];
    private readonly MemoryStream _line = new(4096);
    private int _position;
    private int _length;
    private bool _firstLine = true;

    public RawLineReader(Stream stream) => _stream = stream;

    public string? ReadLine()
    {
        _line.SetLength(0);
        var received = false;
        while (true)
        {
            if (_position == _length)
            {
                _length = _stream.Read(_buffer, 0, _buffer.Length);
                _position = 0;
                if (_length == 0) break;
            }

            var newline = Array.IndexOf(_buffer, (byte)'\n', _position, _length - _position);
            var count = newline < 0 ? _length - _position : newline - _position + 1;
            _line.Write(_buffer, _position, count);
            _position += count;
            received = true;
            if (newline >= 0) break;
        }

        if (!received) return null;
        var bytes = _line.GetBuffer();
        var offset = 0;
        var countBytes = checked((int)_line.Length);
        if (_firstLine)
        {
            _firstLine = false;
            if (countBytes >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                offset = 3;
        }
        return Encoding.UTF8.GetString(bytes, offset, countBytes - offset);
    }

    public void Dispose() => _line.Dispose();
}

internal sealed class HashingStream : Stream
{
    private readonly Stream _inner;
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private bool _finished;

    public HashingStream(Stream inner) => _inner = inner;
    public string FinishHash()
    {
        if (_finished) throw new InvalidOperationException("Hash already finalized.");
        _finished = true;
        return Convert.ToHexString(_hash.GetHashAndReset());
    }
    public override int Read(byte[] buffer, int offset, int count)
    {
        var read = _inner.Read(buffer, offset, count);
        if (read > 0) _hash.AppendData(buffer, offset, read);
        return read;
    }
    public override int Read(Span<byte> buffer)
    {
        var read = _inner.Read(buffer);
        if (read > 0) _hash.AppendData(buffer[..read]);
        return read;
    }
    public override bool CanRead => _inner.CanRead;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    protected override void Dispose(bool disposing)
    {
        if (disposing) _hash.Dispose();
        base.Dispose(disposing);
    }
}

internal static class Importer
{
    public static string Import(string sourcePath, string databasePath, bool replaceSource)
    {
        var source = Path.GetFullPath(sourcePath);
        var databaseFile = Path.GetFullPath(databasePath);
        if (!File.Exists(source)) throw new FileNotFoundException("PGN input was not found.", source);
        if (string.Equals(source, databaseFile, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The database path cannot also be the PGN input path.");
        Directory.CreateDirectory(Path.GetDirectoryName(databaseFile)!);

        var fileInfo = new FileInfo(source);
        var db = new SqliteDatabase(databaseFile);
        db.Initialize();

        var existing = db.GetSource(source);
        if (existing is not null && existing.Size == fileInfo.Length && existing.LastWriteUtc == fileInfo.LastWriteTimeUtc &&
            string.Equals(existing.Sha256, ComputeSha256(source), StringComparison.OrdinalIgnoreCase))
            return $"Skipped unchanged source: {source}";
        if (existing is not null && !replaceSource)
            throw new InvalidOperationException("This source path was imported before but has changed. Re-import explicitly with --replace-source.");

        db.Execute("BEGIN IMMEDIATE;");
        try
        {
            if (existing is not null)
                db.DeleteSource(existing.Id);

            var sourceId = db.InsertSource(source, fileInfo.Length, fileInfo.LastWriteTimeUtc);
            long gameCount = 0;
            long tagCount = 0;
            var started = DateTime.UtcNow;
            using var file = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan);
            using var hashing = new HashingStream(file);
            using var writer = db.CreateWriter(sourceId);

            foreach (var game in PgnParser.ReadGames(hashing))
            {
                writer.InsertGame(game);
                gameCount++;
                tagCount += game.Tags.Count;
                if (gameCount % 100_000 == 0)
                    Console.Error.WriteLine($"Imported {gameCount:N0} games...");
            }

            var hash = hashing.FinishHash();
            var duplicate = db.FindDifferentSourceHash(hash, sourceId);
            if (duplicate is not null)
                throw new DuplicateSourceException($"The same PGN content is already stored from '{duplicate}'. Import cancelled; existing data was preserved.");
            db.CompleteSource(sourceId, hash, gameCount, tagCount, DateTime.UtcNow);
            db.EnsureIndexes();
            db.Execute("COMMIT;");
            return string.Format(CultureInfo.InvariantCulture,
                "Imported {0:N0} games and {1:N0} tags from {2} in {3:N1}s.\nSHA-256: {4}",
                gameCount, tagCount, source, (DateTime.UtcNow - started).TotalSeconds, hash);
        }
        catch
        {
            try { db.Execute("ROLLBACK;"); } catch { }
            throw;
        }
        finally
        {
            db.Dispose();
        }
    }

    private static string ComputeSha256(string path)
    {
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan);
        return Convert.ToHexString(SHA256.HashData(input));
    }
}

internal sealed class DuplicateSourceException(string message) : Exception(message);

internal sealed record SourceRecord(long Id, long Size, DateTime LastWriteUtc, string? Sha256);

internal static class DatabaseInfo
{
    public static string Read(string path)
    {
        var db = new SqliteDatabase(Path.GetFullPath(path), readOnly: true);
        try
        {
            db.RequireSchema();
            var sources = db.Count("SELECT COUNT(*) FROM ImportSources;");
            var games = db.Count("SELECT COUNT(*) FROM Games;");
            var tags = db.Count("SELECT COUNT(*) FROM GameTags;");
            var size = new FileInfo(path).Length;
            return $"VafraChessDB schema {SqliteDatabase.SchemaVersion}\nSources: {sources:N0}\nGames: {games:N0}\nTags: {tags:N0}\nFile size: {size:N0} bytes";
        }
        finally { db.Dispose(); }
    }
}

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
