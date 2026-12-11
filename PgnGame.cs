using System.Globalization;

namespace VafraChessDB;

internal sealed record PgnTag(int Ordinal, string Name, string Value);

internal sealed record PgnGame(int Ordinal, string RawPgn, IReadOnlyList<PgnTag> Tags)
{
    public bool UsedEncodingFallback { get; init; }

    public string? White => Get("White");
    public string? Black => Get("Black");
    public string? Event => Get("Event");

    public (string? Surname, string? Name) WhitePlayer =>
        NameNormalizer.SplitPlayerName(White);

    public (string? Surname, string? Name) BlackPlayer =>
        NameNormalizer.SplitPlayerName(Black);

    public string? EventNormalized => NameNormalizer.Normalize(Event);

    public int? Year
    {
        get
        {
            var date = Get("Date");

            if (date is null || date.Length < 4)
                return null;

            if (!int.TryParse(date.AsSpan(0, 4), NumberStyles.None,
                CultureInfo.InvariantCulture, out var year))
                return null;

            return year is >= 1 and <= 9999 ? year : null;
        }
    }

    public string? Get(string name) =>
        Tags.FirstOrDefault(t => t.Name.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;
}
