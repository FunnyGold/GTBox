using System.IO;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestMvSaveBridge()
    {
        var root = Path.Combine(Path.GetTempPath(), "gtbox-mvsave-" + Guid.NewGuid().ToString("N"));
        try
        {
            var dir = Path.Combine(root, "save");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "file1.rpgsave"), "SEEDED1");
            var script = MvSaveBridge.BuildDocumentScript(root);
            Check("MV存档桥：启动脚本把本地 save\\file1.rpgsave 导入 localStorage/RPG File1",
                script.Contains("RPG File1", StringComparison.Ordinal) && script.Contains("SEEDED1", StringComparison.Ordinal), "ok");
            var saved = MvSaveBridge.HandleMessage("{\"source\":\"gtbox-save\",\"key\":\"RPG File1\",\"value\":\"SAVED2\"}", root);
            Check("MV存档桥：页面保存回写本地 file1.rpgsave",
                saved && File.ReadAllText(Path.Combine(dir, "file1.rpgsave")) == "SAVED2", "ok");
            var removed = MvSaveBridge.HandleMessage("{\"source\":\"gtbox-save\",\"key\":\"RPG File1\",\"removed\":true}", root);
            Check("MV存档桥：页面删除同步删除本地 file1.rpgsave",
                removed && !File.Exists(Path.Combine(dir, "file1.rpgsave")), "ok");
            File.WriteAllText(Path.Combine(dir, "config.rmmzsave"), "MZSEED");
            var mzScript = MvSaveBridge.BuildDocumentScript(root);
            Check("MZ存档桥：启动脚本识别 config.rmmzsave 并注入 StorageManager 覆写",
                mzScript.Contains("gtbox-mzsave:", StringComparison.Ordinal) && mzScript.Contains("__gtbMZPatch", StringComparison.Ordinal)
                && mzScript.Contains("saveToForage", StringComparison.Ordinal), "ok");
            var mzSaved = MvSaveBridge.HandleMessage("{\"source\":\"gtbox-mz-save\",\"saveName\":\"file1\",\"value\":\"MZ-SAVED\"}", root);
            Check("MZ存档桥：页面保存回写 file1.rmmzsave",
                mzSaved && File.ReadAllText(Path.Combine(dir, "file1.rmmzsave")) == "MZ-SAVED", "ok");
            var mzRemoved = MvSaveBridge.HandleMessage("{\"source\":\"gtbox-mz-save\",\"saveName\":\"file1\",\"removed\":true}", root);
            Check("MZ存档桥：页面删除同步删除 file1.rmmzsave",
                mzRemoved && !File.Exists(Path.Combine(dir, "file1.rmmzsave")), "ok");
        }
        finally { try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { } }
    }
}
