using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Saves;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>Godot：pck 读写、内嵌 pck 定位、字符串扫描（只认文案、跳过 i18n/语言目录）。</summary>
    private static void TestGodotPck()
    {
        var root = Path.Combine(AppPaths.DataDir, "selftest-godot");
        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            var src = Path.Combine(root, "pkcsrc");
            Directory.CreateDirectory(Path.Combine(src, "game"));
            Directory.CreateDirectory(Path.Combine(src, "i18n"));
            Directory.CreateDirectory(Path.Combine(src, "assets", "de"));

            // JSON：对白（要提取）
            File.WriteAllText(Path.Combine(src, "game", "dialogue.json"), """
            {"intro":[["", "The lamp is turned down low."],["","She lies on her side."]],"ui":"Start Game"}
            """, new UTF8Encoding(false));
            // i18n 译文表（必须跳过）
            File.WriteAllText(Path.Combine(src, "i18n", "zh.json"),
                """{"The lamp is turned down low.":"灯被调得很暗。"}""", new UTF8Encoding(false));
            // 语言目录（必须跳过）
            File.WriteAllText(Path.Combine(src, "assets", "de", "strings.json"),
                """{"a":"Das ist ein deutscher Satz."}""", new UTF8Encoding(false));
            // 二进制资源：uint32 长度 + UTF-8，混入类名
            var bin = new MemoryStream();
            void Put(string s)
            {
                var bytes = Encoding.UTF8.GetBytes(s);
                bin.Write(BitConverter.GetBytes((uint)bytes.Length));
                bin.Write(bytes);
            }
            bin.Write(Encoding.ASCII.GetBytes("RSRC"));
            Put("AbilityData");                       // 类名：不该被当作文案
            Put("Resume control of the player.");     // 句子：要提取
            File.WriteAllBytes(Path.Combine(src, "game", "strings.res"), bin.ToArray());

            var pck = GodotPck.FromDirectory(src);
            var pckPath = Path.Combine(root, "game.pck");
            File.WriteAllBytes(pckPath, pck.Build());
            Check("Godot：能写出并读回 .pck", GodotPck.Read(pckPath).Entries.Count >= 4,
                $"{GodotPck.Read(pckPath).Entries.Count} 个条目");

            // 内嵌 pck：exe 前面塞垃圾，后面接 pck + footer
            var exePath = Path.Combine(root, "fake.exe");
            var pckBytes = File.ReadAllBytes(pckPath);
            using (var exe = File.Create(exePath))
            {
                exe.Write(Encoding.ASCII.GetBytes("MZ fake electron/godot exe"));
                exe.Write(pckBytes);
                exe.Write(BitConverter.GetBytes((ulong)pckBytes.Length));
                exe.Write(BitConverter.GetBytes(GodotPck.Magic));
            }
            var embedded = GodotPck.Read(exePath);
            Check("Godot：能认出 exe 末尾内嵌的 pck", embedded.IsEmbedded && embedded.Entries.Count >= 4,
                $"embedded={embedded.IsEmbedded}, 条目 {embedded.Entries.Count}");

            var game = new GameEntry
            {
                Id = "selftest-godot", Title = "Godot", EngineId = "godot", EngineName = "Godot",
                ExePath = exePath, RootDir = root
            };
            var detected = EngineDetector.DetectInDirectory(root, exePath);
            var adapter = new GodotAdapter();
            var result = adapter.Extract(game, new ExtractionOptions(), new Progress<string>(), default);
            var files = result.Segments.Select(s => s.File).Distinct().ToList();
            var texts = result.Segments.Select(s => s.Original).ToList();

            Check("Godot：提取到 JSON 对白与二进制句子",
                texts.Any(t => t.Contains("lamp is turned down")) &&
                texts.Any(t => t.Contains("Resume control of the player")),
                string.Join(" | ", texts.Take(4)));
            Check("Godot：跳过 i18n 译文表与语言目录",
                !files.Any(f => f.Contains("i18n/") || f.Contains("/de/")),
                string.Join("，", files));
            Check("Godot：不把类名当文案",
                !texts.Any(t => t == "AbilityData"), string.Join(" | ", texts));
            Check("Godot：只读（CanPatch=false）",
                !adapter.CanPatch && result.Warnings.Any(w => w.Contains("只读")),
                result.Warnings.LastOrDefault() ?? "(无)");
            Check("Godot：识别为 godot", detected.EngineId == "godot", detected.EngineId);

            var patch = adapter.Apply(game, new TranslationProject(), new PatchOptions(), null, default);
            Check("Godot：应用不会改游戏文件",
                patch.FilesChanged == 0 && patch.Warnings.Any(w => w.Contains("没有改动")),
                patch.Warnings.FirstOrDefault() ?? "(无)");

            Directory.Delete(root, true);
        }
        catch (Exception ex)
        {
            Check("Godot：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
        }
    }
}
