# ♞ VafraChessDB

**A lightweight, high-performance SQLite chess database utility written in C# and .NET 10.**

VafraChessDB is designed for importing PGN exports from large chess databases, rapidly searching millions of games by player, year and event, and exporting matching games to PGN for use in chess applications such as ChessBase and Fritz.

## 🎯 Motivation

The project originated from a practical problem: finding games of individual chess players in very large commercial chess databases and retrieving specific games referenced in chess books.

Searching a database containing millions of games using conventional chess database software can sometimes be surprisingly time-consuming.

VafraChessDB approaches this problem by importing PGN games into an indexed SQLite database, allowing subsequent searches to be performed in milliseconds rather than minutes.

The aim is not to replace comprehensive chess database applications, but to provide a fast, lightweight complementary tool for game retrieval, opening preparation, opponent preparation and chess research.

## ✨ Features

- Import millions of chess games from PGN files into SQLite.
- Support PGN exports from ChessBase databases.
- Search by surname, given name or full player name, irrespective of colour.
- Search separately for White and Black players.
- Combine player, year and event search criteria.
- Count matching games without generating an output file.
- Export matching games to PGN.
- Preserve original game metadata, moves, comments, annotations and variations.
- Case-insensitive searches through text normalization.
- Preserve accents, hyphens and other meaningful name characters.
- Stream large PGN files without loading the entire database into memory.
- Automatically construct database indexes after importing games.
- Verify database integrity before publishing a completed import.
- Protect original PGN files and unrelated databases against accidental overwrites.
- Provide built-in regression tests and SQLite runtime diagnostics.

## ⚡ Performance

VafraChessDB has been tested on real-world ChessBase databases containing more than twelve million games.

### Database import benchmarks

| Measurement | Database2024 | Big Database 2027 |
|---|---:|---:|
| Games | 1,002,475 | 12,603,309 |
| Original PGN size | 1.052 GB | 8.509 GB |
| SQLite database size | 1.475 GB | 12.569 GB |
| Total import time | 48.862 seconds | 454.461 seconds |
| Average import rate | 20,516 games/s | 27,732 games/s |
| Windows-1252 encoding fallbacks | 5 | 0 |
| Database integrity verification | Passed | Passed |

The complete Big Database 2027 import took approximately **7 minutes and 34 seconds**, including game insertion, index creation, SQLite query planner statistics, database integrity verification and publication of the completed database.

The final reported cumulative game insertion rate was approximately 43,500 games per second.

### Search benchmarks

The following measurements were obtained using the imported Big Database 2027 database containing 12,603,309 games.

| Search criteria | Matching games | Elapsed time |
|---|---:|---:|
| Kazarian | 1,667 | 42 ms |
| Carlsen | 9,180 | 48 ms |
| Kazarian, Anna Maja | 1,422 | 44 ms |
| Kazarian, Anna Maja — 2026 | 89 | 42 ms |
| Carlsen, Magnus | 8,541 | 49 ms |
| White: Carlsen, Black: Nakamura | 228 | 74 ms |
| White: Nakamura, Black: Carlsen | 217 | 78 ms |
| White: Kortschnoj, Black: Spassky — 1948 | 1 | 43 ms |
| All games from 2026 | 418,415 | 54 ms |
| Given name only: Anna Maja | 1,422 | 10.058 seconds |

### PGN export benchmarks

| Search criteria | Exported games | Search and export time |
|---|---:|---:|
| Carlsen — Database2024 | 5,155 | 232 ms |
| Kazarian — Big Database 2027 | 1,667 | 66 ms |
| Kazarian, Anna Maja — Big Database 2027 | 1,422 | 64 ms |
| Kortschnoj vs Spassky, 1948 — Big Database 2027 | 1 | 48 ms |

The exported PGN files were independently verified using `cbtool`, with no reported unplayable moves or unreadable texts. Selected exported games were also successfully opened in Fritz 20.

These are measured results from the development machine running Windows. Performance will vary depending on hardware, storage, operating system caching, database contents and search criteria.

These measurements are not intended as a controlled comparative benchmark against other chess database applications.

## 🚀 Getting started

