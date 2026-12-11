using System.Runtime.InteropServices;
using System.Text;

namespace VafraChessDB;

/// <summary>
/// Small SQLite wrapper over Windows' system SQLite library. Keeping the database API in
/// this file makes the importer independent of NuGet restore and avoids a server dependency.
/// </summary>
internal sealed class SqliteDatabase : IDisposable
{
    public const int SchemaVersion = 1;
    private const int OpenReadOnly = 0x00000001;
    private const int OpenReadWrite = 0x00000002;
    private const int OpenCreate = 0x00000004;
    private const int OpenFullMutex = 0x00010000;
    private const int Ok = 0;
    private const int Row = 100;
    private const int Done = 101;
    private const int ApplicationId = 0x56434442; // VCDB
    private IntPtr _handle;

    public SqliteDatabase(string path, bool readOnly = false)
    {
        var flags = (readOnly ? OpenReadOnly : OpenReadWrite | OpenCreate) | OpenFullMutex;
        var result = Native.sqlite3_open_v2(path, out _handle, flags, IntPtr.Zero);
        if (result != Ok)
        {
            var message = ErrorMessage;
            if (_handle != IntPtr.Zero) Native.sqlite3_close_v2(_handle);
            _handle = IntPtr.Zero;
            throw new InvalidOperationException($"Cannot open SQLite database '{path}': {message}");
        }
        Native.sqlite3_busy_timeout(_handle, 30_000);
        if (readOnly) _readOnly = true;
    }

    public void Initialize()
    {
        var version = (int)ScalarInt64("PRAGMA user_version;");
        if (version == SchemaVersion)
        {
            VerifyApplicationId();
            ConfigureWriteConnection();
            return;
        }
        if (version != 0)
            throw new InvalidOperationException($"Database schema {version} is newer or incompatible with this v1.0.0 program.");

        var existingObjects = ScalarInt64("SELECT COUNT(*) FROM sqlite_master WHERE type IN ('table','index','view','trigger') AND name NOT LIKE 'sqlite_%';");
        if (existingObjects != 0)
            throw new InvalidOperationException("The existing SQLite file has schema objects but is not a VafraChessDB database. Refusing to modify it.");

        ConfigureWriteConnection();

        Execute("BEGIN IMMEDIATE;");
        try
        {
            Execute("""
                CREATE TABLE ImportSources (
                    SourceId       INTEGER PRIMARY KEY,
                    SourcePath     TEXT NOT NULL COLLATE NOCASE UNIQUE,
                    Sha256         TEXT UNIQUE,
                    FileSize       INTEGER NOT NULL CHECK(FileSize >= 0),
                    LastWriteUtc   TEXT NOT NULL,
                    ImportedAtUtc  TEXT,
                    GameCount      INTEGER NOT NULL DEFAULT 0 CHECK(GameCount >= 0),
                    TagCount       INTEGER NOT NULL DEFAULT 0 CHECK(TagCount >= 0)
                );

                CREATE TABLE Games (
                    GameId         INTEGER PRIMARY KEY,
                    SourceId       INTEGER NOT NULL REFERENCES ImportSources(SourceId) ON DELETE CASCADE,
                    Ordinal        INTEGER NOT NULL CHECK(Ordinal > 0),
                    Event          TEXT,
                    Site           TEXT,
                    GameDate       TEXT,
                    Round          TEXT,
                    White          TEXT,
                    Black          TEXT,
                    Result         TEXT,
                    ECO            TEXT,
                    Opening        TEXT,
                    RawPgn         TEXT NOT NULL,
                    UNIQUE(SourceId, Ordinal)
                );

                CREATE TABLE GameTags (
                    GameId         INTEGER NOT NULL REFERENCES Games(GameId) ON DELETE CASCADE,
                    TagOrdinal     INTEGER NOT NULL CHECK(TagOrdinal >= 0),
                    TagName        TEXT NOT NULL,
                    TagValue       TEXT NOT NULL,
                    PRIMARY KEY(GameId, TagOrdinal)
                ) WITHOUT ROWID;

                PRAGMA application_id=1447248962;
                PRAGMA user_version=1;
                """);
            Execute("COMMIT;");
        }
        catch
        {
            try { Execute("ROLLBACK;"); } catch { }
            throw;
        }
    }

