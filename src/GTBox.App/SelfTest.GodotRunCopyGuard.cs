using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Saves;

namespace GTBox.App;

/// <summary>
/// GodotRunCopy 旁置守卫（Round19 P2）：
/// 必需 DLL/data/Mods/Wallpapers/Licenses 保留复制；顶层 screenshots/logs/crashdumps/temp 与任意层
/// .log/.dmp/.mdmp/Monosnap* 跳过并在进度/meta 明示；旁置超字节/文件数上限在删除旧副本前明确失败；
/// reparse point（junction）与原有排除(.git/gtbox-run*/gtbox_overlay/.lnk/.tmp)不跟随不复制。
/// </summary>
public static partial class SelfTest
{
    private static (GameEntry game, TranslationProject project, string caseDir, string gameDir) MakeRunCopyGuardCase(
        string root, string id, Action<string> fillCompanions)
    {
        var caseDir = Path.Combine(root, id);
        if (Directory.Exists(caseDir)) Directory.Delete(caseDir, true);
        var gameDir = Path.Combine(caseDir, "game");
        var pckSrc = Path.Combine(caseDir, "pcksrc");
        Directory.CreateDirectory(gameDir);
        Directory.CreateDirectory(pckSrc);
        var utf8 = new UTF8Encoding(false);
        File.WriteAllText(Path.Combine(pckSrc, "hello.json"), """{"Hello":"Hello"}""", utf8);
        File.WriteAllBytes(Path.Combine(gameDir, "game.pck"), GodotPck.FromDirectory(pckSrc).Build());
        File.WriteAllBytes(Path.Combine(gameDir, "game.exe"), new byte[64]);
        fillCompanions(gameDir);
        var game = new GameEntry
        {
            Id = id, RootDir = gameDir, ExePath = Path.Combine(gameDir, "game.exe"),
            EngineId = "godot", EngineName = "Godot", Title = id
        };
        var project = new TranslationProject
        {
            GameId = id, GameTitle = id, EngineId = "godot", SourceLang = "en", TargetLang = "zh-CN",
            Segments = { new Segment { File = "pck|hello.json", Locator = "0", Original = "Hello", Translated = "你好", Kind = "message" } }
        };
        return (game, project, caseDir, gameDir);
    }

