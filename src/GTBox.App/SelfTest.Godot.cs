using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Saves;
using GTBox.Core.Storage;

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
            Put("Short UI");                        // 属于 UI 文案，但译文会很长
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
            // 加密的 pck：文件表加密，必须明确拒绝（不能读成垃圾路径）
            var encPck = (byte[])File.ReadAllBytes(pckPath).Clone();
            var verOffset = 4;                                   // magic(4) 之后是 version
            var flagsOffset = encPck[verOffset] >= 2 ? 20 : -1;   // version,major,minor,patch 后续 flags
            if (flagsOffset > 0)
            {
                var flags = BitConverter.ToUInt32(encPck, flagsOffset);
                BitConverter.GetBytes(flags | 1u).CopyTo(encPck, flagsOffset);   // PACK_DIR_ENCRYPTED
            }
            var encPath = Path.Combine(root, "encrypted.pck");
            File.WriteAllBytes(encPath, encPck);
            var encMsg = "";
            try { GodotPck.Read(encPath); }
            catch (Exception ex) { encMsg = ex.Message; }
            Check("Godot：文件表加密的 pck 会明确说明原因", encMsg.Contains("加密"), encMsg);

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
            Check("Godot：文本条目可写回（CanPatch=true）", adapter.CanPatch, "CanPatch=" + adapter.CanPatch);
            Check("Godot：识别为 godot", detected.EngineId == "godot", detected.EngineId);

            // 写回：JSON 条目改内容；.scn/.res 做定长替换（超长的跳过）
            var project = new TranslationProject
            {
                GameId = game.Id, GameTitle = game.Title, EngineId = "godot",
                SourceLang = "en", TargetLang = "zh-CN"
            };
            var jsonSeg = result.Segments.First(s => s.Original.Contains("lamp is turned down"));
            jsonSeg.Translated = "灯被调得很暗。";
            project.Segments.Add(jsonSeg);
            var binSeg = result.Segments.First(s => s.Original.Contains("Resume control"));
            binSeg.Translated = "恢复玩家控制。";                 // 21 字节 ≤ 29 字节 → 能放下
            project.Segments.Add(binSeg);
            var shortSeg = result.Segments.FirstOrDefault(s => s.Original == "Short UI");
            if (shortSeg is not null)
            {
                shortSeg.Translated = "这句话太长了放不下";     // >8 字节 → 应该跳过
                project.Segments.Add(shortSeg);
            }

            var before = File.ReadAllBytes(pckPath);
            var patch = adapter.Apply(game, project, new PatchOptions(), new Progress<string>(), default);
            var afterPck = GodotPck.Read(pckPath);
            var jsonNow = Encoding.UTF8.GetString(afterPck.ReadData(afterPck.Find("game/dialogue.json")!));
            var resEntry = afterPck.Find("game/strings.res")!;
            var resNow = afterPck.ReadData(resEntry);
            var backupDir = Path.Combine(AppPaths.BackupsDir, game.Id);
            // 现在备份走 BackupService（manifest + files/），能在「备份」页看到、能一键还原
            var hasBackup = patch.BackupId is not null &&
                            File.Exists(Path.Combine(backupDir, patch.BackupId, "manifest.json")) &&
                            new BackupService().List(game.Id).Any(m => m.Id == patch.BackupId && m.Files.Count > 0);
            var resText = Encoding.UTF8.GetString(resNow);

            Check("Godot：JSON 条目写回成功", jsonNow.Contains("灯被调得很暗"), patch.Summary);
            Check("Godot：.scn/.res 定长替换成功（长度不变）",
                resText.Contains("恢复玩家控制") && (ulong)resNow.Length == resEntry.Size,
                $"{(resText.Contains("恢复玩家控制") ? "含译文" : "未含")}，长度 {resNow.Length}/{resEntry.Size}");
            Check("Godot：超长译文会被跳过并提醒",
                patch.Warnings.Any(w => w.Contains("比原文长")), string.Join(" | ", patch.Warnings.Take(3)));
            Check("Godot：写回前有备份", hasBackup, "备份 " + patch.BackupId);

            if (Directory.Exists(backupDir)) Directory.Delete(backupDir, true);
            File.WriteAllBytes(pckPath, before);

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