    private bool _readOnly;

    private void ConfigureWriteConnection()
    {
        if (_readOnly) throw new InvalidOperationException("A read-only database cannot be initialized for import.");
        Execute("PRAGMA foreign_keys=ON;");
        Execute("PRAGMA journal_mode=WAL;");
        Execute("PRAGMA synchronous=NORMAL;");
        Execute("PRAGMA cache_size=-65536;");
    }

    public void RequireSchema()
    {
        var version = (int)ScalarInt64("PRAGMA user_version;");
        if (version != SchemaVersion)
            throw new InvalidOperationException($"Not a supported VafraChessDB database (schema version {version}).");
        VerifyApplicationId();
    }

    public void VerifyApplicationId()
    {
        var actual = ScalarInt64("PRAGMA application_id;");
        if (actual != ApplicationId)
            throw new InvalidOperationException("The SQLite file's application_id does not identify VafraChessDB.");
    }

    public SourceRecord? GetSource(string path)
    {
        using var statement = Prepare("SELECT SourceId, FileSize, LastWriteUtc, Sha256 FROM ImportSources WHERE SourcePath=?1;");
        statement.BindText(1, path);
        if (statement.Step() != Row) return null;
        return new SourceRecord(statement.ColumnInt64(0), statement.ColumnInt64(1), ParseUtc(statement.ColumnText(2)), statement.ColumnNullableText(3));
    }

    public long InsertSource(string path, long size, DateTime lastWriteUtc)
    {
        using var statement = Prepare("INSERT INTO ImportSources(SourcePath, FileSize, LastWriteUtc) VALUES(?1, ?2, ?3);");
        statement.BindText(1, path);
        statement.BindInt64(2, size);
        statement.BindText(3, FormatUtc(lastWriteUtc));
        statement.ExpectDone();
        return ScalarInt64("SELECT last_insert_rowid();");
    }

    public void DeleteSource(long sourceId)
    {
        using var statement = Prepare("DELETE FROM ImportSources WHERE SourceId=?1;");
        statement.BindInt64(1, sourceId);
        statement.ExpectDone();
    }

    public string? FindDifferentSourceHash(string hash, long sourceId)
    {
        using var statement = Prepare("SELECT SourcePath FROM ImportSources WHERE Sha256=?1 AND SourceId<>?2 LIMIT 1;");
        statement.BindText(1, hash);
        statement.BindInt64(2, sourceId);
        return statement.Step() == Row ? statement.ColumnText(0) : null;
    }

    public void CompleteSource(long sourceId, string hash, long gameCount, long tagCount, DateTime importedAtUtc)
    {
        using var statement = Prepare("UPDATE ImportSources SET Sha256=?1, ImportedAtUtc=?2, GameCount=?3, TagCount=?4 WHERE SourceId=?5;");
        statement.BindText(1, hash);
        statement.BindText(2, FormatUtc(importedAtUtc));
        statement.BindInt64(3, gameCount);
        statement.BindInt64(4, tagCount);
        statement.BindInt64(5, sourceId);
        statement.ExpectDone();
    }

    public ImportWriter CreateWriter(long sourceId) => new(this, sourceId);

    public void EnsureIndexes() => Execute("""
        CREATE INDEX IF NOT EXISTS IX_Games_White ON Games(White);
        CREATE INDEX IF NOT EXISTS IX_Games_Black ON Games(Black);
        CREATE INDEX IF NOT EXISTS IX_Games_Date ON Games(GameDate);
        CREATE INDEX IF NOT EXISTS IX_Games_Event ON Games(Event);
        CREATE INDEX IF NOT EXISTS IX_Games_Result ON Games(Result);
        CREATE INDEX IF NOT EXISTS IX_GameTags_NameValue ON GameTags(TagName, TagValue);
        CREATE INDEX IF NOT EXISTS IX_GameTags_Value ON GameTags(TagValue);
        """);

