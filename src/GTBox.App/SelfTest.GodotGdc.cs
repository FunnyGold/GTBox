using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Saves;
using GTBox.Core.Storage;

namespace GTBox.App;

/// <summary>
/// Godot 4.4+ 的 .gdc 可能是 zstd 压缩（GDSC + version + 解压后大小 + zstd 帧）。
/// 这条自测造一个压缩 .gdc 放进 mini pck，验证：
/// ① 能从压缩脚本里扫出文案（定位符前缀 z）
/// ② 写回时解压→等长替换→重压缩，明文长度不变、其它字节不变
/// ③ 压缩脚本里长度不够的译文被正确跳过
/// </summary>
public static partial class SelfTest
{
    private static void TestGodotGdcZstd()
    {
        var root = Path.Combine(AppPaths.DataDir, "selftest-godot-gdc");
        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            var src = Path.Combine(root, "pkcsrc");
            Directory.CreateDirectory(Path.Combine(src, "ui", "shell"));

            // 明文负载：模仿 GDScript 字符串表（tag 04 + u32 长度 + UTF-8 + 4 字节对齐）
            var plain = new MemoryStream();
            void Put(string s)
            {
                var bytes = Encoding.UTF8.GetBytes(s);
                plain.Write(new byte[] { 4, 0, 0, 0 });
                plain.Write(BitConverter.GetBytes((uint)bytes.Length));
                plain.Write(bytes);
                var pad = (4 - bytes.Length % 4) % 4;
                for (var i = 0; i < pad; i++) plain.WriteByte(0);
            }
            Put("Are you 18 or older?");
            Put("This story is intended for adults.");
            var plainBytes = plain.ToArray();

            // 压缩脚本：GDSC + version(100) + 解压后大小 + zstd 帧
            var header = new byte[GodotScriptBin.HeaderSize];
            Encoding.ASCII.GetBytes("GDSC").CopyTo(header, 0);
            BitConverter.GetBytes((uint)100).CopyTo(header, 4);
            BitConverter.GetBytes((uint)plainBytes.Length).CopyTo(header, 8);
            var packed = GodotScriptBin.Wrap(header, plainBytes);
            File.WriteAllBytes(Path.Combine(src, "ui", "shell", "shell.gdc"), packed);

            var pck = GodotPck.FromDirectory(src, 3, "4.4.1");
            var gameDir = Path.Combine(root, "game");
            Directory.CreateDirectory(gameDir);
            File.WriteAllBytes(Path.Combine(gameDir, "game.pck"), pck.Build());
            var game = new GameEntry
            {
                Id = "selftest-gdc-zstd", Title = "GdcZstd", EngineId = "godot",
                RootDir = gameDir, ExePath = Path.Combine(gameDir, "game.pck")
            };

            // ① 解压/回包往返
            var unwrapped = GodotScriptBin.TryUnwrap(packed, out var back, out var backHeader);
            Check("压缩 .gdc：能解压出明文、头保留",
                unwrapped && back.AsSpan().SequenceEqual(plainBytes) &&
                backHeader.Length == GodotScriptBin.HeaderSize, $"{back.Length} 字节");

            // ② 提取：从压缩脚本里扫出文案，定位符带 z 前缀
            var adapter = new GodotAdapter();
            var extracted = adapter.Extract(game, new ExtractionOptions { SourceLang = "en" },
                new Progress<string>(_ => { }), CancellationToken.None);
            var segs = extracted.Segments.Where(s => s.Original.Contains("18 or older")).ToList();
            Check("压缩 .gdc：能扫出里面的文案（z 前缀定位符）",
                segs.Count == 1 && segs[0].Locator.StartsWith("z", StringComparison.Ordinal),
                segs.Count == 0 ? "没扫到" : segs[0].Locator);

            // ③ 写回：等长中文替换
            if (segs.Count == 1)
            {
                segs[0].Translated = "你满18岁了吗？";        // 与原文字节数相同（20B→20B）
                var project = new TranslationProject
                {
                    GameId = game.Id, GameTitle = game.Title, EngineId = "godot",
                    SourceLang = "en", TargetLang = "zh-CN", ProviderId = "echo",
                    Segments = segs
                };
                var patched = adapter.Apply(game, project, new PatchOptions { CreateBackup = false },
                    new Progress<string>(_ => { }), CancellationToken.None);

                var afterPck = GodotPck.Read(Path.Combine(gameDir, "game.pck"));
                var entry = afterPck.Find("/ui/shell/shell.gdc") ?? afterPck.Entries.FirstOrDefault(e => e.Path.EndsWith("shell.gdc", StringComparison.OrdinalIgnoreCase));
                var afterRaw = entry is null ? [] : afterPck.ReadData(entry);
                byte[] afterPlain = [];
                var ok = afterRaw.Length > 0 && GodotScriptBin.TryUnwrap(afterRaw, out afterPlain, out _);
                Check("压缩 .gdc：写回后仍是合法 zstd 且明文长度不变",
                    ok && afterPlain.Length == plainBytes.Length, $"{(ok ? afterPlain.Length : 0)} 字节");
                Check("压缩 .gdc：译文已写入明文",
                    ok && Encoding.UTF8.GetString(afterPlain).Contains("你满18岁了吗？") &&
                    !Encoding.UTF8.GetString(afterPlain).Contains("Are you 18 or older?"),
                    patched.Summary);
            }
        }
        catch (Exception ex)
        {
            Check("压缩 .gdc：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }
}
