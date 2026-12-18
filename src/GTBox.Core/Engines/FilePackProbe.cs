using System.IO;
using System.Text;

namespace GTBox.Core.Engines;

/// <summary>
/// 识别 BISHOP / BLUE GALE 系引擎的 <c>FilePackVer3.0</c> 归档（如 鬼父2 的 GameData\data*.pack）。
///
/// 已实测的结构（尾部 64 字节内）：
/// <code>
///   u32 magic | "FilePackVer3.0\0\0" | u32 条目数 | u64 索引偏移
/// </code>
/// 另外 <c>KeyFile ver1.0</c> 结尾的文件是密钥文件（data4.pack 那种）。
/// 索引本身是加密的（内里可见 <c>HashVer1.3</c> 标记）——**文件名只存哈希，不存明文名字**，
/// 所以即使解开索引也拿不到文件名；payload 也基本是加密/压缩的。
/// GTBox 不做解密，但要把"这是什么、有多少条、为什么读不了"说清楚。
/// </summary>
public static class FilePackProbe
{
    public sealed record Info(string Kind, string Version, uint Entries, ulong IndexOffset, long FileSize)
    {
        public override string ToString() =>
            Kind == "KeyFile"
                ? $"{Version} 密钥文件"
                : $"{Version}（{Entries:N0} 个条目，索引在 {IndexOffset:N0}）";
    }

    /// <summary>读文件头部与尾部，按标识串判断是不是 FilePack/KeyFile。读不到返回 null。</summary>
    public static Info? Probe(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            long size = fs.Length;
            if (size < 40) return null;

            // 头部 32 字节：KeyFile 的标识在**文件开头**（"KeyFile ver1.0"），不在尾部
            var head = new byte[32];
            fs.Seek(0, SeekOrigin.Begin);
            fs.ReadExactly(head, 0, head.Length);
            bool headIsKeyFile = IndexOf(head, "KeyFile ver") >= 0;

            int take = (int)Math.Min(256, size);
            var tail = new byte[take];
            fs.Seek(-take, SeekOrigin.End);
            fs.ReadExactly(tail, 0, take);

            var info = Parse(tail, size);
            if (info is null && headIsKeyFile)
                return new Info("KeyFile", "KeyFile ver1.0", 0, 0, size);
            if (info is not null && headIsKeyFile && info.Kind != "KeyFile")
                return info with { Kind = "KeyFile" };     // 尾部只有 FilePackVer 块，但头部证明是 KeyFile
            return info;
        }
        catch { return null; }
    }

    /// <summary>从一个尾部字节块里解析（便于自测，不需要真实文件）。</summary>
    public static Info? Parse(byte[] tail, long fileSize)
    {
        // KeyFile 优先：真实密钥文件的尾部同时带 "KeyFile ver1.0"（头）和 "FilePackVer1.0"（尾），
        // 先匹配 FilePackVer 会把它误判成普通包。
        int keyAt = IndexOf(tail, "KeyFile ver");
        if (keyAt >= 0)
        {
            var ver = Encoding.ASCII.GetString(tail, keyAt, Math.Min(16, tail.Length - keyAt)).TrimEnd('\0').TrimEnd();
            uint kEntries = 0; ulong kOffset = 0;
            int pk = IndexOf(tail, "FilePackVer");
            if (pk >= 0 && pk + 16 + 4 + 8 <= tail.Length)
            {
                kEntries = BitConverter.ToUInt32(tail, pk + 16);
                kOffset = BitConverter.ToUInt64(tail, pk + 20);
            }
            return new Info("KeyFile", ver, kEntries, kOffset, fileSize);
        }

        int i = IndexOf(tail, "FilePackVer");
        if (i < 0) return null;
        // 版本串是定长 16 字节、以两个 NUL 结束
        if (i + 16 + 4 + 8 > tail.Length) return null;
        var version = Encoding.ASCII.GetString(tail, i, 16).TrimEnd('\0').TrimEnd();
        uint entries = BitConverter.ToUInt32(tail, i + 16);
        ulong offset = BitConverter.ToUInt64(tail, i + 20);
        return new Info("FilePack", version, entries, offset, fileSize);
    }

    private static int IndexOf(byte[] hay, string ascii)
    {
        var pat = Encoding.ASCII.GetBytes(ascii);
        for (int i = 0; i + pat.Length <= hay.Length; i++)
        {
            int k = 0;
            while (k < pat.Length && hay[i + k] == pat[k]) k++;
            if (k == pat.Length) return i;
        }
        return -1;
    }

    /// <summary>把目录下的 .pack 汇总成一句人话（给警告用）。</summary>
    public static string? DescribeDirectory(string dir)
    {
        if (!Directory.Exists(dir)) return null;
        var versions = new List<string>();
        long total = 0;
        int packCount = 0, keyFiles = 0;
        uint entries = 0;
        try
        {
            foreach (var f in Directory.EnumerateFiles(dir, "*.pack", SearchOption.TopDirectoryOnly))
            {
                var info = Probe(f);
                if (info is null) continue;
                total += info.FileSize;
                if (info.Kind == "KeyFile") { keyFiles++; continue; }
                packCount++;
                entries += info.Entries;
                if (!versions.Contains(info.Version)) versions.Add(info.Version);
            }
        }
        catch { return null; }
        if (packCount == 0) return null;

        var ver = versions.Count == 0 ? "FilePack" : string.Join(" / ", versions);
        var sb = new StringBuilder();
        sb.Append($"能认出这是 {ver} 归档：{packCount} 个包、约 {total / 1048576.0:0} MB");
        if (entries > 0) sb.Append($"，合计 {entries:N0} 个条目");
        if (keyFiles > 0) sb.Append($"，另有 {keyFiles} 个 KeyFile（密钥文件）");
        sb.Append("。索引是加密的（内部可见 HashVer1.3 标记），而且文件名只存哈希、不存明文名字，")
          .Append("payload 也基本加密/压缩过 —— 所以 GTBox 读不出里面的正文。");
        return sb.ToString();
    }
}
