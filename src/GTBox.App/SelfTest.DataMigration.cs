using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Storage;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>数据迁移：找旧 data、只补缺不覆盖、跳过日志/升级缓存。</summary>
    private static void TestDataMigration()
    {
        var root = Path.Combine(AppPaths.DataDir, "selftest-migration");
        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            var oldData = Path.Combine(root, "旧电脑", "data");
            var newData = Path.Combine(root, "新电脑", "data");
            Directory.CreateDirectory(Path.Combine(oldData, "projects"));
            Directory.CreateDirectory(Path.Combine(oldData, "logs"));
            Directory.CreateDirectory(Path.Combine(oldData, "updates"));
            Directory.CreateDirectory(newData);

            File.WriteAllText(Path.Combine(oldData, "settings.json"),
                """{"ProviderId":"openai","Concurrency":6}""", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(oldData, "library.json"), """{"Games":[]}""", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(oldData, "projects", "p1.json"), """{"GameTitle":"旧项目"}""",
                new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(oldData, "logs", "a.log"), "log", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(oldData, "updates", "setup.exe"), "MZ", new UTF8Encoding(false));

            Check("迁移：旧目录能被识别为 data", DataMigration.LooksLikeData(oldData), oldData);
            Check("迁移：空目录判定正确",
                DataMigration.IsEmpty(newData) && !DataMigration.IsEmpty(oldData), "");

            var n1 = DataMigration.Import(oldData, newData, out var bytes1);
            var hasSettings = File.Exists(Path.Combine(newData, "settings.json"));
            var hasProject = File.Exists(Path.Combine(newData, "projects", "p1.json"));
            var skippedLogs = !File.Exists(Path.Combine(newData, "logs", "a.log"));
            var skippedUpdates = !File.Exists(Path.Combine(newData, "updates", "setup.exe"));
            Check("迁移：配置/书库/项目都补上了", n1 == 3 && hasSettings && hasProject, $"{n1} 个文件，{bytes1} 字节");
            Check("迁移：日志和升级缓存不搬", skippedLogs && skippedUpdates, "");

            // 再导一次：已有的不覆盖
            File.WriteAllText(Path.Combine(oldData, "settings.json"), """{"ProviderId":"changed"}""",
                new UTF8Encoding(false));
            var n2 = DataMigration.Import(oldData, newData, out _);
            var kept = File.ReadAllText(Path.Combine(newData, "settings.json"));
            Check("迁移：不覆盖已有文件（重复导入 0 个）", n2 == 0 && kept.Contains("openai"),
                $"第二次导入 {n2} 个；settings 仍是 {kept}");

            // 升级前备份
            var backup = UpdateService.BackupBeforeUpdate();
            Check("升级前会备份配置文件",
                backup is null || (Directory.Exists(backup) &&
                                   File.Exists(Path.Combine(backup, "settings.json"))),
                backup ?? "(当前没有 settings.json，跳过)");
            if (backup is not null) Directory.Delete(backup, true);

            Directory.Delete(root, true);
        }
        catch (Exception ex)
        {
            Check("迁移：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
        }
    }
}