    private void InsertGame(Statement statement, Statement tagStatement, long sourceId, PgnGame game)
    {
        statement.BindInt64(1, sourceId);
        statement.BindInt64(2, game.Ordinal);
        statement.BindNullableText(3, game.Get("Event"));
        statement.BindNullableText(4, game.Get("Site"));
        statement.BindNullableText(5, game.Get("Date"));
        statement.BindNullableText(6, game.Get("Round"));
        statement.BindNullableText(7, game.Get("White"));
        statement.BindNullableText(8, game.Get("Black"));
        statement.BindNullableText(9, game.Get("Result"));
        statement.BindNullableText(10, game.Get("ECO"));
        statement.BindNullableText(11, game.Get("Opening"));
        statement.BindText(12, game.RawPgn);
        statement.ExpectDone();
        var gameId = Native.sqlite3_last_insert_rowid(_handle);
        statement.Reset();

        foreach (var tag in game.Tags)
        {
            tagStatement.BindInt64(1, gameId);
            tagStatement.BindInt64(2, tag.Ordinal);
            tagStatement.BindText(3, tag.Name);
            tagStatement.BindText(4, tag.Value);
            tagStatement.ExpectDone();
            tagStatement.Reset();
        }
    }

    public long Count(string sql) => ScalarInt64(sql);

    public void Execute(string sql)
    {
        Check(Native.sqlite3_exec(_handle, sql, IntPtr.Zero, IntPtr.Zero, out var error), sql, error);
    }

    private long ScalarInt64(string sql)
    {
        using var statement = Prepare(sql);
        if (statement.Step() != Row) throw new InvalidOperationException("SQLite query returned no rows: " + sql);
        return statement.ColumnInt64(0);
    }

    private Statement Prepare(string sql)
    {
        var result = Native.sqlite3_prepare_v2(_handle, sql, -1, out var statement, IntPtr.Zero);
        Check(result, sql, IntPtr.Zero);
        return new Statement(this, statement);
    }

    internal sealed class ImportWriter : IDisposable
    {
        private readonly SqliteDatabase _database;
        private readonly long _sourceId;
        private readonly Statement _gameStatement;
        private readonly Statement _tagStatement;

        internal ImportWriter(SqliteDatabase database, long sourceId)
        {
            _database = database;
            _sourceId = sourceId;
            _gameStatement = database.Prepare("""
                INSERT INTO Games(SourceId, Ordinal, Event, Site, GameDate, Round, White, Black, Result, ECO, Opening, RawPgn)
                VALUES(?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9, ?10, ?11, ?12);
                """);
            _tagStatement = database.Prepare("INSERT INTO GameTags(GameId, TagOrdinal, TagName, TagValue) VALUES(?1, ?2, ?3, ?4);");
        }

        public void InsertGame(PgnGame game) => _database.InsertGame(_gameStatement, _tagStatement, _sourceId, game);
        public void Dispose()
        {
            _tagStatement.Dispose();
            _gameStatement.Dispose();
        }
    }

    private string ErrorMessage => Marshal.PtrToStringUTF8(Native.sqlite3_errmsg(_handle)) ?? "Unknown SQLite error";

    private void Check(int result, string operation, IntPtr errorPointer)
    {
        if (result == Ok) return;
        var detail = errorPointer != IntPtr.Zero ? Marshal.PtrToStringUTF8(errorPointer) : ErrorMessage;
        if (errorPointer != IntPtr.Zero) Native.sqlite3_free(errorPointer);
        throw new InvalidOperationException($"SQLite error {result} while executing '{operation}': {detail}");
    }

