using System.Text;

namespace VafraChessDB;

internal static class PgnEncoding
{
    private static readonly Encoding StrictUtf8 =
        new UTF8Encoding(false, true);

    private static readonly Encoding Windows1252 =
        CodePagesEncodingProvider.Instance.GetEncoding(1252)
        ?? throw new InvalidOperationException("Windows-1252 encoding is unavailable.");

    public static string Decode(ReadOnlySpan<byte> bytes, out bool usedFallback)
    {
        try
        {
            var text = StrictUtf8.GetString(bytes);
            usedFallback = false;
            return text;
        }
        catch (DecoderFallbackException)
        {
            var text = Windows1252.GetString(bytes);
            usedFallback = true;
            return text;
        }
    }
}
