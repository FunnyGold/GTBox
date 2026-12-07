using System.Text;

namespace GTBox.Core.Engines;

public static class EncodingHelper
{
    public static void Register()
    {
        try { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); } catch { }
    }

    /// <summary>读文本：优先 BOM，其次严格 UTF-8，最后按日文 SJIS 回退。</summary>
    public static (string text, Encoding encoding) ReadText(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return (Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3), new UTF8Encoding(false));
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

    public static void WriteText(string path, string text, Encoding encoding)
    {
        var enc = encoding is UTF8Encoding ? new UTF8Encoding(false) : encoding;
        File.WriteAllText(path, text, enc);
    }
}