    private static string FormatUtc(DateTime value) => value.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture);
    private static DateTime ParseUtc(string value) => DateTime.Parse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind).ToUniversalTime();

    public void Dispose()
    {
        if (_handle == IntPtr.Zero) return;
        var handle = _handle;
        _handle = IntPtr.Zero;
        var result = Native.sqlite3_close_v2(handle);
        if (result != Ok) throw new InvalidOperationException($"Could not close SQLite database: {Marshal.PtrToStringUTF8(Native.sqlite3_errstr(result))}");
    }

    private sealed class Statement : IDisposable
    {
        private readonly SqliteDatabase _database;
        private IntPtr _statement;

        public Statement(SqliteDatabase database, IntPtr statement) => (_database, _statement) = (database, statement);
        public void BindText(int index, string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            var buffer = Marshal.AllocHGlobal(bytes.Length + 1);
            try
            {
                Marshal.Copy(bytes, 0, buffer, bytes.Length);
                Marshal.WriteByte(buffer, bytes.Length, 0);
                _database.Check(Native.sqlite3_bind_text(_statement, index, buffer, bytes.Length, new IntPtr(-1)), "bind text", IntPtr.Zero);
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        public void BindNullableText(int index, string? value)
        {
            if (value is null)
                _database.Check(Native.sqlite3_bind_null(_statement, index), "bind null", IntPtr.Zero);
            else
                BindText(index, value);
        }
        public void BindInt64(int index, long value) => _database.Check(Native.sqlite3_bind_int64(_statement, index, value), "bind integer", IntPtr.Zero);
        public int Step()
        {
            var result = Native.sqlite3_step(_statement);
            if (result is Row or Done) return result;
            _database.Check(result, "execute prepared statement", IntPtr.Zero);
            return result;
        }
        public void ExpectDone()
        {
            if (Step() != Done) throw new InvalidOperationException("SQLite statement unexpectedly returned a result row.");
        }
        public long ColumnInt64(int index) => Native.sqlite3_column_int64(_statement, index);
        public string ColumnText(int index)
        {
            var pointer = Native.sqlite3_column_text(_statement, index);
            var length = Native.sqlite3_column_bytes(_statement, index);
            return pointer == IntPtr.Zero || length == 0 ? string.Empty : Marshal.PtrToStringUTF8(pointer, length);
        }
        public string? ColumnNullableText(int index) => Native.sqlite3_column_type(_statement, index) == 5 ? null : ColumnText(index);
        public void Reset()
        {
            _database.Check(Native.sqlite3_reset(_statement), "reset statement", IntPtr.Zero);
            _database.Check(Native.sqlite3_clear_bindings(_statement), "clear statement bindings", IntPtr.Zero);
        }
        public void Dispose()
        {
            if (_statement == IntPtr.Zero) return;
            var statement = _statement;
            _statement = IntPtr.Zero;
            var result = Native.sqlite3_finalize(statement);
            _database.Check(result, "finalize statement", IntPtr.Zero);
        }
    }

    private static class Native
    {
        private const string Library = "winsqlite3.dll";
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sqlite3_open_v2", CharSet = CharSet.Ansi)]
        internal static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string filename, out IntPtr database, int flags, IntPtr vfs);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int sqlite3_close_v2(IntPtr database);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int sqlite3_busy_timeout(IntPtr database, int milliseconds);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sqlite3_exec", CharSet = CharSet.Ansi)]
        internal static extern int sqlite3_exec(IntPtr database, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, IntPtr callback, IntPtr argument, out IntPtr errorMessage);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl, EntryPoint = "sqlite3_prepare_v2", CharSet = CharSet.Ansi)]
        internal static extern int sqlite3_prepare_v2(IntPtr database, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int byteCount, out IntPtr statement, IntPtr tail);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int sqlite3_bind_text(IntPtr statement, int index, IntPtr value, int byteCount, IntPtr destructor);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int sqlite3_bind_int64(IntPtr statement, int index, long value);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int sqlite3_bind_null(IntPtr statement, int index);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int sqlite3_step(IntPtr statement);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int sqlite3_reset(IntPtr statement);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int sqlite3_clear_bindings(IntPtr statement);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int sqlite3_finalize(IntPtr statement);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern long sqlite3_column_int64(IntPtr statement, int column);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr sqlite3_column_text(IntPtr statement, int column);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int sqlite3_column_bytes(IntPtr statement, int column);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern int sqlite3_column_type(IntPtr statement, int column);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern long sqlite3_last_insert_rowid(IntPtr database);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr sqlite3_errmsg(IntPtr database);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr sqlite3_errstr(int errorCode);
        [DllImport(Library, CallingConvention = CallingConvention.Cdecl)] internal static extern void sqlite3_free(IntPtr memory);
    }
}
