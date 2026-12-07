using System.IO;
using System.Security.Cryptography;
using System.Text;
using GTBox.Core.Saves;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestGodotPck(string root)
    {
        try
        {
            var dir = Path.Combine(root, "pck");
            Directory.CreateDirectory(dir);

            // ── 合成包：v3 往返 ──
            var src = Path.Combine(dir, "src");
            Directory.CreateDirectory(Path.Combine(src, "locale"));
            File.WriteAllText(Path.Combine(src, "locale", "zh.po"),
                "msgid \"hello\"\nmsgstr \"\"\n", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(src, "project.binary"), "GDSG-dummy", new UTF8Encoding(false));
            File.WriteAllBytes(Path.Combine(src, "icon.png"), new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 });

            var pack = GodotPck.FromDirectory(src, 3, "4.6.0");
            var bytes = pack.Build();
            var pckPath = Path.Combine(dir, "v3.pck");
            File.WriteAllBytes(pckPath, bytes);
            var reread = GodotPck.Read(pckPath);
            Check("Godot pck：v3 往返", reread.FormatVersion == 3 && reread.Entries.Count == 3 &&
                  reread.GodotVersion == "4.6.0" &&
                  reread.Find("icon.png") is not null &&
                  reread.Find("locale/zh.po") is not null,
                $"{reread.Entries.Count} 个文件 · Godot {reread.GodotVersion}");

            var poEntry = reread.Find("locale/zh.po")!;
            var poData = reread.ReadData(poEntry);
            Check("Godot pck：v3 读内容", Encoding.UTF8.GetString(poData).Contains("hello"),
                Encoding.UTF8.GetString(poData).Replace("\n", " "));
            Check("Godot pck：v3 md5 正确",
                MD5.HashData(poData).SequenceEqual(poEntry.Md5), "MD5 一致");

            // ── 替换条目后重新打包 ──
            reread.Set("locale/zh.po", Encoding.UTF8.GetBytes("msgid \"hello\"\nmsgstr \"你好\"\n"));
            var rebuilt = reread.Build();
            var pck2 = Path.Combine(dir, "v3b.pck");
            File.WriteAllBytes(pck2, rebuilt);
            var re2 = GodotPck.Read(pck2);
            var re2Data = Encoding.UTF8.GetString(re2.ReadData(re2.Find("locale/zh.po")!));
            var iconLen = re2.Find("icon.png") is null ? -1 : re2.ReadData(re2.Find("icon.png")!).Length;
            var dump = string.Join("; ", re2.Entries.Select(e => $"{e.Path}@{e.Offset}+{e.Size}"));
            Check("Godot pck：替换条目并重打包", re2.Entries.Count == 3 && re2Data.Contains("你好") &&
                  iconLen == 7,
                $"count={re2.Entries.Count} icon={iconLen}B [{dump}]");

            // ── v2 / v1 往返 ──
            foreach (var ver in new uint[] { 1, 2 })
            {
                var p = GodotPck.FromDirectory(src, ver, "4.0.0");
                var path = Path.Combine(dir, $"v{ver}.pck");
                File.WriteAllBytes(path, p.Build());
                var r = GodotPck.Read(path);
                var ok = r.FormatVersion == ver && r.Entries.Count == 3 &&
                         Encoding.UTF8.GetString(r.ReadData(r.Find("project.binary")!)).Contains("GDSG");
                Check($"Godot pck：v{ver} 往返", ok,
                    $"{r.Entries.Count} 个文件 · 偏移基准 {((r.PackFlags & GodotPck.PackRelFilebase) != 0 ? "相对" : "绝对")}");
            }

            // ── 解包到目录 ──
            var outDir = Path.Combine(dir, "out");
            var n = GodotPck.Read(pckPath).ExtractTo(outDir);
            Check("Godot pck：解包", n == 3 && File.Exists(Path.Combine(outDir, "icon.png")) &&
                  File.Exists(Path.Combine(outDir, "locale", "zh.po")), n + " 个文件");

            // ── 真机样本：ponedec-pinkie 的 pone.pck ──
            var real = @"E:\Other\Game\F95Zon\未玩\ponedec-pinkie\pone.pck";
            if (File.Exists(real))
            {
                var realPck = GodotPck.Read(real);
                var first = realPck.Entries.FirstOrDefault();
                var md5Ok = false;
                if (first is not null)
                {
                    var data = realPck.ReadData(first);
                    md5Ok = MD5.HashData(data).SequenceEqual(first.Md5);
                }
                Check("Godot pck：真实样本读取", realPck.FormatVersion == 3 &&
                      realPck.Entries.Count > 1000 && md5Ok,
                    $"{realPck.Entries.Count} 个文件 · Godot {realPck.GodotVersion} · 首个条目 MD5 {(md5Ok ? "一致" : "不一致")}");
            }
            else
            {
                Check("Godot pck：真实样本读取（跳过：样本不存在）", true, real);
            }

            try { Directory.Delete(dir, true); } catch { }
        }
        catch (Exception ex)
        {
            Check("Godot pck：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
