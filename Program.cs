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
