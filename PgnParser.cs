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
        using var current = new MemoryStream(4096);

        var hasMovetext = false;
        var inComment = false;
        var variationDepth = 0;
        var ordinal = 0;

        ReadOnlyMemory<byte>? line;

        while ((line = reader.ReadLineBytes()).HasValue)
        {
            var bytes = line.Value;
            var content = Encoding.Latin1.GetString(bytes.Span)
                .TrimEnd('\r', '\n');

            var isBlank = string.IsNullOrWhiteSpace(content);
            var isTag = !isBlank &&
                !inComment &&
                variationDepth == 0 &&
                TagRegex.IsMatch(content);

            if (isTag && current.Length > 0 && hasMovetext)
            {
                yield return Build(++ordinal, current);

                current.SetLength(0);
                hasMovetext = false;
                inComment = false;
                variationDepth = 0;
            }

            if (current.Length == 0 && isBlank)
                continue;

            current.Write(bytes.Span);

            if (!isTag && !isBlank && !content.StartsWith('%'))
            {
                hasMovetext = true;

                UpdateMovetextState(
                    content,
                    ref inComment,
                    ref variationDepth);
            }
        }

        if (current.Length > 0)
            yield return Build(++ordinal, current);
    }

    private static PgnGame Build(int ordinal, MemoryStream raw)
    {
        var text = PgnEncoding.Decode(
            raw.GetBuffer().AsSpan(0, checked((int)raw.Length)),
            out var usedFallback);

        var tags = ExtractTags(text);

        return new PgnGame(ordinal, text, tags)
        {
            UsedEncodingFallback = usedFallback
        };
    }

    private static IReadOnlyList<PgnTag> ExtractTags(string text)
    {
        var tags = new List<PgnTag>();

        using var reader = new StringReader(text);

        string? line;

        while ((line = reader.ReadLine()) is not null)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;

            if (line.StartsWith('%'))
                continue;

            var match = TagRegex.Match(line);

            if (!match.Success)
                break;

            var name = match.Groups["name"].Value;
            var value = UnescapeTag(match.Groups["value"].Value);

            tags.Add(new PgnTag(tags.Count, name, value));
        }

        return tags;
    }

    private static void UpdateMovetextState(
        string line,
        ref bool inComment,
        ref int variationDepth)
    {
        foreach (var character in line)
        {
            if (inComment)
            {
                if (character == '}')
                    inComment = false;

                continue;
            }

            switch (character)
            {
                case '{':
                    inComment = true;
                    break;

                case ';':
                    return;

                case '(':
                    variationDepth++;
                    break;

                case ')':
                    if (variationDepth > 0)
                        variationDepth--;

                    break;
            }
        }
    }

    private static string UnescapeTag(string value) =>
        Regex.Replace(value, "\\\\([\\\\\"])", "$1",
            RegexOptions.CultureInvariant);
}
