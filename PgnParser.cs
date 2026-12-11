using System.Text;
using System.Text.RegularExpressions;

namespace VafraChessDB;

internal static class PgnParser
{
    private static readonly Regex TagRegex = new(
        "^\\s*\\[(?<name>[^\\s\\]]+)\\s+\"(?<value>(?:\\\\.|[^\"])*)\"\\s*\\]\\s*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static IEnumerable<PgnGame> ReadGames(Stream source)
    {
        using var reader = new RawLineReader(source);
        var current = new StringBuilder();
        var pendingBlank = new StringBuilder();
        var tags = new List<PgnTag>();
        var hasMovetext = false;
        var ordinal = 0;
        string? line;

        while ((line = reader.ReadLine()) is not null)
        {
            var parseLine = line.StartsWith('\uFEFF') ? line[1..] : line;
            var content = parseLine.TrimEnd('\r', '\n');
            var isBlank = string.IsNullOrWhiteSpace(content);
            var match = isBlank ? Match.Empty : TagRegex.Match(content);
            var isTag = match.Success;

            if (isTag && current.Length > 0 && hasMovetext)
            {
                current.Append(pendingBlank);
                yield return Build(++ordinal, current, tags);
                current.Clear();
                pendingBlank.Clear();
                tags.Clear();
                hasMovetext = false;
            }

            if (isBlank)
            {
                if (current.Length > 0)
                    pendingBlank.Append(line);
                continue;
            }

            if (pendingBlank.Length > 0)
            {
                current.Append(pendingBlank);
                pendingBlank.Clear();
            }

            current.Append(line);
            if (isTag)
            {
                var value = UnescapeTag(match.Groups["value"].Value);
                tags.Add(new PgnTag(tags.Count, match.Groups["name"].Value, value));
            }
            else
            {
                hasMovetext = true;
            }
        }

        if (current.Length > 0)
        {
            current.Append(pendingBlank);
            yield return Build(++ordinal, current, tags);
        }
    }

    private static PgnGame Build(int ordinal, StringBuilder raw, IReadOnlyList<PgnTag> tags) =>
        new(ordinal, raw.ToString(), tags.ToArray());

    private static string UnescapeTag(string value) =>
        Regex.Replace(value, "\\\\([\\\\\"])", "$1", RegexOptions.CultureInvariant);
}
