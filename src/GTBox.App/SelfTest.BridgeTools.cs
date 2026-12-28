using System.IO;
using System.Text;
using GTBox.Core.Injection;

namespace GTBox.App;

/// <summary>G1 规则文件加载与审计汇总自测（不依赖网络/引擎）。</summary>
public static partial class SelfTest
{
    private static void TestBridgeTools()
    {
        var dir = Path.Combine(Path.GetTempPath(), "gtbox-bridge-tools-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            var valid = "{\"commands\":[{\"name\":\"get_status\",\"enabled\":true,\"max_args_chars\":32,\"description\":\"状态\"},{\"name\":\"echo\",\"enabled\":false,\"max_args_chars\":0,\"description\":\"\"}]}";
            var validPath = Path.Combine(dir, "rules.json");
            File.WriteAllText(validPath, valid, new UTF8Encoding(true));
            var loadOk = BridgeCommandRules.TryLoadFile(validPath, out var loaded, out var loadErr) && loaded is not null &&
                         loaded.Rules.Count == 2 && loaded.TryGetEnabled("get_status", out var status) && status.MaxArgsChars == 32 &&
                         !loaded.TryGetEnabled("echo", out _);
            var missing = !BridgeCommandRules.TryLoadFile(Path.Combine(dir, "missing.json"), out _, out var missingErr) && missingErr == "file_missing";
            var tooLargePath = Path.Combine(dir, "too-large.json");
            File.WriteAllText(tooLargePath, valid + new string(' ', BridgeCommandRules.MaxRulesBytes), new UTF8Encoding(false));
            var tooLarge = !BridgeCommandRules.TryLoadFile(tooLargePath, out _, out var tooLargeErr) && tooLargeErr == "too_large";
            var badUtf8Path = Path.Combine(dir, "bad-utf8.json");
            File.WriteAllBytes(badUtf8Path, new byte[] { 0x7B, 0xFF, 0x7D });
            var badUtf8 = !BridgeCommandRules.TryLoadFile(badUtf8Path, out _, out var utf8Err) && utf8Err == "invalid_utf8";
            var badJsonPath = Path.Combine(dir, "bad-json.json");
            File.WriteAllText(badJsonPath, "{\"commands\":[],\"extra\":1}", new UTF8Encoding(false));
            var badJson = !BridgeCommandRules.TryLoadFile(badJsonPath, out _, out var jsonErr) && jsonErr == "unknown_field";
            var roundtrip = loaded is not null && BridgeCommandRules.TryParse(BridgeCommandRules.ToJson(loaded), out var again, out _) &&
                            again is not null && BridgeCommandRules.ToJson(again) == BridgeCommandRules.ToJson(loaded);
            Check("G1 规则文件加载：UTF-8 BOM/往返/缺失/超64KB/非法UTF-8/未知字段拒绝",
                loadOk && missing && tooLarge && badUtf8 && badJson && roundtrip,
                $"ok={loadOk} missing={missing}/{missingErr} large={tooLarge}/{tooLargeErr} utf8={badUtf8}/{utf8Err} json={badJson}/{jsonErr} rt={roundtrip}");
        }
        catch (Exception ex) { Check("G1 规则文件加载自测不崩", false, ex.GetType().Name + ": " + ex.Message); }
        finally { try { Directory.Delete(dir, true); } catch { } }

        try
        {
            var rows = new List<BridgeAuditRecord>
            {
                new() { TimestampUnixMs = 1000, Operation = "ping", Ok = true, Code = "ok", Sequence = 1, PayloadChars = 0 },
                new() { TimestampUnixMs = 2000, Operation = "command", Ok = false, Code = "forbidden", Sequence = 2, PayloadChars = 12 },
                new() { TimestampUnixMs = 3000, Operation = "apply_text", Ok = false, Code = "malformed_payload", Sequence = 3, PayloadChars = 27 },
                new() { TimestampUnixMs = 4000, Operation = "command", Ok = true, Code = "ok", Sequence = 4, PayloadChars = 31 },
            };
            var s = BridgeAuditLog.Summarize(rows);
            var empty = BridgeAuditLog.Summarize(Array.Empty<BridgeAuditRecord>());
            var ok = s.Records == 4 && s.Ok == 2 && s.Failed == 2 && s.Forbidden == 1 && s.Malformed == 1 &&
                     s.PayloadChars == 70 && s.MaxPayloadChars == 31 && s.FirstTimestampUnixMs == 1000 && s.LastTimestampUnixMs == 4000 &&
                     s.ByOperation["command"] == 2 && s.ByOperation["ping"] == 1 && s.ByOperation["apply_text"] == 1 &&
                     s.ByCode["ok"] == 2 && s.ByCode["forbidden"] == 1 && s.ByCode["malformed_payload"] == 1 &&
                     empty.Records == 0 && empty.PayloadChars == 0 && empty.FirstTimestampUnixMs == 0 && empty.ByOperation.Count == 0;
            Check("G1 桥审计汇总：成功/失败/forbidden/malformed/payload总量与峰值/按op与code计数/空集", ok,
                $"records={s.Records} ok={s.Ok} fail={s.Failed} forbidden={s.Forbidden} malformed={s.Malformed} chars={s.PayloadChars} max={s.MaxPayloadChars} ops={s.ByOperation.Count}");
        }
        catch (Exception ex) { Check("G1 桥审计汇总自测不崩", false, ex.GetType().Name + ": " + ex.Message); }
    }
}
