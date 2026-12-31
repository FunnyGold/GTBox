using System.IO;
using System.Reflection;
using GTBox.Core;
using GTBox.Core.Engines;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>
    /// T2 RGSS 注入探针构建自测：锁定内嵌 32 位探针为 RGSS300/RGSS301 双库版本与两个导出，
    /// 且不再包含硬编码磁盘脚本路径（仅环境变量 GTBOX_RGSS_EVAL）。
    /// </summary>
    private static void TestRgssProbeBuild()
    {
        try
        {
            using var s = typeof(SelfTest).Assembly.GetManifestResourceStream("GTBoxRgssProbe32.dll");
            if (s is null)
            {
                Check("RGSS探针：内嵌 GTBoxRgssProbe32.dll 存在且含RGSS300/RGSS301双库/双导出/无硬编码路径", false, "内嵌资源缺失");
                return;
            }
            var bytes = new byte[s.Length];
            s.ReadExactly(bytes);
            var text = System.Text.Encoding.ASCII.GetString(bytes);
            var peOff = bytes.Length >= 0x40 ? BitConverter.ToInt32(bytes, 0x3C) : 0;
            var machine = peOff > 0 && peOff + 6 <= bytes.Length ? BitConverter.ToUInt16(bytes, peOff + 4) : (ushort)0;
            var ok = machine == 0x14C && bytes.Length >= 30000 &&
                     text.Contains("RGSS300.dll", StringComparison.Ordinal) &&
                     text.Contains("RGSS301.dll", StringComparison.Ordinal) &&
                     text.Contains("RGSS302.dll", StringComparison.Ordinal) &&
                     text.Contains("GTBoxRgssRun", StringComparison.Ordinal) &&
                     text.Contains("GTBoxRgssAuthInit", StringComparison.Ordinal) &&
                     text.Contains("GTBoxRgssRunAuth", StringComparison.Ordinal) &&
                     text.Contains("GTBoxRgssDisable", StringComparison.Ordinal) &&
                     text.Contains("GTBoxAgentProcess", StringComparison.Ordinal) &&
                     !text.Contains("_archive-20261229", StringComparison.Ordinal) &&
                     !text.Contains("rgss_eval.txt", StringComparison.Ordinal);
            Check("RGSS探针：内嵌 GTBoxRgssProbe32.dll 存在且含RGSS300/RGSS301双库/双导出+Disable/无硬编码路径", ok,
                $"machine=0x{machine:X} size={bytes.Length} rgss300={text.Contains("RGSS300.dll")} rgss301={text.Contains("RGSS301.dll")} archivePath={text.Contains("_archive-20261229")}");
        }
        catch (Exception ex)
        {
            Check("RGSS探针自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }

    /// <summary>T2 Stage 1：bridge-audit.jsonl 字段与无敏感字段断言（纯序列化，不写文件/不依赖真实进程）。</summary>
    private static void TestRgssAudit()
    {
        var ok = false;
        var detail = "";
        try
        {
            var line = RgssAudit.BuildLine("action", "0123456789abcdef", "overlay:modifier:button",
                action: "gold_add_10000", evalRc: 0, result: "ok", probeVersion: "0550fe354f4b", pid: 1234,
                stateDigest: "deadbeef", note: "n");
            using var doc = System.Text.Json.JsonDocument.Parse(line);
            var r = doc.RootElement;
            ok = r.GetProperty("schema").GetInt32() == 1
                 && r.GetProperty("family").GetString() == "rgss"
                 && r.GetProperty("transport").GetString() == "remote-thread-hmac-sha256"
                 && r.GetProperty("sessionId").GetString() == "0123456789abcdef"
                 && r.GetProperty("kind").GetString() == "action"
                 && r.GetProperty("initiator").GetString() == "overlay:modifier:button"
                 && r.GetProperty("action").GetString() == "gold_add_10000"
                 && r.GetProperty("evalRc").GetInt32() == 0
                 && r.GetProperty("result").GetString() == "ok"
                 && r.GetProperty("probeVersion").GetString() == "0550fe354f4b"
                 && r.GetProperty("stateDigest").GetString() == "deadbeef"
                 && !line.Contains("sessionKey", StringComparison.Ordinal)
                 && !line.Contains("\"token\"", StringComparison.Ordinal)
                 && !line.Contains("\"script\"", StringComparison.Ordinal)
                 && !line.Contains("\"ruby\"", StringComparison.Ordinal);
            detail = $"len={line.Length} schema=1 session=0123456789abcdef noSecrets={ok}";
        }
        catch (Exception ex) { detail = ex.GetType().Name + ": " + ex.Message; }
        Check("T2 RGSS审计：bridge-audit JSONL字段schema/family/transport/session/kind/initiator/action/evalRc/result且无密钥/token/脚本正文", ok, detail);
    }

    /// <summary>T2 stateDigest：相同真实状态稳定、任一字段变化即改变、Ok=false 为空。</summary>
    private static void TestRgssStateDigest()
    {
        var ok = false;
        var detail = "";
        try
        {
            var s1 = new RuntimeModifierState
            {
                Ok = true, InGame = true, Gold = 10000, God = true, Wall = false, NoEncounter = false,
                Speed = 2, MapId = 3, MapName = "冒険者ギルド", PlayerX = 20, PlayerY = 9, ModifiedCount = 2,
            };
            var s1b = new RuntimeModifierState
            {
                Ok = true, InGame = true, Gold = 10000, God = true, Wall = false, NoEncounter = false,
                Speed = 2, MapId = 3, MapName = "冒険者ギルド", PlayerX = 20, PlayerY = 9, ModifiedCount = 2,
            };
            var s2 = new RuntimeModifierState
            {
                Ok = true, InGame = true, Gold = 10001, God = true, Wall = false, NoEncounter = false,
                Speed = 2, MapId = 3, MapName = "冒険者ギルド", PlayerX = 20, PlayerY = 9, ModifiedCount = 2,
            };
            var s3 = new RuntimeModifierState { Ok = false };
            var d1 = RgssAudit.StateDigest(s1);
            var d1b = RgssAudit.StateDigest(s1b);
            var d2 = RgssAudit.StateDigest(s2);
            var d3 = RgssAudit.StateDigest(s3);
            var d4 = RgssAudit.StateDigest(null);
            ok = d1.Length == 64 && d1 == d1b && d1 != d2 && d3.Length == 0 && d4.Length == 0;
            detail = $"len={d1.Length} stable={d1 == d1b} changed={d1 != d2} emptyWhenNotOk={d3.Length == 0 && d4.Length == 0}";
        }
        catch (Exception ex) { detail = ex.GetType().Name + ": " + ex.Message; }
        Check("T2 RGSS审计：stateDigest 同状态稳定/状态变化改变/Ok=false为空", ok, detail);
    }

    /// <summary>T2 Stage 1：4MB 轮转与写失败吞掉（用隔离临时目录，不触碰真实 logs/bridge-audit.jsonl）。</summary>
    private static void TestRgssAuditRobustness()
    {
        var rotateOk = false;
        var rotateDetail = "";
        var failOk = false;
        var failDetail = "";
        var root = "";
        try
        {
            root = Path.Combine(AppPaths.DataDir, "tmp", "rgss-audit-selftest-" + Guid.NewGuid().ToString("N"));
            var logs = Path.Combine(root, "logs");
            Directory.CreateDirectory(logs);
            var file = Path.Combine(logs, RgssAudit.FileName);
            File.WriteAllBytes(file, new byte[RgssAudit.RotateBytes]); // 预置 4MB 旧审计，触发轮转
            RgssAudit.WriteTo(logs, "action", "selftest", "selftest:rotate", action: "rotate_probe", evalRc: 0, result: "ok");
            var rotated = File.Exists(file + ".1") && new FileInfo(file + ".1").Length == RgssAudit.RotateBytes;
            var lines = File.Exists(file) ? File.ReadAllLines(file) : Array.Empty<string>();
            var parsed = false;
            if (lines.Length == 1)
            {
                using var doc = System.Text.Json.JsonDocument.Parse(lines[0]);
                parsed = doc.RootElement.GetProperty("action").GetString() == "rotate_probe"
                         && doc.RootElement.GetProperty("sessionId").GetString() == "selftest";
            }
            rotateOk = rotated && lines.Length == 1 && parsed;
            rotateDetail = $"rotated={rotated} rotatedBytes={(File.Exists(file + ".1") ? new FileInfo(file + ".1").Length : -1)} newLines={lines.Length} action=rotate_probe";

            // 写失败注入：把 logs 目录路径设为一个已存在的文件，Directory.CreateDirectory 抛 IOException，必须被吞掉。
            var blocker = Path.Combine(root, "blocker");
            File.WriteAllText(blocker, "x");
            var threw = false;
            try { RgssAudit.WriteTo(Path.Combine(blocker, "logs"), "attach", "selftest", "selftest:fail", result: "ok"); }
            catch { threw = true; }
            failOk = !threw && File.Exists(blocker);
            failDetail = $"threw={threw} blockerPreserved={File.Exists(blocker)}";
        }
        catch (Exception ex)
        {
            rotateDetail = ex.GetType().Name + ": " + ex.Message;
            failDetail = ex.GetType().Name + ": " + ex.Message;
        }
        finally
        {
            try { if (root.Length > 0 && Directory.Exists(root)) Directory.Delete(root, true); } catch { }
        }
        Check("T2 RGSS审计：4MB轮转生成.1且新文件仅一行新事件", rotateOk, rotateDetail);
        Check("T2 RGSS审计：日志目录不可建时写失败不抛出、不影响主流程", failOk, failDetail);
    }
}