    private static bool TryCreateJunction(string link, string target)
    {
        try
        {
            var psi = new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + target + "\"")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            using var p = Process.Start(psi);
            if (p is null) return false;
            p.StandardOutput.ReadToEnd();
            p.StandardError.ReadToEnd();
            return p.WaitForExit(5000) && p.ExitCode == 0 && Directory.Exists(link);
        }
        catch { return false; }
    }

    private static void TestGodotRunCopyGuard(string root)
    {
        var guardRoot = Path.Combine(root, "GodotRunCopyGuard");
        var madeGames = new List<GameEntry>();
        string? junction = null, junctionTarget = null;
        try
        {
            // ── A. 合成 Byte 式旁置：必需 DLL/data/用户可见目录保留；明显非运行大目录/日志/junction/旧排除不复制 ──
            var fillerBig = new byte[512 * 1024];
            var required = new Dictionary<string, int>
            {
                ["geqo.windows.template_release.x86_64.dll"] = 192 * 1024,
                [Path.Combine("data_DesktopPets_windows_x86_64", "System.Private.CoreLib.dll")] = 128 * 1024,
                [Path.Combine("data_DesktopPets_windows_x86_64", "sub", "runtime.dll")] = 32 * 1024,
                [Path.Combine("Mods", "README.txt")] = 616,
                [Path.Combine("Wallpapers", "Example_wallpaper.png")] = 9100,
                [Path.Combine("Licenses", "EULA.txt")] = 1700,
                ["README.txt"] = 100,
                ["input.map"] = 200,
            };
            var a = MakeRunCopyGuardCase(guardRoot, "selftest-runcopy-guard-a", gameDir =>
            {
                foreach (var (rel, size) in required)
                {
                    var path = Path.Combine(gameDir, rel);
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    var bytes = new byte[size];
                    for (int i = 0; i < bytes.Length; i++) bytes[i] = (byte)(i * 31 + 7);
                    File.WriteAllBytes(path, bytes);
                }
                foreach (var dir in new[] { "screenshots", "logs", "crashdumps", "temp", ".git", "gtbox-run-old" })
                    Directory.CreateDirectory(Path.Combine(gameDir, dir));
                var big = new byte[384 * 1024];
                File.WriteAllBytes(Path.Combine(gameDir, "screenshots", "big-1.png"), big);
                File.WriteAllBytes(Path.Combine(gameDir, "screenshots", "big-2.png"), big);
                File.WriteAllBytes(Path.Combine(gameDir, "logs", "run.log"), fillerBig);
                File.WriteAllBytes(Path.Combine(gameDir, "crashdumps", "crash.dmp"), fillerBig);
                File.WriteAllBytes(Path.Combine(gameDir, "temp", "scratch.bin"), fillerBig);
                File.WriteAllBytes(Path.Combine(gameDir, "game.log"), fillerBig);
                File.WriteAllBytes(Path.Combine(gameDir, "Monosnap 2026-12-22 20-00-00.png"), big);
                File.WriteAllBytes(Path.Combine(gameDir, "data_DesktopPets_windows_x86_64", "debug.log"), fillerBig);
                File.WriteAllBytes(Path.Combine(gameDir, ".git", "config"), new byte[] { 1 });
                File.WriteAllBytes(Path.Combine(gameDir, "gtbox-run-old", "state.txt"), new byte[] { 1 });
                File.WriteAllBytes(Path.Combine(gameDir, "gtbox_overlay.pck"), new byte[] { 1 });
                File.WriteAllText(Path.Combine(gameDir, "shortcut.lnk"), "lnk");
                File.WriteAllText(Path.Combine(gameDir, "scratch.tmp"), "tmp");

                junctionTarget = Path.Combine(Path.GetDirectoryName(gameDir)!, "outside-target");
                Directory.CreateDirectory(junctionTarget);
                File.WriteAllBytes(Path.Combine(junctionTarget, "huge-outside.bin"), new byte[256 * 1024]);
                junction = Path.Combine(gameDir, "linked_external");
                if (!TryCreateJunction(junction, junctionTarget)) { junction = null; junctionTarget = null; }
            });
            madeGames.Add(a.game);
            var progress = new List<string>();
            var sw = Stopwatch.StartNew();
            var (ok, msg) = GodotRunCopy.Build(a.game, a.project, new Progress<string>(progress.Add));
            sw.Stop();
            var runDir = GodotRunCopy.RunDir(a.game);
            string P(string rel) => Path.Combine(runDir, rel);
            var copiedAllRequired = required.All(kv => File.Exists(P(kv.Key)) && new FileInfo(P(kv.Key)).Length == kv.Value);
            var metaPath = P(GodotRunCopy.MetaName);
            JsonElement meta = default;
            if (File.Exists(metaPath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(metaPath));
                meta = doc.RootElement.Clone();
            }
            long expectedCompanionBytes = required.Values.Sum();
            Check("GodotRunCopy 守卫：Byte 式必需旁置 DLL/data/Mods/Wallpapers/Licenses 全部保留且字节一致",
                ok && copiedAllRequired && File.Exists(P("game.exe")) && File.Exists(P("game.pck")) &&
                msg.Contains("已填译文 1 条") && meta.ValueKind == JsonValueKind.Object &&
                meta.GetProperty("CompanionFiles").GetInt64() == required.Count &&
                meta.GetProperty("CompanionBytes").GetInt64() == expectedCompanionBytes,
                $"ok={ok} copied={copiedAllRequired} files={meta.ValueKind}/{(meta.ValueKind == JsonValueKind.Object ? meta.GetProperty("CompanionFiles").GetInt64() : -1)} ms={sw.ElapsedMilliseconds} msg={msg}");
            var skippedDirsGone = new[] { "screenshots", "logs", "crashdumps", "temp", ".git", "gtbox-run-old" }.All(d => !Directory.Exists(P(d)));
            var skippedFilesGone = new[]
            {
                "game.log", "Monosnap 2026-12-22 20-00-00.png", Path.Combine("data_DesktopPets_windows_x86_64", "debug.log"),
                "gtbox_overlay.pck", "shortcut.lnk", "scratch.tmp", "linked_external"
            }.All(f => !File.Exists(P(f)) && !Directory.Exists(P(f)));
            var skippedMeta = meta.ValueKind == JsonValueKind.Object
                ? meta.GetProperty("SkippedCompanions").EnumerateArray().Select(e => e.GetString() ?? "").ToList()
                : new List<string>();
            Check("GodotRunCopy 守卫：顶层 screenshots/logs/crashdumps/temp 与任意层 .log/.dmp/Monosnap* 被跳过并在告警/meta 明示（不静默）",
                ok && skippedDirsGone && skippedFilesGone &&
                progress.Any(p => p.Contains("已跳过非运行旁置")) &&
                skippedMeta.Contains("screenshots/") && skippedMeta.Contains("logs/") && skippedMeta.Contains("crashdumps/") &&
                skippedMeta.Contains("temp/") && skippedMeta.Contains("game.log") &&
                skippedMeta.Any(s => s.StartsWith("Monosnap", StringComparison.Ordinal)) &&
                skippedMeta.Any(s => s.EndsWith("debug.log", StringComparison.OrdinalIgnoreCase)),
                $"skippedDirsGone={skippedDirsGone} skippedFilesGone={skippedFilesGone} meta=[{string.Join(",", skippedMeta)}] progress={string.Join(" | ", progress.Take(2))}");
            Check("GodotRunCopy 守卫：原有排除保留（.git/gtbox-run*/gtbox_overlay/.lnk/.tmp 不复制）且不修改原目录",
                ok && File.Exists(Path.Combine(a.gameDir, "screenshots", "big-1.png")) &&
                Directory.Exists(Path.Combine(a.gameDir, ".git")) && File.Exists(Path.Combine(a.gameDir, "linked_external", "huge-outside.bin")) == (junction is not null) &&
                (junction is null || File.Exists(Path.Combine(junctionTarget!, "huge-outside.bin"))) &&
                !File.Exists(P(Path.Combine("screenshots", "big-1.png"))),
                $"junctionCreated={junction is not null} originalScreenshotStillThere={File.Exists(Path.Combine(a.gameDir, "screenshots", "big-1.png"))}");
            if (junction is null)
                Report.AppendLine("· GodotRunCopy 守卫：本机 cmd mklink /J 不可用，junction 不跟随子断言未执行（其余断言照常）");

            // ── B. 字节上限：超限在删除旧副本之前明确失败并列出最大文件，不留半成品 ──
            var b = MakeRunCopyGuardCase(guardRoot, "selftest-runcopy-guard-b", gameDir =>
            {
                Directory.CreateDirectory(Path.Combine(gameDir, "data"));
                File.WriteAllBytes(Path.Combine(gameDir, "data", "huge-sidecar.bin"), new byte[1536 * 1024]);   // 1.5 MB
            });
            madeGames.Add(b.game);
            var oldDirB = GodotRunCopy.RunDir(b.game);
            if (Directory.Exists(oldDirB)) Directory.Delete(oldDirB, true);
            Directory.CreateDirectory(oldDirB);
            File.WriteAllText(Path.Combine(oldDirB, "old-copy-sentinel.txt"), "keep-old-copy");
            var (okB, msgB) = GodotRunCopy.Build(b.game, b.project, null, default, maxCompanionBytes: 1024 * 1024, maxCompanionFiles: 100);
            Check("GodotRunCopy 守卫：旁置字节超限时在删旧副本前明确失败，列最大文件，旧副本保留且不半复制",
                !okB && msgB.Contains("超出安全上限") && msgB.Contains("1.5 MB") && msgB.Contains("huge-sidecar.bin") &&
                File.Exists(Path.Combine(oldDirB, "old-copy-sentinel.txt")) && !File.Exists(Path.Combine(oldDirB, "game.exe")) &&
                !File.Exists(Path.Combine(oldDirB, GodotRunCopy.MetaName)),
                $"ok={okB} msg={msgB} oldSentinel={File.Exists(Path.Combine(oldDirB, "old-copy-sentinel.txt"))} oldExe={File.Exists(Path.Combine(oldDirB, "game.exe"))}");

            // ── C. 文件数上限：同样在删旧副本前失败；小文件不被静默丢弃 ──
            var c = MakeRunCopyGuardCase(guardRoot, "selftest-runcopy-guard-c", gameDir =>
            {
                Directory.CreateDirectory(Path.Combine(gameDir, "data"));
                for (int i = 0; i < 5; i++) File.WriteAllBytes(Path.Combine(gameDir, "data", $"asset-{i}.dll"), new byte[16]);
            });
            madeGames.Add(c.game);
            var oldDirC = GodotRunCopy.RunDir(c.game);
            if (Directory.Exists(oldDirC)) Directory.Delete(oldDirC, true);
            Directory.CreateDirectory(oldDirC);
            File.WriteAllText(Path.Combine(oldDirC, "old-copy-sentinel.txt"), "keep-old-copy");
            var (okC, msgC) = GodotRunCopy.Build(c.game, c.project, null, default, maxCompanionBytes: 1024 * 1024, maxCompanionFiles: 3);
            Check("GodotRunCopy 守卫：旁置文件数超限时明确失败（不静默跳过关键文件），旧副本保留",
                !okC && msgC.Contains("超出安全上限") && msgC.Contains("5 个文件") && msgC.Contains("上限 3 个") &&
                File.Exists(Path.Combine(oldDirC, "old-copy-sentinel.txt")) && !File.Exists(Path.Combine(oldDirC, "game.exe")),
                $"ok={okC} msg={msgC}");

            // ── D. 默认上限宽松度（真实 Byte 必需旁置约 84 MB / 196 文件） ──
            Check("GodotRunCopy 守卫：默认安全上限对已测真实旁置足够宽松（>=1 GiB / >=10000 文件）",
                GodotRunCopy.MaxCompanionBytes >= 1L * 1024 * 1024 * 1024 && GodotRunCopy.MaxCompanionFiles >= 10000,
                $"bytes={GodotRunCopy.MaxCompanionBytes} files={GodotRunCopy.MaxCompanionFiles}");
        }
        catch (Exception ex)
        {
            Check("GodotRunCopy 守卫：单测未抛异常", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            foreach (var g in madeGames)
            {
                try { GodotRunCopy.Remove(g); } catch { }
            }
            try { if (junction is not null && Directory.Exists(junction)) Directory.Delete(junction, false); } catch { }
            try { if (junctionTarget is not null && Directory.Exists(junctionTarget)) Directory.Delete(junctionTarget, true); } catch { }
            try { if (Directory.Exists(guardRoot)) Directory.Delete(guardRoot, true); } catch { }
        }
    }
}