Precompiled Windows executable distributions, when available, can be obtained from the [GitHub Releases](https://github.com/RJurjevic/VafraChessDB/releases) page.

Alternatively, VafraChessDB can be compiled directly from its source code.

### Build from source

Requirements:

- .NET 10 SDK
- Microsoft.Data.Sqlite
- Git
- Visual Studio or another suitable .NET development environment (optional)

Clone the repository:

```bash
git clone https://github.com/RJurjevic/VafraChessDB.git
cd VafraChessDB
```

Restore the required NuGet packages:

```bash
dotnet restore VafraChessDB.csproj
```

Build the application:

```bash
dotnet build VafraChessDB.csproj -c Release
```

The application can also be built using the supplied Visual Studio solution:

`VafraChessDB.sln`

## 📚 Preparing a chess database

VafraChessDB uses PGN as its input and output interchange format.

The general workflow is:

```text
ChessBase database
        |
        v
     PGN export
        |
        v
  VafraChessDB import
        |
        v
 Indexed SQLite database
        |
        v
    Player search
        |
        v
     PGN export
        |
        v
 ChessBase / Fritz / other PGN-compatible applications
```

PGN files can be exported using ChessBase or Fritz, or generated using compatible third-party conversion tools.

VafraChessDB does not directly read the proprietary ChessBase binary database formats.

Compressed PGN files must be decompressed before importing.

No commercial chess database or proprietary game collection is included with this repository.

## 🖥️ Command-line usage

Display help:

```bash
VafraChessDB --help
```

Display the application version:

```bash
VafraChessDB --version
```

### Import a PGN database

```bash
VafraChessDB import Big2027.pgn Big2027.db
```

During import, VafraChessDB:

1. Reads the source PGN file sequentially.
2. Extracts searchable player and event metadata.
3. Preserves the original PGN game text.
4. Inserts games into a temporary SQLite database.
5. Creates the database indexes.
6. Generates SQLite query planner statistics.
7. Verifies database integrity and game count.
8. Publishes the completed database.

Progress is reported every 100,000 games.

An existing database is not overwritten unless explicitly requested:

```bash
VafraChessDB import Big2027.pgn Big2027.db --overwrite
```

Replacement is permitted only when the existing destination is recognised as a compatible VafraChessDB database.

### Display database information

```bash
VafraChessDB info Big2027.db
```

Example output:

```text
VafraChessDB database information
Database: Big2027.db
Schema version: 2
SQLite version: 3.54.0
Games: 12,603,309
Database size: 12,568,776,704 bytes
```

The actual output includes the full database path.

## 🔍 Searching for chess games

### Search options

| Option | Description |
|---|---|
| `--surname <surname>` | Either White or Black player surname |
| `--name <name>` | Either White or Black player given name |
| `--white-surname <surname>` | White player surname |
| `--white-name <name>` | White player given name |
| `--black-surname <surname>` | Black player surname |
| `--black-name <name>` | Black player given name |
| `--year <year>` | Game year |
| `--event <event>` | Event name |
| `--out <output.pgn>` | Export matching games to PGN |

At least one search criterion must be supplied.

Without `--out`, the application reports the matching game count.

### Search by surname

Find all games involving a player with the surname Carlsen, regardless of colour:

```bash
VafraChessDB search Big2027.db --surname "Carlsen"
```

### Search by full player name

Find all games played by Magnus Carlsen:

```bash
VafraChessDB search Big2027.db --surname "Carlsen" --name "Magnus"
```

Find all games played by Anna Maja Kazarian:

```bash
VafraChessDB search Big2027.db --surname "Kazarian" --name "Anna Maja"
```

When `--surname` and `--name` are supplied together, both must match the same player.

For example, a game between Henrik Carlsen and another player named Magnus will not match a search for Magnus Carlsen.

A game matching both White and Black is returned only once.

### Search by player colour

Find games in which Magnus Carlsen played White:

```bash
VafraChessDB search Big2027.db --white-surname "Carlsen" --white-name "Magnus"
```

### Search for games between two players

```bash
VafraChessDB search Big2027.db --white-surname "Carlsen" --white-name "Magnus" --black-surname "Nakamura" --black-name "Hikaru"
```

Reverse the White and Black criteria to search for games played with the opposite colours.

### Search by year

Find all games played in 2026:

```bash
VafraChessDB search Big2027.db --year 2026
```

Find Anna Maja Kazarian's games from 2026:

```bash
VafraChessDB search Big2027.db --surname "Kazarian" --name "Anna Maja" --year 2026
```

### Search by event

```bash
VafraChessDB search Big2027.db --event "London"
```

Event names must match the stored PGN event metadata after normalization.

### Combine search criteria

Player names, colours, year and event can be combined to locate specific games, including games referenced in chess books.

```bash
VafraChessDB search Big2027.db --white-surname "Carlsen" --black-surname "Nakamura" --year 2026 --event "London"
```

All supplied criteria must be satisfied.

## 📤 Export matching games

Export all games played by Magnus Carlsen:

```bash
VafraChessDB search Big2027.db --surname "Carlsen" --name "Magnus" --out MagnusCarlsen.pgn
```

Export all games played by Anna Maja Kazarian:

```bash
VafraChessDB search Big2027.db --surname "Kazarian" --name "Anna Maja" --out AnnaMajaKazarian.pgn
```

Example benchmark output:

```text
Search completed successfully.
Database: Big2027.db
Matching games: 1,422
Elapsed time: 0.064 seconds
PGN output: AnnaMajaKazarian.pgn
PGN size: 1,074,764 bytes
```

The actual output includes full file paths.

Exported games can be opened in Fritz, ChessBase or other compatible chess applications.

Games are exported in their original import order.

Existing PGN output files are never intentionally overwritten.

## 🔤 Name matching and normalization

VafraChessDB recognises the conventional PGN player-name format:

```text
Surname, Given Name
```

Examples:

```text
Carlsen, Magnus
Kasparov, Garry
Kazarian, Anna Maja
Bird, Henry Edward
Jurjević, Robert
```

Searchable metadata is normalized by:

- Removing leading and trailing whitespace.
- Converting text to lowercase using invariant culture.

Searches require an exact normalized match.

Accents, hyphens and internal spaces are preserved.

For example:

| Stored name | Search value | Match |
|---|---|---|
| Carlsen | CARLSEN | Yes |
| Magnus | ` magnus ` | Yes |
| Jurjević | Jurjevic | No |
| Anna Maja | Anna-Maja | No |
| Carlsen | Carls | No |

Names without a comma are treated as surname-only values rather than applying speculative name-splitting rules.

This approach provides predictable searching without silently merging different player identities.

## 🗄️ Database architecture

VafraChessDB uses SQLite through Microsoft.Data.Sqlite.

The database contains a single main table named `Games`.

| Column | SQLite type | Description |
|---|---|---|
| GameId | INTEGER | Unique local game identifier and primary key |
| White | TEXT | Original White player name |
| WhiteSurname | TEXT | Normalized White surname |
| WhiteName | TEXT | Normalized White given name |
| Black | TEXT | Original Black player name |
| BlackSurname | TEXT | Normalized Black surname |
| BlackName | TEXT | Normalized Black given name |
| Year | INTEGER | Game year |
| Event | TEXT | Original event name |
| EventNormalized | TEXT | Normalized event name |
| PGN | TEXT | Complete decoded PGN game text |

The following database indexes support efficient searching:

```sql
CREATE INDEX IX_Games_White
ON Games (WhiteSurname, WhiteName, Year);

CREATE INDEX IX_Games_Black
ON Games (BlackSurname, BlackName, Year);

CREATE INDEX IX_Games_Year
ON Games (Year);

CREATE INDEX IX_Games_Event
ON Games (EventNormalized, Year);
```

The indexes are constructed after bulk game insertion to improve import performance.

SQLite query planner statistics are generated using `ANALYZE`.

All search values are passed through parameterized SQL queries.

Search and database information operations use read-only database connections.

## 📖 PGN preservation and character encoding

VafraChessDB extracts only the metadata required for searching while retaining the complete decoded PGN game text.

This includes:

- PGN tags.
- Player names and ratings.
- Dates and tournament information.
- Chess moves.
- Comments and annotations.
- Variations.
- FEN and setup information.
- Null moves where present.

The application does not interpret or independently validate the legality of chess moves during import.

UTF-8 input is supported with or without a byte-order mark. Both Windows and Unix line endings are supported.

If a game cannot be decoded as valid UTF-8, Windows-1252 decoding is attempted for that game. The number of encoding fallbacks is reported after import.

Original source PGN files are not modified.

PGN exports use UTF-8 without a byte-order mark and may contain additional game-separating line breaks. Consequently, exported files are not guaranteed to be byte-for-byte copies of their source files.

## 🛡️ File safety

Protecting original chess databases is a fundamental design principle of VafraChessDB.

The application implements the following safeguards:

- Source PGN files are opened for reading only.
- Import sources must have a `.pgn` extension.
- SQLite database destinations must have a `.db` extension.
- PGN export destinations must have a `.pgn` extension.
- File extension comparisons are case-insensitive.
- Existing database files require explicit `--overwrite` permission.
- Unrelated files and incompatible SQLite databases cannot be intentionally replaced through the import command.
- Existing PGN files are not overwritten during export.
- Database imports are completed and verified in temporary files before publication.
- Failed imports preserve existing destination databases under normal operating conditions.
- Database replacement is refused when associated SQLite journal, WAL or shared-memory files are detected.
- Temporary files are cleaned up following successful or failed operations where possible.

These safeguards are covered by synthetic regression tests, including byte-for-byte preservation checks.

They are intended to prevent ordinary accidental overwrites and are not a substitute for backups or protection against concurrent external filesystem changes.

## 🧪 Testing

VafraChessDB includes built-in diagnostic and regression-test functionality.

Verify the SQLite runtime:

```bash
VafraChessDB --sqlite-test
```

Run the complete regression-test suite:

```bash
VafraChessDB --self-test
```

The regression tests cover:

- Name normalization.
- Character encoding.
- PGN parsing and game boundaries.
- Database creation.
- Metadata and PGN preservation.
- Indexed searches.
- Full-player matching across both colours.
- Prevention of cross-player false matches.
- Combined search criteria.
- Parameterized SQL.
- PGN export and ordering.
- Duplicate prevention when both players match.
- Database replacement safeguards.
- Original file preservation.
- SQLite sidecar protection.
- Temporary file cleanup.

Both Debug and Release configurations have been successfully built and tested.

Large-scale validation has been performed using Database2024 and Big Database 2027.

## ⚠️ Current limitations

- VafraChessDB is a command-line application.
- ChessBase proprietary binary databases must first be converted or exported to PGN.
- Compressed PGN files must be decompressed before import.
- Searches use exact normalized metadata rather than fuzzy or partial matching.
- Alternate player spellings are not automatically merged.
- Games are not deduplicated against one another during import.
- Position, move-sequence and opening searches are not currently supported.
- The PGN parser is designed for conventional line-oriented database exports and is not a complete validator for every possible PGN syntax variation.
- Chess move legality is not independently validated during import.
- Windows-1252 fallback cannot reliably reconstruct all possible legacy or mixed character encodings.
- Given-name-only searches can be considerably slower than surname or full-player searches because there are no dedicated given-name indexes.

The existing indexes deliberately prioritize surname and full-player searches, which are the principal intended use cases.

## 🛠️ Technology

- C#
- .NET 10
- Microsoft.Data.Sqlite
- SQLite
- Visual Studio
- Git and GitHub

VafraChessDB does not require an external database server or an Entity Framework dependency.

## 📜 License

VafraChessDB is released under the [MIT License](LICENSE).

Copyright © 2026 Robert Jurjevic.

## 🙏 Acknowledgements

VafraChessDB was designed and developed by Robert Jurjevic in collaboration with OpenAI ChatGPT, including assistance with architecture, implementation, testing, performance analysis and documentation.

Thanks to the developers and maintainers of SQLite, Microsoft.Data.Sqlite and the .NET ecosystem.

The open-source [oschess-cb-bridge](https://github.com/asavis/oschess-cb-bridge) project was used independently during ChessBase database conversion and PGN verification experiments.

VafraChessDB is an independent project and is not affiliated with or endorsed by ChessBase.

Part of the Vafra chess software family.

---

♞ *Less time searching. More time studying chess.*