using System.Text.Json;
using GTBox.Core.Runtime;

static void Assert(bool ok, string what) { if (!ok) throw new Exception("FAIL: " + what); Console.WriteLine("PASS " + what); }

// 1) 旧回执缺 missTotal/topMisses：仍可解析，新字段默认 0/空，旧字段原样保留
var oldRaw = "{\"installed\":true,\"enabled\":true,\"hits\":7,\"misses\":3,\"canvasHits\":2,\"canvasMisses\":1,\"templateMisses\":4}";
Assert(RuntimeInjectionReceipt.TryParseStats(oldRaw, out var s1, out _), "旧回执(无新字段)可解析");
Assert(s1.Installed && s1.Hits == 7 && s1.Misses == 3 && s1.CanvasHits == 2 && s1.CanvasMisses == 1 && s1.TemplateMisses == 4, "旧字段全部保留");
Assert(s1.MissTotal == 0 && s1.TopMisses.Count == 0, "缺字段时 MissTotal=0 / TopMisses 空");

// 2) 新回执：55 条样本只取前 50；text 截断 160；count 支持数字/字符串；缺 source 回退 sources[0]；坏条目跳过
var items = new List<string>();
for (int i = 0; i < 55; i++)
{
    if (i == 0) items.Add("{\"text\":\"" + new string('A', 200) + "\",\"count\":\"3\",\"source\":\"attr-title\",\"sources\":[\"attr-title\",\"dom-text\"]}");
    else if (i == 1) items.Add("{\"text\":\"Canvas only\",\"count\":2,\"sources\":[\"canvas-fill\"]}");
    else if (i == 2) items.Add("{\"text\":\"   \",\"count\":9,\"source\":\"dom-text\"}");
    else if (i == 3) items.Add("42");
    else items.Add("{\"text\":\"msg " + i + "\",\"count\":" + (i % 4 + 1) + ",\"source\":\"dom-text\"}");
}
var newRaw = "{\"installed\":true,\"enabled\":true,\"missTotal\":1234567890123,\"topMisses\":[" + string.Join(",", items) + "]}";
Assert(RuntimeInjectionReceipt.TryParseStats(newRaw, out var s2, out _), "新回执含 topMisses 可解析");
Assert(s2.MissTotal == 1234567890123L, "大 missTotal(long) 保留");
Assert(s2.TopMisses.Count == 50, "topMisses 最多取 50 条");
Assert(s2.TopMisses[0].Text.Length == 160 && s2.TopMisses[0].Count == 3 && s2.TopMisses[0].Source == "attr-title", "首条 text 截断160/count=3/source 保留");
Assert(s2.TopMisses[0].Sources.Count == 2 && s2.TopMisses[0].Sources[1] == "dom-text", "sources 保留各来源");
Assert(s2.TopMisses[1].Text == "Canvas only" && s2.TopMisses[1].Source == "canvas-fill" && s2.TopMisses[1].Count == 2, "缺 source 时回退 sources[0]");
Assert(s2.TopMisses[2].Text == "msg 4", "空白 text 与坏条目被跳过");
Assert(s2.TopMisses.All(m => m.Text.Length > 0 && m.Text.Length <= 160 && m.Count >= 1), "所有样本字段安全");

// 3) 二次 JSON 字符串包装（WebView2 风格）仍可解析
var wrapped = JsonSerializer.Serialize(newRaw);
Assert(RuntimeInjectionReceipt.TryParseStats(wrapped, out var s3, out _) && s3.MissTotal == 1234567890123L && s3.TopMisses.Count == 50, "双层 JSON 字符串包装可解析");

// 4) topMisses 类型错误/缺字段不抛异常
Assert(RuntimeInjectionReceipt.TryParseStats("{\"installed\":true,\"missTotal\":5,\"topMisses\":\"oops\"}", out var s4, out _) && s4.MissTotal == 5 && s4.TopMisses.Count == 0, "topMisses 非数组时安全降级为空");
Assert(RuntimeInjectionReceipt.TryParseStats("{\"installed\":true}", out var s5, out _) && s5.MissTotal == 0 && s5.TopMisses.Count == 0, "仅 installed 的最小旧回执兼容");
Assert(!RuntimeInjectionReceipt.TryParseStats("\"not-json\"", out _, out _), "坏 JSON 仍返回 false");

// 5) STJ camelCase 反序列化兼容（MissDiagnostic 属性标注 JsonPropertyName）
var one = JsonSerializer.Deserialize<MissDiagnostic>("{\"text\":\"Hello unseen line\",\"count\":4,\"source\":\"dom-text\",\"sources\":[\"dom-text\",\"attr-alt\"]}");
Assert(one is not null && one.Text == "Hello unseen line" && one.Count == 4 && one.Source == "dom-text" && one.Sources.Count == 2, "System.Text.Json camelCase 反序列化 MissDiagnostic");
var back = JsonSerializer.Serialize(one);
Assert(back.Contains("\"text\":\"Hello unseen line\"") && back.Contains("\"count\":4") && back.Contains("\"source\":\"dom-text\""), "MissDiagnostic 序列化为 camelCase");
Console.WriteLine("ALL CSHARP PARSE CHECKS PASSED");
