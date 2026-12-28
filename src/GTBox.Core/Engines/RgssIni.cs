using System.Text;

namespace GTBox.Core.Engines;

/// <summary>
/// RGSS Game.ini 的 Scripts= 行字节级读写：只认行首空白后的 ASCII Scripts=，
/// 只替换该行值字节；保留 BOM、其它行、编码字节与 CRLF/LF 换行风格。
/// </summary>
internal static class RgssIni
{
    private static bool AsciiEquals(byte[] raw, int offset, string ascii)
    {
        if (offset < 0 || offset + ascii.Length > raw.Length) return false;
        for (var i = 0; i < ascii.Length; i++)
        {
            var b = raw[offset + i];
            var a = (byte)ascii[i];
            if (b >= 'A' && b <= 'Z') b = (byte)(b + 32);
            if (a >= 'A' && a <= 'Z') a = (byte)(a + 32);
            if (b != a) return false;
        }
        return true;
    }

    private static bool HasUtf8Bom(byte[] raw) =>
        raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF;

    /// <summary>按字节查找 Scripts= 行（只认行首空白后的 ASCII Scripts=；不解码/不改其它字节）。</summary>
    internal static string? ReadScriptsValue(byte[] raw)
    {
        var start = 0;
        while (start < raw.Length)
        {
            var lineEnd = Array.IndexOf(raw, (byte)'\n', start);
            if (lineEnd < 0) lineEnd = raw.Length;
            var contentEnd = lineEnd > start && raw[lineEnd - 1] == (byte)'\r' ? lineEnd - 1 : lineEnd;
            var scanStart = (start == 0 && HasUtf8Bom(raw)) ? 3 : start;
            var p = scanStart;
            while (p < contentEnd && (raw[p] == (byte)' ' || raw[p] == (byte)'\t')) p++;
            if (p + 8 <= contentEnd && AsciiEquals(raw, p, "Scripts="))
            {
                var valueStart = p + 8;
                while (valueStart < contentEnd && (raw[valueStart] == (byte)' ' || raw[valueStart] == (byte)'\t')) valueStart++;
                var valueEnd = contentEnd;
                while (valueEnd > valueStart && (raw[valueEnd - 1] == (byte)' ' || raw[valueEnd - 1] == (byte)'\t')) valueEnd--;
                return Encoding.UTF8.GetString(raw, valueStart, valueEnd - valueStart);
            }
            if (lineEnd == raw.Length) break;
            start = lineEnd + 1;
        }
        return null;
    }

    /// <summary>只替换 Scripts= 行的值字节：保留 BOM、编码字节、其它行与换行风格；缺失时在 BOM 后插入一行。</summary>
    internal static byte[] SetScriptsValue(byte[] raw, string value)
    {
        var valueBytes = Encoding.ASCII.GetBytes(value);
        var hasCrLf = false;
        for (var i = 0; i + 1 < raw.Length; i++)
            if (raw[i] == (byte)'\r' && raw[i + 1] == (byte)'\n') { hasCrLf = true; break; }
        var eol = hasCrLf ? new byte[] { 13, 10 } : new byte[] { 10 };
        var start = 0;
        while (start < raw.Length)
        {
            var lineEnd = Array.IndexOf(raw, (byte)'\n', start);
            if (lineEnd < 0) lineEnd = raw.Length;
            var contentEnd = lineEnd > start && raw[lineEnd - 1] == (byte)'\r' ? lineEnd - 1 : lineEnd;
            var scanStart = (start == 0 && HasUtf8Bom(raw)) ? 3 : start;
            var p = scanStart;
            while (p < contentEnd && (raw[p] == (byte)' ' || raw[p] == (byte)'\t')) p++;
            if (p + 8 <= contentEnd && AsciiEquals(raw, p, "Scripts="))
            {
                using var ms = new MemoryStream(raw.Length + valueBytes.Length + 16);
                ms.Write(raw, 0, start);
                ms.Write(raw, start, p - start); // 保留缩进/BOM
                ms.Write(Encoding.ASCII.GetBytes("Scripts="));
                ms.Write(valueBytes);
                ms.Write(raw, contentEnd, raw.Length - contentEnd);
                return ms.ToArray();
            }
            if (lineEnd == raw.Length) break;
            start = lineEnd + 1;
        }
        var insertAt = HasUtf8Bom(raw) ? 3 : 0;
        using (var ms = new MemoryStream(raw.Length + valueBytes.Length + 16))
        {
            ms.Write(raw, 0, insertAt);
            ms.Write(Encoding.ASCII.GetBytes("Scripts="));
            ms.Write(valueBytes);
            ms.Write(eol);
            ms.Write(raw, insertAt, raw.Length - insertAt);
            return ms.ToArray();
        }
    }
}
