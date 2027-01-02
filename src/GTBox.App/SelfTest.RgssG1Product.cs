using System.IO;
using System.Text;
using System.Text.Json;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Injection;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>
    /// M4-2 产品 G1 接线纯逻辑自测：环境开关、G1InitV2 配置布局、动作→固定命令映射（D8）、D14 回退策略、
    /// D16 审计 sink（transport=g1-named-pipe，只记 sid/seq/action/code/ok/stateDigest，无状态原文/地图名/敏感字段）、
    /// G1 状态 → RuntimeModifierState 映射。不加载 x86 探针/不启动游戏进程（真机由 H G1 ON 灰度覆盖）。
    /// </summary>
    private static void TestRgssG1Product()
    {
        // 1) D13 环境变量口径（仅精确 "1" 启用；只读一次由 Lazy 实现）
        var envOk = RgssG1Mode.IsEnabledValue("1") && !RgssG1Mode.IsEnabledValue(null) && !RgssG1Mode.IsEnabledValue("")
                    && !RgssG1Mode.IsEnabledValue("0") && !RgssG1Mode.IsEnabledValue("true") && !RgssG1Mode.IsEnabledValue(" 1");
        Check("M4-2 G1 开关：GTBOX_RGSS_G1 仅精确 \"1\" 启用（其余 OFF）", envOk, "value='1' only");

        // 2) G1InitV2 配置布局（1092B）
        var cfgOk = false; var cfgDetail = "";
        try
        {
            var sid = Enumerable.Range(0, 16).Select(i => (byte)i).ToArray();
            var key = Enumerable.Range(0, 32).Select(i => (byte)(255 - i)).ToArray();
            const string pipe = "GTBox.Probe.0123456789abcdef.0123456789abcdef";
            const string statePath = @"C:\Temp\gtbox-g1-state.json";
            var cfg = RgssG1Client.BuildConfigV2(pipe, sid, key, statePath);
            static uint U32(byte[] b, int off) => BitConverter.ToUInt32(b, off);
            static ushort U16(byte[] b, int off) => BitConverter.ToUInt16(b, off);
            var pipeBack = new string(Enumerable.Range(0, pipe.Length).Select(i => (char)U16(cfg, 8 + i * 2)).ToArray());
            var stateBack = new string(Enumerable.Range(0, statePath.Length).Select(i => (char)U16(cfg, 572 + i * 2)).ToArray());
            var sidBack = cfg.AsSpan(524, 16).SequenceEqual(sid);
            var keyBack = cfg.AsSpan(540, 32).SequenceEqual(key);
            var rejected = 0;
            void ExpectThrow(Action a) { try { a(); } catch (ArgumentException) { rejected++; } }
            var sidBad = new byte[8];
            ExpectThrow(() => RgssG1Client.BuildConfigV2(pipe, sidBad, key, statePath));
            ExpectThrow(() => RgssG1Client.BuildConfigV2(pipe, sid, new byte[16], statePath));
            ExpectThrow(() => RgssG1Client.BuildConfigV2(pipe, sid, key, new string('x', 256)));
            ExpectThrow(() => RgssG1Client.BuildConfigV2("bad pipe", sid, key, statePath));
            ExpectThrow(() => RgssG1Client.BuildConfigV2(new string('p', 256), sid, key, statePath));
            ExpectThrow(() => RgssG1Client.BuildConfigV2(pipe, sid, key, ""));
            cfgOk = cfg.Length == RgssG1Client.ConfigSize && cfg.Length == 1092 &&
                    U32(cfg, 0) == 0x31475447 && U32(cfg, 4) == 2 && U32(cfg, 1088) == 0 &&
                    U32(cfg, 8 + 512) == pipe.Length && U32(cfg, 572 + 512) == statePath.Length &&
                    pipeBack == pipe && stateBack == statePath && sidBack && keyBack && rejected == 6;
            cfgDetail = $"len={cfg.Length} magic=0x{U32(cfg, 0):X8} ver={U32(cfg, 4)} pipeLen={U32(cfg, 8 + 512)} stateLen={U32(cfg, 572 + 512)} rejected={rejected}";
        }
        catch (Exception ex) { cfgDetail = ex.GetType().Name + ": " + ex.Message; }
        Check("M4-2 G1InitV2 配置：1092B/magic GTG1/Version=2/PipeName/Sid16/Key32/StatePath/Flags=0 布局与越界拒绝", cfgOk, cfgDetail);

        // 3) D8 动作 → 固定命令映射
        var mapOk = true; var mapDetail = new List<string>();
        (string action, string cmd, string args)[] good =
        {
            (RgssModifier.ActionGoldAdd10000, RgssG1Commands.GoldAdd10000, ""),
            (RgssModifier.ActionToggleGod, RgssG1Commands.ToggleGod, ""),
            (RgssModifier.ActionToggleWall, RgssG1Commands.ToggleWall, ""),
            (RgssModifier.ActionToggleNoEncounter, RgssG1Commands.ToggleNoEncounter, ""),
            (RgssModifier.ActionRestoreAll, RgssG1Commands.RestoreAll, ""),
            (RgssModifier.ActionSpeedPrefix + "2", RgssG1Commands.SpeedSet, "2"),
            (RgssModifier.ActionSpeedPrefix + "4", RgssG1Commands.SpeedSet, "4"),
        };
        foreach (var (action, cmd, args) in good)
        {
            var ok = RgssG1ActionMap.TryMap(action, out var c, out var a, out var label)
                     && c == cmd && a == args && RgssG1Commands.TryValidate(c, a, out _, out var code) && code == BridgeErrorCodes.Ok && label.Length > 0;
            if (!ok) { mapOk = false; mapDetail.Add("bad:" + action); }
        }
        foreach (var bad in new[] { RgssModifier.ActionSpeedPrefix + "1", RgssModifier.ActionSpeedPrefix + "3", RgssModifier.ActionSpeedPrefix + "0", "arbitrary_eval", "" })
            if (RgssG1ActionMap.TryMap(bad, out _, out _, out _)) { mapOk = false; mapDetail.Add("accepted:" + bad); }
        Check("M4-2 G1 动作映射：8 按钮→7 固定命令（D8 speed_set 仅 2/4；1×/3×/任意 Ruby 拒绝）", mapOk, mapDetail.Count == 0 ? "7 valid + 5 rejected" : string.Join(";", mapDetail));

        // 4) D14 回退策略（探针 G1ModeUsed 锁：只有未调用/探针 -2100 拒绝配置才回退）
        var fbOk = RgssG1FallbackPolicy.Allow(null) && RgssG1FallbackPolicy.Allow(-2100)
                   && !RgssG1FallbackPolicy.Allow(-2103) && !RgssG1FallbackPolicy.Allow(-2104)
                   && !RgssG1FallbackPolicy.Allow(-2105) && !RgssG1FallbackPolicy.Allow(-2106)
                   && !RgssG1FallbackPolicy.Allow(-2110) && !RgssG1FallbackPolicy.Allow(-2111)
                   && !RgssG1FallbackPolicy.Allow(-2112) && !RgssG1FallbackPolicy.Allow(-2019)
                   && !RgssG1FallbackPolicy.Allow(0);
        Check("M4-2 G1 回退策略（D14）：仅 null/-2100 允许 legacy 回退；-2103/-2104/-2106/-2110/-2111/-2112/其它一律不回退", fbOk, "allow={null,-2100}");

        // 4b) Round418 验收故障注入表（仅 env 触发；只促失败/回退）
        var faultsOk = true; var faultsDetail = new List<string>();
        void ExpectFault(string? fault, bool handled, bool fallback, int? rc)
        {
            var handledActual = RgssG1Fault.TryApply(fault, out var r);
            var ok = handledActual == handled && (!handled || (r.FallbackAllowed == fallback && r.InitRc == rc));
            if (!ok) { faultsOk = false; faultsDetail.Add($"bad:{fault ?? "<null>"} handled={handledActual} fb={r.FallbackAllowed} rc={r.InitRc}"); }
        }
        ExpectFault("preinit", true, true, null);
        ExpectFault("cfg", true, true, -2100);
        ExpectFault("2110", true, false, -2110);
        ExpectFault("2111", true, false, -2111);
        ExpectFault("2112", true, false, -2112);
        ExpectFault(null, false, false, null);
        ExpectFault("", false, false, null);
        ExpectFault("junk", false, false, null);
        Check("M4-3 G1 故障注入表（Round418）：preinit/cfg(=-2100) 允许回退；2110/2111/2112 不回退；未设置/未知值不改变正常路径", faultsOk, faultsDetail.Count == 0 ? "8 cases" : string.Join(";", faultsDetail));

        // 5) D16 审计 sink：transport=g1-named-pipe、kind 映射、seq/code/ok/stateDigest、无状态原文/地图名/key
        var auditOk = false; var auditDetail = "";
        var dir = Path.Combine(Path.GetTempPath(), "gtbox-g1sink-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            var sink = new RgssAuditG1Sink(dir, () => "2caca19369a7", () => 4242);
            var sid = "0123456789abcdef0123456789abcdef";
            sink.Write(new RgssG1AuditEvent { SessionId = sid, Kind = "g1_attach", Result = "connected", Ok = true, Code = "ok" });
            sink.Write(new RgssG1AuditEvent { SessionId = sid, Kind = "g1_ping", Result = "ok", Ok = true, Code = "ok", Seq = 1 });
            sink.Write(new RgssG1AuditEvent { SessionId = sid, Kind = "g1_capabilities", Result = "ok", Ok = true, Code = "ok", Seq = 2 });
            sink.Write(new RgssG1AuditEvent { SessionId = sid, Kind = "g1_action", Action = RgssG1Commands.ToggleGod, Result = "ok", Ok = true, Code = "ok", Seq = 3 });
            sink.Write(new RgssG1AuditEvent { SessionId = sid, Kind = "g1_state", Action = RgssG1Commands.StateRead, Result = "ok", Ok = true, Code = "ok", Seq = 4, StateDigest = new string('a', 64) });
            sink.Write(new RgssG1AuditEvent { SessionId = sid, Kind = "g1_stop", Result = "disposed", Ok = true, Code = "ok" });
            sink.Write(new RgssG1AuditEvent { SessionId = sid, Kind = "g1_fail", Action = "command", Result = "fail", Ok = false, Code = "timeout", Seq = 5, Note = "TimeoutException" });
            var lines = File.ReadAllLines(Path.Combine(dir, RgssAudit.FileName), Encoding.UTF8);
            var docs = lines.Select(l => JsonDocument.Parse(l).RootElement.Clone()).ToArray();
            var kinds = docs.Select(d => d.GetProperty("kind").GetString()).ToArray();
            var allTransport = docs.All(d => d.GetProperty("transport").GetString() == "g1-named-pipe");
            var actionRow = docs[3];
            var stateRow = docs[4];
            var failRow = docs[6];
            var raw = string.Join("\n", lines);
            auditOk = docs.Length == 7 && allTransport &&
                      kinds.SequenceEqual(new[] { "attach", "ping", "capabilities", "action", "state", "stop", "fail" }) &&
                      actionRow.GetProperty("action").GetString() == "toggle_god" && actionRow.GetProperty("seq").GetInt64() == 3 &&
                      actionRow.GetProperty("ok").GetBoolean() && actionRow.GetProperty("code").GetString() == "ok" &&
                      actionRow.GetProperty("probeVersion").GetString() == "2caca19369a7" && actionRow.GetProperty("pid").GetInt32() == 4242 &&
                      stateRow.GetProperty("stateDigest").GetString() == new string('a', 64) &&
                      !failRow.GetProperty("ok").GetBoolean() && failRow.GetProperty("code").GetString() == "timeout" && failRow.GetProperty("note").GetString() == "TimeoutException" &&
                      !raw.Contains("nonce", StringComparison.OrdinalIgnoreCase) && !raw.Contains("\"mac\"", StringComparison.OrdinalIgnoreCase) &&
                      !raw.Contains("\"payload\"", StringComparison.OrdinalIgnoreCase) && !raw.Contains("mapName", StringComparison.OrdinalIgnoreCase) &&
                      !raw.Contains("GodMode", StringComparison.OrdinalIgnoreCase);
            // 默认（legacy）审计行必须保持原 transport 且不带 G1 新增字段
            var legacyLine = RgssAudit.BuildLine("action", sid, "overlay:modifier:button", action: "gold_add_10000", evalRc: 0, stateDigest: "x");
            using var legacyDoc = JsonDocument.Parse(legacyLine);
            var legacyOk = legacyDoc.RootElement.GetProperty("transport").GetString() == RgssAudit.Transport &&
                           !legacyDoc.RootElement.TryGetProperty("seq", out _) && !legacyDoc.RootElement.TryGetProperty("ok", out _) && !legacyDoc.RootElement.TryGetProperty("code", out _);
            auditOk = auditOk && legacyOk;
            auditDetail = $"lines={docs.Length} kinds={string.Join(",", kinds)} g1Transport={allTransport} legacyDefault={legacyOk}";
        }
        catch (Exception ex) { auditDetail = ex.GetType().Name + ": " + ex.Message; }
        finally { try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { } }
        Check("M4-2 G1 审计 sink（D16）：g1_*→attach/ping/capabilities/action/state/stop/fail、transport=g1-named-pipe、seq/code/ok/probeVersion/pid/stateDigest、无敏感/原文；legacy 默认行不变", auditOk, auditDetail);

        // 6) G1 状态 → RuntimeModifierState 映射 + StateDigest 口径
        var stateMapOk = false;
        try
        {
            var state = new RgssG1State
            {
                Ok = true, InGame = true, Gold = 12345, God = true, Wall = true, NoEncounter = false, Speed = 4,
                MapId = 96, MapName = "D 标题", PlayerX = 1, PlayerY = 0, Modified = 3, ModifiedCount = 3, CheatModule = true,
            };
            var json = state.BuildJson();
            stateMapOk = RgssG1State.TryParseJson(json, out var parsed, out _) && parsed is not null;
            if (stateMapOk)
            {
                var st = RgssG1StateDigest.ToRuntimeModifierState(parsed!);
                stateMapOk = st.Ok && st.IsRgss && st.InGame && st.Gold == 12345 && st.God && st.Wall && !st.NoEncounter &&
                             st.Speed == 4 && st.GameSpeed == 4 && st.MapId == 96 && st.MapName == "D 标题" &&
                             st.PlayerX == 1 && st.PlayerY == 0 && st.ModifiedCount == 3 &&
                             RgssAudit.StateDigest(st).Length == 64 &&
                             RgssG1StateDigest.Compute(parsed!) == RgssAudit.StateDigest(st);
            }
        }
        catch { }
        Check("M4-2 G1 状态映射：state_read→RuntimeModifierState 字段一致且 StateDigest 与 RgssAudit.StateDigest 同口径", stateMapOk, "gold=12345 god/wall speed4 map96");
    }
}
