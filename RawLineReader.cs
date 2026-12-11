using System.Text;

namespace VafraChessDB;

/// <summary>Reads PGN lines while retaining the source's original CR/LF bytes after UTF-8 decoding.</summary>
internal sealed class RawLineReader : IDisposable
{
    private readonly Stream _stream;
    private readonly byte[] _buffer = new byte[1 << 20];
    private readonly MemoryStream _line = new(4096);
    private int _position;
    private int _length;
    private bool _firstLine = true;

    public RawLineReader(Stream stream) => _stream = stream;

    public string? ReadLine()
    {
        _line.SetLength(0);
        var received = false;
        while (true)
        {
            if (_position == _length)
            {
                _length = _stream.Read(_buffer, 0, _buffer.Length);
                _position = 0;
                if (_length == 0) break;
            }

            var newline = Array.IndexOf(_buffer, (byte)'\n', _position, _length - _position);
            var count = newline < 0 ? _length - _position : newline - _position + 1;
            _line.Write(_buffer, _position, count);
            _position += count;
            received = true;
            if (newline >= 0) break;
        }

        if (!received) return null;
        var bytes = _line.GetBuffer();
        var offset = 0;
        var countBytes = checked((int)_line.Length);
        if (_firstLine)
        {
            _firstLine = false;
            if (countBytes >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
                offset = 3;
        }
        return Encoding.UTF8.GetString(bytes, offset, countBytes - offset);
    }

    public void Dispose() => _line.Dispose();
}
