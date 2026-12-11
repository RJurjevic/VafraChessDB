using System.Globalization;
using System.Security.Cryptography;

namespace VafraChessDB;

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
