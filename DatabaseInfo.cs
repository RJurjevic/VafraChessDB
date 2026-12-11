namespace VafraChessDB;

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
