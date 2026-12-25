using System.Text.Json;
using GTBox.Core.Models;
using GTBox.Core.Runtime;
using GTBox.Core.Translation;

int pass = 0, total = 0;
void Check(bool ok, string name, string detail = "")
{
    total++;
    if (ok) { pass++; Console.WriteLine("PASS " + name); }
    else Console.WriteLine("FAIL " + name + (detail.Length > 0 ? " :: " + detail : ""));
}
Segment T(string orig, string trans, string loc = "js-tpl:0", string kind = "runtime-template") => new() { File = "a.js", Locator = loc, Original = orig, Translated = trans, Kind = kind };
var segs = new List<Segment>
{
    new() { File = "a.js", Locator = "js:0", Original = "Start Game", Translated = "开始游戏", Kind = "runtime" },
    T("You need an axe to ⟦0⟧. Bram the blacksmith in Willowbrook forges one.", "你需要一把斧头才能⟦0⟧。铁匠Bram为你打造。", "js-tpl:1"),
    T("Feed ⟦0⟧ Bag ⟦1⟧/10⟦2⟧", "饲料 ⟦0⟧ 背包 ⟦1⟧/10⟦2⟧", "js-tpl:2"),
    T("Missing ⟦0⟧ ⟦1⟧", "缺 ⟦0⟧", "bad-missing"),
    T("Bad ⟦0⟧ ⟦1⟧", "坏 ⟦0⟧ ⟦0⟧", "bad-dup"),
    T("Extra ⟦0⟧", "多 ⟦0⟧ ⟦1⟧", "bad-extra"),
    T("Skip ⟦1⟧", "跳 ⟦1⟧", "bad-index"),
    T("Broken ⟦0⟧", "断 ⟦0⟧ ⟦", "bad-bracket"),
    T("Too ⟦0⟧ ⟦1⟧ ⟦2⟧ ⟦3⟧ ⟦4⟧ ⟦5⟧ ⟦6⟧ ⟦7⟧ ⟦8⟧", "多 ⟦0⟧⟦1⟧⟦2⟧⟦3⟧⟦4⟧⟦5⟧⟦6⟧⟦7⟧⟦8⟧", "bad-nine"),
    T("Long ⟦0⟧ " + new string('a', 1300), "长 ⟦0⟧", "bad-long"),
    T("Same ⟦0⟧", "Same ⟦0⟧", "bad-same"),
    T("You need an axe to ⟦0⟧. Bram the blacksmith in Willowbrook forges one.", "第二份 ⟦0⟧", "bad-dup-template"),
    T("Pure 〈x〉", "纯 〈x〉", "bad-wide"),
};
var d = RuntimeDictionary.FromSegments(segs);
Check(d.Count == 1 && d.Entries.ContainsKey("Start Game") && !d.Entries.ContainsKey("You need an axe to ⟦0⟧. Bram the blacksmith in Willowbrook forges one.") && d.RawEntries.Count == 1, "模板不进 _map/_rawMap，普通整句词典保持", $"count={d.Count} raw={d.RawEntries.Count}");
Check(d.TemplateRules.Count == 2 && d.TemplateRules.All(t => !t.Original.Contains("Bad ") && !t.Original.Contains("Missing ") && !t.Original.Contains("Extra ") && !t.Original.Contains("Skip ")), "缺失/重复/多余/跳号/长/9占位/同文/重复模板被拒绝", string.Join("|", d.TemplateRules.Select(t => t.Original)));
Check(d.RejectedTemplates == 10, "RejectedTemplates 诊断计数=10", d.RejectedTemplates.ToString());
Check(d.TemplateRules[0].PlaceholderCount == 1 && d.TemplateRules[1].PlaceholderCount == 3 && d.TemplateRules[0].Id == "a.js|js-tpl:1", "占位计数与 File+Locator Id 诊断");
var json = d.ToJsonTemplates();
using var doc = JsonDocument.Parse(json);
Check(doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() == 2 && doc.RootElement[0].TryGetProperty("original", out _) && doc.RootElement[0].TryGetProperty("translated", out _), "ToJsonTemplates 输出 [{original,translated}]", json);
var dictJson = d.ToJson();
Check(!dictJson.Contains("⟦") && dictJson.Contains("Start Game"), "普通 ToJson 不含模板标记", dictJson);
var script = RuntimeInjection.BuildScript(d, false);
Check(script.Contains("rawTemplates = [") && script.Contains("⟦0⟧") && script.Contains("templateHits"), "BuildScript(dict) 注入 templatesJson/新脚本");
var compat = RuntimeInjection.BuildScript("{}", "{}", false);
Check(compat.Contains("rawTemplates = []") && compat.Contains("templateHits"), "BuildScript(string,string,bool) 旧3参兼容 templates=[]");
var explicitTemplates = RuntimeInjection.BuildScript("{}", "{}", false, "[{\"original\":\"A ⟦0⟧\",\"translated\":\"甲 ⟦0⟧\"}]");
Check(explicitTemplates.Contains("甲 ⟦0⟧"), "BuildScript 第4参显式模板 JSON");
var mv = MvMzInjector.BuildScript(d);
Check(mv.Contains("rawTemplates = [") && mv.Contains("⟦0⟧"), "MvMzInjector.BuildScript(dict) 透传模板");
Check(TemplatePlaceholderGuard.IsValid("Feed ⟦0⟧ Bag ⟦1⟧/10⟦2⟧", "饲料 ⟦2⟧ 背包 ⟦0⟧/10⟦1⟧"), "占位校验：编号集合相同乱序允许");
Check(!TemplatePlaceholderGuard.IsValid("Feed ⟦0⟧ Bag ⟦1⟧/10⟦2⟧", "饲料 ⟦0⟧ 背包 ⟦0⟧/10⟦1⟧"), "占位校验：重复⟦0⟧拒绝");
Check(!TemplatePlaceholderGuard.IsValid("Feed ⟦0⟧ Bag ⟦1⟧/10⟦2⟧", "饲料 ⟦0⟧ 背包 ⟦1⟧/10"), "占位校验：缺失⟦2⟧拒绝");
Check(!TemplatePlaceholderGuard.IsValid("Feed ⟦0⟧ Bag ⟦1⟧", "饲料 ⟦0⟧ 背包 ⟦1⟧ ⟦2⟧"), "占位校验：多⟦2⟧拒绝");
Check(!TemplatePlaceholderGuard.IsValid("普通句子", "普通译文"), "Guard仅用于runtime-template：无⟦n⟧不通过（普通段在TranslationService按Kind跳过）");
Console.WriteLine($"runtime-dictionary self-test: {pass}/{total} PASS");
return pass == total ? 0 : 1;
