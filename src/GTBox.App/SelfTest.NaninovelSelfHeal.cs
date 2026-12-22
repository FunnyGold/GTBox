using System.IO;
using GTBox.Core.Runtime;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestNaninovelEmptySettingsGuard(string root)
    {
        var work = Path.Combine(root, "naninovel-selfheal");
        if (Directory.Exists(work)) Directory.Delete(work, true);
        Directory.CreateDirectory(work);
        try
        {
            var low = Path.Combine(work, "LocalLow");
            var stamp = new DateTime(2026, 12, 22, 12, 34, 56, 789);

            string MakeGame(string folder, string product, bool naninovel = true)
            {
                var dir = Path.Combine(work, folder);
                var data = Path.Combine(dir, "TestGame_Data");
                Directory.CreateDirectory(Path.Combine(data, "Managed"));
                if (naninovel) File.WriteAllBytes(Path.Combine(data, "Managed", "Elringus.Naninovel.Runtime.dll"), Array.Empty<byte>());
                File.WriteAllLines(Path.Combine(data, "app.info"), new[] { "NTRMAN", product });
                var exe = Path.Combine(dir, "TestGame.exe");
                File.WriteAllBytes(exe, new byte[] { 1 });
                return exe;
            }
            string Saves(string product)
            {
                var d = Path.Combine(low, "NTRMAN", product, "NaninovelData", "Saves");
                Directory.CreateDirectory(d);
                return d;
            }

            // 1) 0 字节 → 同目录唯一备份；其它存档/文件原样；日志含备份路径；第二次幂等。
            var exe = MakeGame("Heal", "ArrivalTest");
            var saves = Saves("ArrivalTest");
            var settings = Path.Combine(saves, "Settings.json");
            var global = Path.Combine(saves, "GlobalSave.nson");
            var other = Path.Combine(saves, "Other.nson");
            File.WriteAllBytes(settings, Array.Empty<byte>());
            File.WriteAllText(global, "global-save-must-survive");
            File.WriteAllText(other, "other-must-survive");
            var infos = new List<string>();
            var warns = new List<string>();
            var ok = NaninovelEmptySettingsGuard.TryHeal(exe, low, infos.Add, warns.Add, stamp);
            var backups = Directory.GetFiles(saves, "Settings.json.gtbox-empty-bak-*");
            var expected = settings + ".gtbox-empty-bak-20261222-123456-789";
            Check("Naninovel自愈：0字节Settings改名备份，原路径消失、备份0B、GlobalSave/其它文件不动",
                ok && !File.Exists(settings) && backups.Length == 1 && backups[0] == expected
                && new FileInfo(expected).Length == 0 && File.ReadAllText(global) == "global-save-must-survive"
                && File.ReadAllText(other) == "other-must-survive" && infos.Any(x => x.Contains(expected)) && warns.Count == 0,
                string.Join(" | ", infos));
            var again = NaninovelEmptySettingsGuard.TryHeal(exe, low, infos.Add, warns.Add, stamp);
            Check("Naninovel自愈：连续第二次调用幂等，原路径不存在不再备份",
                !again && Directory.GetFiles(saves, "Settings.json.gtbox-empty-bak-*").Length == 1 && infos.Count == 1,
                $"backups={Directory.GetFiles(saves, "Settings.json.gtbox-empty-bak-*").Length}");

            // 2) 游戏重建非 0 Settings 后不再处理；缺失也不处理/不建文件。
            File.WriteAllText(settings, "{\"objectJsonMap\":{\"keys\":[],\"values\":[]}}");
            var nonZeroAgain = NaninovelEmptySettingsGuard.TryHeal(exe, low, infos.Add, warns.Add, stamp);
            Check("Naninovel自愈：重建后非0 Settings不再处理，内容不变",
                !nonZeroAgain && File.ReadAllText(settings).Contains("objectJsonMap") && Directory.GetFiles(saves, "Settings.json.gtbox-empty-bak-*").Length == 1,
                $"backups={Directory.GetFiles(saves, "Settings.json.gtbox-empty-bak-*").Length}");
            File.Delete(settings);
            var missing = NaninovelEmptySettingsGuard.TryHeal(exe, low, infos.Add, warns.Add, stamp);
            Check("Naninovel自愈：Settings不存在不处理、不创建",
                !missing && !File.Exists(settings) && Directory.GetFiles(saves, "Settings.json.gtbox-empty-bak-*").Length == 1,
                $"exists={File.Exists(settings)}");

            // 3) 原始非 0 文件绝不改名。
            var exeNonZero = MakeGame("Nonzero", "NonzeroTest");
            var savesNonZero = Saves("NonzeroTest");
            var settingsNonZero = Path.Combine(savesNonZero, "Settings.json");
            File.WriteAllText(settingsNonZero, "{\"keep\":1}");
            var nonZeroOk = NaninovelEmptySettingsGuard.TryHeal(exeNonZero, low, infos.Add, warns.Add, stamp);
            Check("Naninovel自愈：非0 Settings绝不改名",
                !nonZeroOk && File.ReadAllText(settingsNonZero) == "{\"keep\":1}" && Directory.GetFiles(savesNonZero, "Settings.json.gtbox-empty-bak-*").Length == 0,
                $"len={new FileInfo(settingsNonZero).Length}");

            // 4) 同名备份已存在则加序号，且两次不同名的可逆备份。
            var exeCol = MakeGame("Collision", "CollisionTest");
            var savesCol = Saves("CollisionTest");
            var settingsCol = Path.Combine(savesCol, "Settings.json");
            File.WriteAllBytes(settingsCol, Array.Empty<byte>());
            var col1 = NaninovelEmptySettingsGuard.TryHeal(exeCol, low, infos.Add, warns.Add, stamp);
            File.WriteAllBytes(settingsCol, Array.Empty<byte>());
            var col2 = NaninovelEmptySettingsGuard.TryHeal(exeCol, low, infos.Add, warns.Add, stamp);
            var colB = Directory.GetFiles(savesCol, "Settings.json.gtbox-empty-bak-*").Select(Path.GetFileName).OrderBy(x => x).ToArray();
            Check("Naninovel自愈：备份重名自动加-2序号",
                col1 && col2 && colB.Length == 2 && colB.Contains("Settings.json.gtbox-empty-bak-20261222-123456-789")
                && colB.Contains("Settings.json.gtbox-empty-bak-20261222-123456-789-2"),
                string.Join(",", colB));

            // 5) 文件被占用/不可改名：只warn，不抛、不阻塞，原0B文件保持原位、无备份。
            var exeLock = MakeGame("Locked", "LockedTest");
            var savesLock = Saves("LockedTest");
            var settingsLock = Path.Combine(savesLock, "Settings.json");
            File.WriteAllBytes(settingsLock, Array.Empty<byte>());
            var lockInfos = new List<string>();
            var lockWarns = new List<string>();
            bool lockOk;
            using (var hold = new FileStream(settingsLock, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                lockOk = NaninovelEmptySettingsGuard.TryHeal(exeLock, low, lockInfos.Add, lockWarns.Add, stamp);
            Check("Naninovel自愈：占用/权限失败只warn不抛，原0B文件未动、无备份",
                !lockOk && lockWarns.Count == 1 && lockInfos.Count == 0 && File.Exists(settingsLock)
                && new FileInfo(settingsLock).Length == 0 && Directory.GetFiles(savesLock, "Settings.json.gtbox-empty-bak-*").Length == 0,
                lockWarns.FirstOrDefault() ?? "(no warn)");

            // 6) 无 Naninovel 标记的普通 Unity：即使同名0B Settings也绝不碰。
            var exePlain = MakeGame("PlainUnity", "PlainUnityTest", naninovel: false);
            var savesPlain = Saves("PlainUnityTest");
            var settingsPlain = Path.Combine(savesPlain, "Settings.json");
            File.WriteAllBytes(settingsPlain, Array.Empty<byte>());
            var plainInfos = new List<string>();
            var plainWarns = new List<string>();
            var plainOk = NaninovelEmptySettingsGuard.TryHeal(exePlain, low, plainInfos.Add, plainWarns.Add, stamp);
            Check("Naninovel自愈：非Naninovel Unity即使0B也不碰",
                !plainOk && File.Exists(settingsPlain) && Directory.GetFiles(savesPlain, "Settings.json.gtbox-empty-bak-*").Length == 0
                && plainInfos.Count == 0 && plainWarns.Count == 0,
                $"exists={File.Exists(settingsPlain)}");

            // 7) 仅StreamingAssets\NaninovelData标记也可识别；app.info异常路径段拒绝且不抛。
            var exeStream = MakeGame("Streaming", "StreamingTest", naninovel: false);
            Directory.CreateDirectory(Path.Combine(work, "Streaming", "TestGame_Data", "StreamingAssets", "NaninovelData"));
            var savesStream = Saves("StreamingTest");
            var settingsStream = Path.Combine(savesStream, "Settings.json");
            File.WriteAllBytes(settingsStream, Array.Empty<byte>());
            var streamOk = NaninovelEmptySettingsGuard.TryHeal(exeStream, low, infos.Add, warns.Add, stamp);
            Check("Naninovel自愈：StreamingAssets\\NaninovelData标记亦可识别",
                streamOk && !File.Exists(settingsStream) && File.Exists(settingsStream + ".gtbox-empty-bak-20261222-123456-789"),
                $"healed={streamOk}");

            var exeBad = MakeGame("BadInfo", "unused");
            File.WriteAllLines(Path.Combine(work, "BadInfo", "TestGame_Data", "app.info"), new[] { "..", ".." });
            var badOk = NaninovelEmptySettingsGuard.TryHeal(exeBad, low, infos.Add, warns.Add, stamp);
            Check("Naninovel自愈：app.info非法路径段直接跳过", !badOk, $"healed={badOk}");
        }
        finally
        {
            try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch { }
        }
    }
}
