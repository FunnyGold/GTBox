using System.IO;
using System.Text;
using System.Text.Json;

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
            File.WriteAllText(Path.Combine(dir, "file1.rpgsave.bak"), "BACKUP1");
            File.WriteAllText(Path.Combine(dir, "config.rmmzsave"), "MZSEED");
            var script = MvSaveBridge.BuildDocumentScript(root);
            Check("MV/MZ存档桥：文档脚本改为每次导航同步XHR取磁盘最新快照，无内嵌旧快照",
                script.Contains("/__gtbox_save_snapshot", StringComparison.Ordinal) && script.Contains("XMLHttpRequest", StringComparison.Ordinal)
                && !script.Contains("SEEDED1", StringComparison.Ordinal), "ok");
            using (var payload = JsonDocument.Parse(MvSaveBridge.BuildSnapshotPayload(root)))
            {
                var mv = payload.RootElement.GetProperty("mv");
                var mz = payload.RootElement.GetProperty("mz");
                Check("MV存档桥：快照包含主档与.bak备份键",
                    mv.GetProperty("RPG File1").GetString() == "SEEDED1" && mv.GetProperty("RPG File1bak").GetString() == "BACKUP1", "ok");
                Check("MZ存档桥：快照包含config.rmmzsave原始字节Base64，且使用严格UTF-8解码",
                    mz.GetProperty("config").GetString() == Convert.ToBase64String(Encoding.UTF8.GetBytes("MZSEED"))
                    && script.Contains("fatal:true", StringComparison.Ordinal), "ok");
                File.Delete(Path.Combine(dir, "file1.rpgsave"));
                using (var after = JsonDocument.Parse(MvSaveBridge.BuildSnapshotPayload(root)))
                {
                    Check("MV存档桥：只存在.bak时仍能导入RPG File1bak",
                        !after.RootElement.GetProperty("mv").TryGetProperty("RPG File1", out _)
                        && after.RootElement.GetProperty("mv").TryGetProperty("RPG File1bak", out _), "ok");
                }
            }
            var saved = MvSaveBridge.HandleMessage("{\"source\":\"gtbox-save\",\"key\":\"RPG File1\",\"value\":\"SAVED2\"}", root);
            Check("MV存档桥：页面保存原子回写本地 file1.rpgsave",
                saved && File.ReadAllText(Path.Combine(dir, "file1.rpgsave")) == "SAVED2", "ok");
            var removed = MvSaveBridge.HandleMessage("{\"source\":\"gtbox-save\",\"key\":\"RPG File1\",\"removed\":true}", root);
            Check("MV存档桥：页面删除同步删除本地 file1.rpgsave",
                removed && !File.Exists(Path.Combine(dir, "file1.rpgsave")), "ok");

            Check("MZ存档桥：脚本提供同步__gtbMZInstall并覆写StorageManager键契约",
                script.Contains("__gtbMZInstall", StringComparison.Ordinal) && script.Contains("saveToForage", StringComparison.Ordinal)
                && script.Contains("S.forageKey", StringComparison.Ordinal) && script.Contains("gtbox-mzsave:", StringComparison.Ordinal)
                && script.Contains("gtbox-mz-ack", StringComparison.Ordinal) && script.Contains("pagehide", StringComparison.Ordinal)
                && script.Contains("ACK_TIMEOUT", StringComparison.Ordinal) && script.Contains("BRIDGE_UNCERTAIN", StringComparison.Ordinal), "ok");
            var mzSaved = MvSaveBridge.HandleMessage("{\"source\":\"gtbox-mz-save\",\"saveName\":\"file1\",\"value\":\"MZ-SAVED\"}", root);
            Check("MZ存档桥：页面保存原子回写 file1.rmmzsave",
                mzSaved && File.ReadAllText(Path.Combine(dir, "file1.rmmzsave")) == "MZ-SAVED", "ok");
            var mzRemoved = MvSaveBridge.HandleMessage("{\"source\":\"gtbox-mz-save\",\"saveName\":\"file1\",\"removed\":true}", root);
            Check("MZ存档桥：页面删除同步删除 file1.rmmzsave",
                mzRemoved && !File.Exists(Path.Combine(dir, "file1.rmmzsave")), "ok");

            var zip = new string(Enumerable.Range(0, 256).Select(i => (char)i).ToArray());
            var msg = JsonSerializer.Serialize(new { source = "gtbox-mz-save", saveName = "存档 1", value = zip });
            var roundtrip = MvSaveBridge.HandleMessage(msg, root) && File.ReadAllBytes(Path.Combine(dir, "存档 1.rmmzsave")).SequenceEqual(new UTF8Encoding(false).GetBytes(zip));
            Check("MZ存档桥：0-255全码点+中文保存名 UTF-8 无损往返", roundtrip, "ok");
            Check("MZ存档桥：拒绝路径穿越/Windows保留设备名",
                !MvSaveBridge.HandleMessage("{\"source\":\"gtbox-mz-save\",\"saveName\":\"../evil\",\"value\":\"X\"}", root)
                && !MvSaveBridge.HandleMessage("{\"source\":\"gtbox-mz-save\",\"saveName\":\"CON\",\"value\":\"X\"}", root), "ok");

            var ackReq = "{\"source\":\"gtbox-mz\",\"v\":1,\"sessionId\":\"s1\",\"requestId\":\"r1\",\"op\":\"mz.save\",\"saveName\":\"file7\",\"value\":\"ACK-DATA\"}";
            var ackReply = MvSaveBridge.HandleBridgeMessage(ackReq, root);
            using (var ackDoc = JsonDocument.Parse(ackReply ?? "{}"))
            {
                var ar = ackDoc.RootElement;
                Check("MZ写入回执：宿主写盘成功后返回gtbox-mz-ack ok=true，并真实落盘",
                    ar.GetProperty("source").GetString() == "gtbox-mz-ack" && ar.GetProperty("sessionId").GetString() == "s1"
                    && ar.GetProperty("requestId").GetString() == "r1" && ar.GetProperty("ok").GetBoolean()
                    && File.ReadAllText(Path.Combine(dir, "file7.rmmzsave")) == "ACK-DATA", "ok");
            }
            var badReply = MvSaveBridge.HandleBridgeMessage("{\"source\":\"gtbox-mz\",\"v\":1,\"sessionId\":\"s1\",\"requestId\":\"r2\",\"op\":\"mz.save\",\"saveName\":\"file7\",\"value\":null}", root);
            using (var badDoc = JsonDocument.Parse(badReply ?? "{}"))
            {
                var br = badDoc.RootElement;
                Check("MZ写入回执：value=null拒绝且不截断已有存档，返回INVALID_VALUE",
                    !br.GetProperty("ok").GetBoolean() && br.GetProperty("error").GetProperty("code").GetString() == "INVALID_VALUE"
                    && File.ReadAllText(Path.Combine(dir, "file7.rmmzsave")) == "ACK-DATA", "ok");
            }
            var rmReply = MvSaveBridge.HandleBridgeMessage("{\"source\":\"gtbox-mz\",\"v\":1,\"sessionId\":\"s1\",\"requestId\":\"r3\",\"op\":\"mz.remove\",\"saveName\":\"file7\"}", root);
            using (var rmDoc = JsonDocument.Parse(rmReply ?? "{}"))
            {
                Check("MZ写入回执：mz.remove成功回执并删除本地文件",
                    rmDoc.RootElement.GetProperty("ok").GetBoolean() && !File.Exists(Path.Combine(dir, "file7.rmmzsave")), "ok");
            }

            Directory.CreateDirectory(Path.Combine(root, "js"));
            File.WriteAllText(Path.Combine(root, "js", "rmmz_managers.js"), "var StorageManager = {};");
            var patched = MvSaveBridge.BuildPatchedManagersJs(root);
            var patchedText = patched is null ? "" : Encoding.UTF8.GetString(patched);
            Check("MZ存档桥：可服务端确定性补丁rmmz_managers.js末尾同步安装",
                patchedText.Contains("__gtbMZInstall", StringComparison.Ordinal) && patchedText.Contains("/*__GTBOX_MZ_BRIDGE__*/", StringComparison.Ordinal), "ok");
            if (patched is not null)
            {
                File.WriteAllBytes(Path.Combine(root, "js", "rmmz_managers.js"), patched);
                var again = Encoding.UTF8.GetString(MvSaveBridge.BuildPatchedManagersJs(root) ?? Array.Empty<byte>());
                Check("MZ存档桥：重复补丁幂等只追加一次", again.Split("/*__GTBOX_MZ_BRIDGE__*/").Length == 2, "ok");
            }
        }
        finally { try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { } }
    }
}
