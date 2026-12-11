namespace VafraChessDB;

internal static class DatabaseSchema
{
    public const int ApplicationId = 0x56434442; // VCDB
    public const int SchemaVersion = 2;

    public const string CreateTables = """
        CREATE TABLE Games (
            GameId          INTEGER PRIMARY KEY,
            White           TEXT,
            WhiteSurname    TEXT,
            WhiteName       TEXT,
            Black           TEXT,
            BlackSurname    TEXT,
            BlackName       TEXT,
            Year            INTEGER,
            Event           TEXT,
            EventNormalized TEXT,
            PGN             TEXT NOT NULL
        );
        """;

    public const string CreateIndexes = """
        CREATE INDEX IX_Games_White
            ON Games (WhiteSurname, WhiteName, Year);

        CREATE INDEX IX_Games_Black
            ON Games (BlackSurname, BlackName, Year);

        CREATE INDEX IX_Games_Year
            ON Games (Year);

        CREATE INDEX IX_Games_Event
            ON Games (EventNormalized, Year);
        """;

    public const string InsertGame = """
        INSERT INTO Games (
            White,
            WhiteSurname,
            WhiteName,
            Black,
            BlackSurname,
            BlackName,
            Year,
            Event,
            EventNormalized,
            PGN
        )
        VALUES (
            $White,
            $WhiteSurname,
            $WhiteName,
            $Black,
            $BlackSurname,
            $BlackName,
            $Year,
            $Event,
            $EventNormalized,
            $PGN
        );
        """;
}
