using System.IO;
using GTBox.Core.Engines;

namespace GTBox.Core.CommandLine;

/// <summary>
/// T5-B（Round143）：Godot 原生桥只读版本桶校验 CLI（默认 opt-in；不注入、不启动、不写盘）。
/// 后续会话控制面/注入接线只能建立在“已知精确桶且校验通过”之上；未知桶/不匹配必须 fail-closed。
/// </summary>
public static class GodotNativeCommand
{
    public static int Run(string[] args)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var key = args[i].TrimStart('-');
            o[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        }
        if (o.ContainsKey("list"))
        {
            Console.WriteLine("Godot 原生桥已知精确版本桶（只读）：");
            foreach (var b in GodotNativeBuckets.All)
            {
                Console.WriteLine($"  {b.Id}  sample={b.Sample}  file={b.FileSize}  image=0x{b.ImageSize:x}  early={(b.NeedsEarlyInject ? "yes" : "no")}");
                Console.WriteLine($"    sha256={b.Sha256}");
                foreach (var h in b.Hooks) Console.WriteLine($"    hook {h.Name} rva=0x{h.Rva:x} stolen={h.StolenLength} entry={h.ExpectedHex}");
            }
            return 0;
        }
        if (!o.TryGetValue("game", out var path) || string.IsNullOrWhiteSpace(path) || path == "true")
        {
            Console.WriteLine("用法：");
            Console.WriteLine("  godotnative --list                                      列出 4 个已知精确版本桶（只读）");
            Console.WriteLine("  godotnative --check --game <游戏目录或exe>               只读校验 exe 的 SHA-256/映像大小/入口字节是否匹配已知桶");
            Console.WriteLine("  说明：默认不注入/不启动游戏/不改 exe/pck/DLL；未知哈希返回 3（fail-closed），已知桶但头部/入口不匹配或读取失败返回 2，匹配返回 0。");
            return 1;
        }
        if (Directory.Exists(path))
        {
            var exes = EngineDetector.FindCandidateExes(path);
            if (exes.Count == 0) { Console.WriteLine("目录里没有找到 exe：" + path); return 2; }
            path = exes[0];
        }
        if (!File.Exists(path)) { Console.WriteLine("找不到文件：" + path); return 2; }
        var r = GodotNativeBuckets.Check(path);
        Console.WriteLine($"file={r.ExePath}");
        if (!string.IsNullOrEmpty(r.Sha256)) Console.WriteLine($"bytes={r.FileSize} sha256={r.Sha256}");
        if (r.Machine != 0) Console.WriteLine($"machine=0x{r.Machine:x4} magic=0x{r.Magic:x4} size_of_image=0x{r.ImageSize:x}");
        if (!string.IsNullOrEmpty(r.Error))
        {
            Console.WriteLine("错误：" + r.Error);
            Console.WriteLine("结果：无法校验（fail-closed；未注入、未启动游戏、未修改任何文件）");
            return 2;
        }
        Console.WriteLine($"bucket={(r.KnownBucket ? r.BucketId : "unknown")} known_bucket={r.KnownBucket} header_matches={r.HeaderMatches} entry_bytes_match={r.EntryBytesMatch}");
        foreach (var h in r.Hooks)
        {
            var raw = h.RawOffset is null ? "none" : $"0x{h.RawOffset.Value:x}";
            Console.WriteLine($"{h.Name}: rva=0x{h.Rva:x} raw={raw} stolen={h.StolenLength} bytes={h.ActualHex} matches={h.Matches}");
        }
        if (r.Matches)
        {
            var bucket = GodotNativeBuckets.All.First(b => b.Id == r.BucketId);
            Console.WriteLine($"结果：已知精确桶 {r.BucketId} 校验通过（{(bucket.NeedsEarlyInject ? "early-inject" : "suspended-inject")} 计划；本轮仅只读校验，未注入/未启动/未修改）");
            return 0;
        }
        if (!r.KnownBucket)
        {
            Console.WriteLine("结果：未知版本桶（SHA-256 不在已知桶中）→ fail-closed，后续不会注入/加载 DLL（未修改任何文件）");
            return 3;
        }
        Console.WriteLine("结果：已知桶哈希但头部/入口字节不匹配 → fail-closed，后续不会注入/加载 DLL（未修改任何文件）");
        return 2;
    }
}
