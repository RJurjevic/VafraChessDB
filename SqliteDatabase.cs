using Microsoft.Data.Sqlite;

namespace VafraChessDB;

internal sealed class SqliteDatabase : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly bool _readOnly;

    public const int SchemaVersion = DatabaseSchema.SchemaVersion;

    public SqliteDatabase(string path, bool readOnly = false)
    {
        _readOnly = readOnly;

        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path.GetFullPath(path),
            Mode = readOnly
                ? SqliteOpenMode.ReadOnly
                : SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
            DefaultTimeout = 30
        };

        _connection = new SqliteConnection(
            connectionString.ToString());

        try
        {
            _connection.Open();
        }
        catch
        {
            _connection.Dispose();
            throw;
        }
    }

    public void Initialize()
    {
        if (_readOnly)
            throw new InvalidOperationException(
                "Cannot initialize a read-only database.");

        if (Count("PRAGMA user_version;") != 0 ||
            Count("PRAGMA application_id;") != 0 ||
            Count("""
                SELECT COUNT(*)
                FROM sqlite_master
                WHERE name NOT LIKE 'sqlite_%';
                """) != 0)
        {
            throw new InvalidOperationException(
                "Database initialization requires an empty SQLite database.");
        }

        Execute("PRAGMA journal_mode=DELETE;");
        Execute("PRAGMA synchronous=NORMAL;");
        Execute("PRAGMA cache_size=-65536;");

        using var transaction = BeginTransaction();

        Execute(DatabaseSchema.CreateTables, transaction);

        Execute(
            $"PRAGMA application_id={DatabaseSchema.ApplicationId};",
            transaction);

        Execute(
            $"PRAGMA user_version={DatabaseSchema.SchemaVersion};",
            transaction);

        transaction.Commit();
    }

    public void RequireSchema()
    {
        var applicationId = Count("PRAGMA application_id;");
        var schemaVersion = Count("PRAGMA user_version;");

        if (applicationId != DatabaseSchema.ApplicationId)
            throw new InvalidOperationException(
                "The database is not a VafraChessDB database.");

        if (schemaVersion != DatabaseSchema.SchemaVersion)
            throw new InvalidOperationException(
                $"Unsupported VafraChessDB schema version: {schemaVersion}.");
    }

    public SqliteTransaction BeginTransaction() =>
        _connection.BeginTransaction();

    public SqliteCommand CreateCommand(
        string sql,
        SqliteTransaction? transaction = null)
    {
        var command = _connection.CreateCommand();

        command.CommandText = sql;
        command.Transaction = transaction;

        return command;
    }

    public void Execute(
        string sql,
        SqliteTransaction? transaction = null)
    {
        using var command = CreateCommand(sql, transaction);

        command.ExecuteNonQuery();
    }

    public long Count(
        string sql,
        SqliteTransaction? transaction = null)
    {
        using var command = CreateCommand(sql, transaction);

        return Convert.ToInt64(command.ExecuteScalar());
    }

    public void EnsureIndexes()
    {
        using var transaction = BeginTransaction();

        Execute(DatabaseSchema.CreateIndexes, transaction);

        transaction.Commit();

        Execute("ANALYZE;");
    }

    public void VerifyIntegrity(long expectedGameCount)
    {
        RequireSchema();

        using var command = CreateCommand(
            "PRAGMA integrity_check;");

        using (var reader = command.ExecuteReader())
        {
            if (!reader.Read() ||
                !string.Equals(
                    reader.GetString(0),
                    "ok",
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "SQLite integrity check failed.");
            }

            if (reader.Read())
                throw new InvalidOperationException(
                    "SQLite integrity check returned additional errors.");
        }

        var actualGameCount = Count(
            "SELECT COUNT(*) FROM Games;");

        if (actualGameCount != expectedGameCount)
        {
            throw new InvalidOperationException(
                $"Game count mismatch: expected {expectedGameCount:N0}, " +
                $"found {actualGameCount:N0}.");
        }
    }

    public ImportWriter CreateWriter(
        SqliteTransaction transaction) =>
        new(this, transaction);

    public void Dispose() => _connection.Dispose();

    internal sealed class ImportWriter : IDisposable
    {
        private readonly SqliteCommand _command;

        internal ImportWriter(
            SqliteDatabase database,
            SqliteTransaction transaction)
        {
            _command = database.CreateCommand(
                DatabaseSchema.InsertGame,
                transaction);

            try
            {
                _command.Parameters.Add("$White", SqliteType.Text);
                _command.Parameters.Add("$WhiteSurname", SqliteType.Text);
                _command.Parameters.Add("$WhiteName", SqliteType.Text);

                _command.Parameters.Add("$Black", SqliteType.Text);
                _command.Parameters.Add("$BlackSurname", SqliteType.Text);
                _command.Parameters.Add("$BlackName", SqliteType.Text);

                _command.Parameters.Add("$Year", SqliteType.Integer);

                _command.Parameters.Add("$Event", SqliteType.Text);
                _command.Parameters.Add("$EventNormalized", SqliteType.Text);

                _command.Parameters.Add("$PGN", SqliteType.Text);

                _command.Prepare();
            }
            catch
            {
                _command.Dispose();
                throw;
            }
        }

        public void InsertGame(PgnGame game)
        {
            var white = game.White;
            var black = game.Black;
            var eventName = game.Event;

            var whitePlayer = NameNormalizer.SplitPlayerName(white);
            var blackPlayer = NameNormalizer.SplitPlayerName(black);

            SetValue("$White", white);
            SetValue("$WhiteSurname", whitePlayer.Surname);
            SetValue("$WhiteName", whitePlayer.Name);

            SetValue("$Black", black);
            SetValue("$BlackSurname", blackPlayer.Surname);
            SetValue("$BlackName", blackPlayer.Name);

            SetValue("$Year", game.Year);

            SetValue("$Event", eventName);
            SetValue("$EventNormalized",
                NameNormalizer.Normalize(eventName));

            SetValue("$PGN", game.RawPgn);

            _command.ExecuteNonQuery();
        }

        private void SetValue(string parameter, object? value) =>
            _command.Parameters[parameter].Value =
                value ?? DBNull.Value;

        public void Dispose() => _command.Dispose();
    }
}
