namespace VafraChessDB;

internal sealed record PgnTag(int Ordinal, string Name, string Value);

internal sealed record PgnGame(int Ordinal, string RawPgn, IReadOnlyList<PgnTag> Tags)
{
    public string? Get(string name) => Tags.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;
}
