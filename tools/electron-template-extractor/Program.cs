using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using GTBox.Core.Engines;

// M1只读提取 runner：输入 = 从真实 app.asar 解出的 game/**/*.js 临时目录；不写游戏/工程，只写指定候选JSON。
if (args.Length >= 1 && args[0] == "--self-test") return RunSelfTests();
if (args.Length >= 2 && args[0] == "--scan")
{
    var text = File.ReadAllText(args[1], Encoding.UTF8);
    foreach (var t in JsTemplateExtractor.ScanTemplates(text))
    {
        var first = t.LiteralChunks.Count > 0 ? t.LiteralChunks[0].Replace("\n", "\\n") : "";
        if (first.Length > 70) first = first.Substring(0, 70);
        Console.WriteLine($"start={t.Start} len={t.Length} expr={t.Expressions.Count} nested={(t.HasNestedTemplateInExpression ? 1 : 0)} literal={first}");
    }
    return 0;
}
if (args.Length < 2)
{
    Console.Error.WriteLine("用法: electron-template-extractor <jsDir> <outJson>");
    return 2;
}
var dir = Path.GetFullPath(args[0]);
var outPath = Path.GetFullPath(args[1]);
var all = new List<JsTemplateCandidate>();
var total = new JsTemplateStats();
var seen = new HashSet<string>(StringComparer.Ordinal);
int files = 0;
foreach (var file in Directory.EnumerateFiles(dir, "*.js", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
{
    var text = File.ReadAllText(file, Encoding.UTF8);
    if (text.Contains('\uFFFD')) continue;
    files++;
    var ex = JsTemplateExtractor.Extract(text, "app.asar|game/assets/" + Path.GetFileName(file));
    var s = ex.Stats;
    total.TemplateLiterals += s.TemplateLiterals;
    total.NestedTemplateExpressionsSkipped += s.NestedTemplateExpressionsSkipped;
    total.PureStaticLiteralsSkipped += s.PureStaticLiteralsSkipped;
    total.RejectedNested += s.RejectedNested;
    total.RejectedHtml += s.RejectedHtml;
    total.RejectedCodeLike += s.RejectedCodeLike;
    total.RejectedTooShort += s.RejectedTooShort;
    total.RejectedNotProse += s.RejectedNotProse;
    total.RejectedDiagnostic += s.RejectedDiagnostic;
    total.FoldedExpressionCount += s.FoldedExpressionCount;
    foreach (var c in ex.Candidates)
    {
        if (!seen.Add(c.Kind + "|" + c.Template)) continue;
        all.Add(c);
        if (c.Kind == "dynamic-template") total.DynamicCandidates++;
        else total.StaticFoldedCandidates++;
    }
}
var payload = new
{
    generatedAt = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss"),
    sourceDir = dir,
    filesScanned = files,
    stats = total,
    dynamicCandidates = all.Where(c => c.Kind == "dynamic-template").ToList(),
    staticFoldedCandidates = all.Where(c => c.Kind == "static-folded").ToList()
};
Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions
{
    WriteIndented = true,
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
});
File.WriteAllText(outPath, json, new UTF8Encoding(false));
Console.WriteLine($"files={files} literals={total.TemplateLiterals} dynamic={total.DynamicCandidates} staticFolded={total.StaticFoldedCandidates} rejectedNested={total.RejectedNested} rejectedHtml={total.RejectedHtml} rejectedCode={total.RejectedCodeLike} rejectedShort={total.RejectedTooShort} rejectedNotProse={total.RejectedNotProse} rejectedDiagnostic={total.RejectedDiagnostic} foldedExpr={total.FoldedExpressionCount}");
Console.WriteLine("out=" + outPath);
return 0;

static int RunSelfTests()
{
    int passed = 0, total = 0;
    void Check(bool ok, string name, string detail = "")
    {
        total++;
        if (ok) { passed++; Console.WriteLine("PASS " + name); }
        else Console.WriteLine("FAIL " + name + (detail.Length > 0 ? " :: " + detail : ""));
    }
    // 1) 同文件简单常量折叠成静态句；不产出 pattern。
    var r1 = JsTemplateExtractor.Extract("""
        const Q = "Ethan";
        const greeting = `${Q} greeted them.`;
        """, "t1.js");
    Check(r1.Candidates.Count == 1 && r1.Candidates[0].Kind == "static-folded"
        && r1.Candidates[0].Template == "Ethan greeted them." && r1.Candidates[0].PlaceholderCount == 0
        && r1.Stats.StaticFoldedCandidates == 1 && r1.Stats.DynamicCandidates == 0,
        "常量同文件折叠：Q=Ethan → static-folded 具体句、不产 pattern",
        System.Text.Json.JsonSerializer.Serialize(r1.Candidates));

    // 2) 混合常量+动态：常量折进 literal，动态保留 ⟦0⟧。
    var r2 = JsTemplateExtractor.Extract("""
        const Q = "Ethan";
        const X = `${Q} gave ${n} apples.`;
        """, "t2.js");
    Check(r2.Candidates.Count == 1 && r2.Candidates[0].Kind == "dynamic-template"
        && r2.Candidates[0].Template == "Ethan gave ⟦0⟧ apples." && r2.Candidates[0].PlaceholderCount == 1
        && r2.Candidates[0].FoldedConstants.Contains("Q=Ethan") && r2.Candidates[0].Expressions.SequenceEqual(new[] { "n" }),
        "混合折叠：Q 折入 literal、n 保留 ⟦0⟧",
        System.Text.Json.JsonSerializer.Serialize(r2.Candidates));

    // 3) 注释/普通字符串中的反引号不扫描；真正模板正常提取。
    var r3 = JsTemplateExtractor.Extract("""
        const a = "`not a template ${x}`";
        // `comment ${x}`
        const b = `Template ${x} ready.`;
        """, "t3.js");
    Check(r3.Stats.TemplateLiterals == 1 && r3.Stats.DynamicCandidates == 1
        && r3.Candidates[0].Template == "Template ⟦0⟧ ready.", "注释/字符串忽略 + 真实模板",
        System.Text.Json.JsonSerializer.Serialize(r3.Stats));

    // 4) 嵌套 ${...}（对象字面量/三元/字符串）括号感知保留为一个表达式。
    var r4 = JsTemplateExtractor.Extract("""
        _say(`Value ${fn({a: 1, b: {c: 2}})} ready for ${qty > 1 ? "them" : "it"}.`);
        """, "t4.js");
    Check(r4.Candidates.Count == 1 && r4.Candidates[0].Template == "Value ⟦0⟧ ready for ⟦1⟧."
        && r4.Candidates[0].PlaceholderCount == 2, "嵌套${}对象/三元表达式 balance",
        System.Text.Json.JsonSerializer.Serialize(r4.Candidates));

    // 5) 模板表达式里的嵌套反引号：整条排除（不产出候选）。
    var r5 = JsTemplateExtractor.Extract("""
        _say(`Hello ${name ? `dear ${name}` : "friend"}!`);
        """, "t5.js");
    Check(r5.Candidates.Count == 0 && r5.Stats.RejectedNested == 1, "嵌套反引号表达式排除",
        System.Text.Json.JsonSerializer.Serialize(r5.Stats));

    // 6) CSS/GLSL/路径/HTML/属性拼接不作候选。
    var r6 = JsTemplateExtractor.Extract("""
        const a = `uniform vec3 ${x}`;
        const b = `translate3d(${x}px,0,0)`;
        const c = `./img/${x}.png`;
        const d = `hv-${x}`;
        const e = `<div>Hello ${name}</div>`;
        const f = `lu-vbar lu-vbar--${x}`;
        """, "t6.js");
    Check(r6.Candidates.Count == 0, "CSS/GLSL/路径/HTML/class 排除",
        System.Text.Json.JsonSerializer.Serialize(r6.Candidates));

    // 7) 诊断/开发日志上下文排除；玩家 _say 保留。
    var r7 = JsTemplateExtractor.Extract("""
        throw Error(`Unknown level "${name}" ignored`);
        r.push(`campaign ${id} is malformed — ignored`);
        warn(`Style ${name} is taken`);
        _say(`You have ${n} apples.`);
        """, "t7.js");
    Check(r7.Candidates.Count == 1 && r7.Candidates[0].Template == "You have ⟦0⟧ apples."
        && r7.Candidates[0].Context.Contains("_say"), "诊断上下文排除、_say保留",
        System.Text.Json.JsonSerializer.Serialize(r7.Candidates));

    // 8) 纯静态模板不走 pattern（现有静态提取负责），也不标 static-folded。
    var r8 = JsTemplateExtractor.Extract("""
        const s = `Already static text.`;
        """, "t8.js");
    Check(r8.Candidates.Count == 0 && r8.Stats.PureStaticLiteralsSkipped == 1, "纯静态模板跳过不重复",
        System.Text.Json.JsonSerializer.Serialize(r8.Stats));

    // 9) 转义反引号/美元符不误解析为模板边界；Unicode/空白归一。
    var r9 = JsTemplateExtractor.Extract("""
        _say(`Use \`E\` to open. The door ${state} waits.`);
        """, "t9.js");
    Check(r9.Candidates.Count == 1 && r9.Candidates[0].Template == "Use `E` to open. The door ⟦0⟧ waits."
        && r9.Candidates[0].PlaceholderCount == 1, "转义反引号+多句模板",
        System.Text.Json.JsonSerializer.Serialize(r9.Candidates));

    Console.WriteLine($"M1 extractor self-test: {passed}/{total} PASS");
    return passed == total ? 0 : 1;
}
