# VafraChessDB 1.0.0

VafraChessDB is a Windows x64 .NET 10 command-line importer that stores PGN games in one SQLite database file. It streams the input, keeps the original game text, and creates searchable game metadata and tag tables.

## Build

Open `VafraChessDB.csproj` in Visual Studio 2026, or build from a PowerShell prompt:

```powershell
dotnet build .\VafraChessDB.csproj -c Release
```

The current build uses the SQLite library included with Windows (`winsqlite3.dll`), so it needs no NuGet package restore or SQLite server. It targets .NET 10 and Windows x64.

## Import

```powershell
dotnet run --project .\VafraChessDB.csproj -- import "F:\ChessBase\ChessDB\Data\PGN\Database2024.pgn" "F:\ChessBase\ChessDB\Data\SQLite\VafraChess.db"
```

The database file is created when missing. Existing unrelated SQLite databases are rejected. A source is skipped on repeat import only after its size, modification time, and SHA-256 match the saved record. If the source file has changed, import it with the explicit replacement option:

```powershell
dotnet run --project .\VafraChessDB.csproj -- import "F:\ChessBase\ChessDB\Data\PGN\Database2024.pgn" "F:\ChessBase\ChessDB\Data\SQLite\VafraChess.db" --replace-source
```

Replacement is transactional: the old games remain if the new import fails. The importer computes a SHA-256 hash while streaming; if identical content is already stored under another source path, the new import is rolled back. The source file is read only.

For `.zst` files, decompress first with the bundled zstd program, then import the resulting PGN:

```powershell
& "F:\ChessBase\ChessDB\Tools\zstd-v1.6.0-win64\zstd.exe" -d -o "F:\ChessBase\ChessDB\Data\PGN\broadcast.pgn" "F:\ChessBase\ChessDB\Data\PGN\broadcast.pgn.zst"
```

## Inspect

```powershell
dotnet run --project .\VafraChessDB.csproj -- info "F:\ChessBase\ChessDB\Data\SQLite\VafraChess.db"
```

Open the `.db` file directly in DB Browser for SQLite.

## Schema

- `ImportSources`: original path, source size and timestamp, SHA-256, import timestamp, and per-file counts.
- `Games`: source order, common searchable tags (`Event`, `Site`, `Date`, `Round`, `White`, `Black`, `Result`, `ECO`, `Opening`), and complete PGN text for each game.
- `GameTags`: every tag pair in original order, including tag names this version does not know in advance.

Indexes cover common player, event, date, result, and tag searches. The importer does not replay or normalize the moves, so annotations, variations, null moves, setup positions, and unusual movetext remain available in `Games.RawPgn`.

## Test

Run the built-in no-dependency regression checks:

```powershell
dotnet run --project .\VafraChessDB.csproj -- --self-test
```

The self-test exercises multiple games, tag escaping and UTF-8, CRLF retention, comments, variations, null moves, unchanged-source skipping, and explicit atomic replacement.
