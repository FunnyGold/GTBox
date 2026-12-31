using System.IO;
using System.Reflection;
using GTBox.Core;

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
                 && !line.Contains("sessionKey", StringComparison.Ordinal)
                 && !line.Contains("\"token\"", StringComparison.Ordinal)
                 && !line.Contains("\"script\"", StringComparison.Ordinal)
                 && !line.Contains("\"ruby\"", StringComparison.Ordinal);
            detail = $"len={line.Length} schema=1 session=0123456789abcdef noSecrets={ok}";
        }
        catch (Exception ex) { detail = ex.GetType().Name + ": " + ex.Message; }
        Check("T2 RGSS审计：bridge-audit JSONL字段schema/family/transport/session/kind/initiator/action/evalRc/result且无密钥/token/脚本正文", ok, detail);
    }
}
