using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using GTBox.Core;
using GTBox.Core.Engines;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>
    /// T2 RGSS 注入探针产品资产自测（M4-1 产品化，1.89.18）：锁定内嵌 32 位探针为 RGSS300/RGSS301/RGSS302 双库版本、
    /// 9 个 PE 导出（旧 5 导出 + G1 4 导出）、无硬编码磁盘脚本路径、无 GTBOX_G1_TEST 测试钩子，
    /// 且内嵌 G1InitV2 握手后自动执行的固定 GTBoxCheats 初始化脚本（纯 ASCII、根命名空间、幂等保护）。
    /// 注意：本 selftest 是 x64 进程，不能加载 32 位 DLL 执行其导出；导出可调用性由实验 FPC 测试/受控冒烟覆盖。
    /// </summary>
    private const string ExpectedRgssProbeSha256 = "2caca19369a71da035be910dd66aa3a494fef7f4ef149449d78ce339cf1022a8";
    private static readonly string[] ExpectedRgssProbeExports =
    {
        "GTBoxAgentProcess", "GTBoxRgssAuthInit", "GTBoxRgssDisable", "GTBoxRgssG1Init", "GTBoxRgssG1InitV2",
        "GTBoxRgssG1IsStub", "GTBoxRgssG1Stop", "GTBoxRgssRun", "GTBoxRgssRunAuth",
    };

    /// <summary>从 PE32 导出表读出全部导出名（仅用于内嵌探针静态断言；解析失败返回空表）。</summary>
    private static List<string> ReadRgssProbeExports(byte[] b)
    {
        var list = new List<string>();
        try
        {
            if (b.Length < 0x100) return list;
            var pe = BitConverter.ToInt32(b, 0x3C);
            if (pe <= 0 || pe + 0x100 > b.Length || BitConverter.ToUInt16(b, pe) != 0x4550) return list;
            var nsec = BitConverter.ToUInt16(b, pe + 6);
            var opt = pe + 24;
            if (BitConverter.ToUInt16(b, opt) != 0x10B) return list; // 仅 PE32
            var secTable = opt + BitConverter.ToUInt16(b, pe + 20);
            int R2O(int rva)
            {
                for (var i = 0; i < nsec; i++)
                {
                    var o = secTable + i * 40;
                    if (o + 40 > b.Length) return -1;
                    var vsize = BitConverter.ToInt32(b, o + 8);
                    var va = BitConverter.ToInt32(b, o + 12);
                    var rsize = BitConverter.ToInt32(b, o + 16);
                    var rptr = BitConverter.ToInt32(b, o + 20);
                    if (rva >= va && rva < va + Math.Max(vsize, rsize)) return rptr + (rva - va);
                }
                return -1;
            }
            var expRva = BitConverter.ToInt32(b, opt + 96);
            if (expRva == 0) return list;
            var eo = R2O(expRva);
            if (eo < 0 || eo + 40 > b.Length) return list;
            var nnames = BitConverter.ToInt32(b, eo + 24);
            var namesRva = BitConverter.ToInt32(b, eo + 32);
            var namesOff = R2O(namesRva);
            if (namesOff < 0 || nnames < 0 || nnames > 512 || namesOff + nnames * 4 > b.Length) return list;
            for (var i = 0; i < nnames; i++)
            {
                var nr = BitConverter.ToInt32(b, namesOff + i * 4);
                var no = R2O(nr);
                if (no < 0 || no >= b.Length) continue;
                var e = no;
                while (e < b.Length && b[e] != 0 && e - no < 256) e++;
                if (e > no) list.Add(System.Text.Encoding.ASCII.GetString(b, no, e - no));
            }
        }
        catch { }
        return list;
    }

    private static void TestRgssProbeBuild()
    {
        try
        {
            using var s = typeof(SelfTest).Assembly.GetManifestResourceStream("GTBoxRgssProbe32.dll");
            if (s is null)
            {
                Check("RGSS探针：内嵌 GTBoxRgssProbe32.dll 存在（32位/双库/9导出/无硬编码路径）", false, "内嵌资源缺失");
                Check("RGSS探针 M4产品资产：去GTBOX_G1_TEST钩子+固定GTBoxCheats初始化+哈希锁定", false, "内嵌资源缺失");
                return;
            }
            var bytes = new byte[s.Length];
            s.ReadExactly(bytes);
            var text = System.Text.Encoding.ASCII.GetString(bytes);
            var peOff = bytes.Length >= 0x40 ? BitConverter.ToInt32(bytes, 0x3C) : 0;
            var machine = peOff > 0 && peOff + 6 <= bytes.Length ? BitConverter.ToUInt16(bytes, peOff + 4) : (ushort)0;
            var sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            var exports = ReadRgssProbeExports(bytes);
            var exportsOk = exports.Count == ExpectedRgssProbeExports.Length && ExpectedRgssProbeExports.All(e => exports.Contains(e));
            var legacyOk = machine == 0x14C && bytes.Length >= 30000 &&
                           text.Contains("RGSS300.dll", StringComparison.Ordinal) &&
                           text.Contains("RGSS301.dll", StringComparison.Ordinal) &&
                           text.Contains("RGSS302.dll", StringComparison.Ordinal) &&
                           text.Contains("GTBoxRgssRun", StringComparison.Ordinal) &&
                           text.Contains("GTBoxRgssAuthInit", StringComparison.Ordinal) &&
                           text.Contains("GTBoxRgssRunAuth", StringComparison.Ordinal) &&
                           text.Contains("GTBoxRgssDisable", StringComparison.Ordinal) &&
                           text.Contains("GTBoxAgentProcess", StringComparison.Ordinal) &&
                           exportsOk &&
                           !text.Contains("_archive-20261229", StringComparison.Ordinal) &&
                           !text.Contains("rgss_eval.txt", StringComparison.Ordinal);
            Check("RGSS探针：内嵌32位/双库(RGSS300/301/302)/9导出(旧5+G1四导出)/无硬编码路径", legacyOk,
                $"machine=0x{machine:X} size={bytes.Length} exports={exports.Count} [{string.Join(",", exports)}] rgss300={text.Contains("RGSS300.dll")} rgss301={text.Contains("RGSS301.dll")} archivePath={text.Contains("_archive-20261229")}");
            var m4Ok = bytes.Length == 239616 && sha == ExpectedRgssProbeSha256 &&
                       text.Contains("GTBoxRgssG1InitV2", StringComparison.Ordinal) &&
                       text.Contains("GTBoxRgssG1IsStub", StringComparison.Ordinal) &&
                       !text.Contains("GTBOX_G1_TEST", StringComparison.Ordinal) &&
                       text.Contains("module ::GTBoxCheats", StringComparison.Ordinal) &&
                       text.Contains("defined?(::GTBoxCheats)", StringComparison.Ordinal) &&
                       text.Contains("alias gtbox_real_move_speed real_move_speed", StringComparison.Ordinal);
            Check("RGSS探针 M4产品资产：去GTBOX_G1_TEST钩子+内嵌固定GTBoxCheats初始化(ASCII/根命名空间/幂等)+DLL哈希锁定", m4Ok,
                $"size={bytes.Length} sha256={sha[..16]}… g1Exports={text.Contains("GTBoxRgssG1InitV2")} hooksRemoved={!text.Contains("GTBOX_G1_TEST")} fixedScript={text.Contains("module ::GTBoxCheats")}");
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
