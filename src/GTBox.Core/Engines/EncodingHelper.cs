using System.Text;

namespace GTBox.Core.Engines;

public static class EncodingHelper
{
    public static void Register()
    {
        try { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); } catch { }
    }

    /// <summary>读文本：优先 BOM，其次严格 UTF-8，最后按日文 SJIS 回退。返回的编码用于原样写回。</summary>
    public static (string text, Encoding encoding) ReadText(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return (Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3), new UTF8Encoding(true));
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return (Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2), Encoding.Unicode);
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return (Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2), Encoding.BigEndianUnicode);

        try
        {
            var strict = new UTF8Encoding(false, true);
            return (strict.GetString(bytes), new UTF8Encoding(false));
        }
        catch
        {
            try
            {
                var sjis = Encoding.GetEncoding(932);
                return (sjis.GetString(bytes), sjis);
            }
            catch
            {
                return (Encoding.UTF8.GetString(bytes), new UTF8Encoding(false));
            }
        }
    }

    /// <summary>内存字节解码：严格 UTF-8 → Shift-JIS → 宽松 UTF-8。</summary>
    public static (string text, Encoding encoding) DecodeBytes(byte[] bytes)
    {
        try
        {
            var strict = new UTF8Encoding(false, true);
            return (strict.GetString(bytes), new UTF8Encoding(false));
        }
        catch
        {
            try
            {
                var sjis = Encoding.GetEncoding(932);
                var t = sjis.GetString(bytes);
                if (!t.Contains(char.Parse("\uFFFD"))) return (t, sjis);
            }
            catch { }
            return (Encoding.UTF8.GetString(bytes), new UTF8Encoding(false));
        }
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<int, Encoding> StrictEncodings = new();

    /// <summary>目标编码能否表示这段文字。表示不了的字写回时会变成 "?"，所以要先查、不能写。</summary>
    public static bool CanEncode(Encoding encoding, string text)
    {
        // UTF-8 能表示所有 Unicode 字符，不用逐条试；这条路径是 MV/MZ 的常态
        if (encoding is UTF8Encoding) return true;
        try
        {
            var strict = StrictEncodings.GetOrAdd(encoding.CodePage,
                cp => Encoding.GetEncoding(cp, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback));
            strict.GetBytes(text);
            return true;
        }
        catch { return false; }
    }

    /// <summary>按给定编码原样写回：BOM、UTF-16、SJIS 都保持读进来时的样子。</summary>
    public static void WriteText(string path, string text, Encoding encoding)
        => WriteAtomically(path, tmp => File.WriteAllText(tmp, text, encoding));

    public static void WriteBytes(string path, byte[] bytes)
        => WriteAtomically(path, tmp => File.WriteAllBytes(tmp, bytes));

    /// <summary>先写临时文件再原子替换：写到一半崩溃或磁盘满只会留下临时文件，不会把游戏文件截断。</summary>
    private static void WriteAtomically(string path, Action<string> write)
    {
        var tmp = path + ".gtbox-tmp";
        try
        {
            write(tmp);
            File.Move(tmp, path, true);
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }
}
