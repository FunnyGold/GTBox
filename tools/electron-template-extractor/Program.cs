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
    total.NestedTemplateLiterals += s.NestedTemplateLiterals;
    total.NestedOuterRetained += s.NestedOuterRetained;
    total.NestedInnerDynamicCandidates += s.NestedInnerDynamicCandidates;
    total.NestedStaticCandidates += s.NestedStaticCandidates;
    total.StaticTemplateCandidates += s.StaticTemplateCandidates;
    foreach (var c in ex.Candidates)
    {
        if (!seen.Add(c.Kind + "|" + c.Template)) continue;
        all.Add(c);
        if (c.Kind == "dynamic-template") total.DynamicCandidates++;
        else total.StaticFoldedCandidates++;
    }
}
// 候选数组与 stats 的候选计数保持同一口径（跨文件按 Kind+Template 去重后的实际条数）。
total.DynamicCandidates = all.Count(c => c.Kind == "dynamic-template");
total.StaticFoldedCandidates = all.Count(c => c.Kind == "static-folded");
total.NestedStaticCandidates = all.Count(c => c.Kind == "nested-static");
total.StaticTemplateCandidates = all.Count(c => c.Kind == "static-template");
var payload = new
{
    generatedAt = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss"),
    sourceDir = dir,
    filesScanned = files,
    stats = total,
    dynamicCandidates = all.Where(c => c.Kind == "dynamic-template").ToList(),
    staticFoldedCandidates = all.Where(c => c.Kind == "static-folded").ToList(),
    nestedStaticCandidates = all.Where(c => c.Kind == "nested-static").ToList(),
    staticTemplateCandidates = all.Where(c => c.Kind == "static-template").ToList()
};
Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
var json = JsonSerializer.Serialize(payload, new JsonSerializerOptions
{
    WriteIndented = true,
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
});
File.WriteAllText(outPath, json, new UTF8Encoding(false));
Console.WriteLine($"files={files} literals={total.TemplateLiterals} nestedLiterals={total.NestedTemplateLiterals} dynamic={total.DynamicCandidates} staticFolded={total.StaticFoldedCandidates} nestedStatic={total.NestedStaticCandidates} staticTemplate={total.StaticTemplateCandidates} nestedOuterRetained={total.NestedOuterRetained} nestedInnerDynamic={total.NestedInnerDynamicCandidates} rejectedNested={total.RejectedNested} rejectedHtml={total.RejectedHtml} rejectedCode={total.RejectedCodeLike} rejectedShort={total.RejectedTooShort} rejectedNotProse={total.RejectedNotProse} rejectedDiagnostic={total.RejectedDiagnostic} foldedExpr={total.FoldedExpressionCount}");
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

    // 10) 嵌套反引号三元分支：外层仅剩占位符（跳过），两条内层静态文案各自成为独立候选。
    var js10 = "_say(`${x ? `Yes, please.` : `No, thanks.`}`);";
    var r10 = JsTemplateExtractor.Extract(js10, "t10.js");
    Check(r10.Candidates.Count == 2
        && r10.Candidates.All(c => c.Kind == "nested-static")
        && r10.Candidates[0].Template == "Yes, please." && r10.Candidates[1].Template == "No, thanks."
        && js10.Substring(r10.Candidates[0].Start, r10.Candidates[0].Length) == "`Yes, please.`"
        && js10.Substring(r10.Candidates[1].Start, r10.Candidates[1].Length) == "`No, thanks.`"
        && r10.Candidates[0].Context.Contains("Yes, please.") && r10.Candidates[0].Context.Contains("x ?")
        && r10.Stats.RejectedNested == 1 && r10.Stats.NestedStaticCandidates == 2 && r10.Stats.NestedTemplateLiterals == 2,
        "嵌套三元静态分支：两条内层文案独立提取，Start/Length/Context 指向内层",
        System.Text.Json.JsonSerializer.Serialize(r10.Candidates));

    // 11) `★`.repeat 的符号内层不产噪声；外层纯占位符片段跳过。
    var js11 = "const stars = `${`★`.repeat(n)}`;";
    var r11 = JsTemplateExtractor.Extract(js11, "t11.js");
    Check(r11.Candidates.Count == 0 && r11.Stats.RejectedNested == 1 && r11.Stats.RejectedTooShort == 1,
        "★.repeat 符号内层不产噪声", System.Text.Json.JsonSerializer.Serialize(r11.Stats));

    // 12) 内层动态模板保留 ⟦n⟧；同层静态分支独立提取。
    var js12 = "_say(`${x ? `You have ${n} apples.` : `No apples today.`}`);";
    var r12 = JsTemplateExtractor.Extract(js12, "t12.js");
    Check(r12.Candidates.Count == 2
        && r12.Candidates[0].Kind == "dynamic-template" && r12.Candidates[0].Template == "You have ⟦0⟧ apples."
        && r12.Candidates[0].PlaceholderCount == 1 && r12.Candidates[0].Expressions.SequenceEqual(new[] { "n" })
        && js12.Substring(r12.Candidates[0].Start, r12.Candidates[0].Length) == "`You have ${n} apples.`"
        && r12.Candidates[1].Kind == "nested-static" && r12.Candidates[1].Template == "No apples today."
        && r12.Stats.RejectedNested == 1 && r12.Stats.NestedInnerDynamicCandidates == 1 && r12.Stats.NestedStaticCandidates == 1,
        "嵌套动态内层模板：保留 ⟦0⟧/Expressions，静态分支独立 nested-static",
        System.Text.Json.JsonSerializer.Serialize(r12.Candidates));

    // 13) 外层 literal 骨架仍是完整句：外层保留为 dynamic-template（嵌套表达式占一个 ⟦k⟧），内层静态文案也独立提取。
    var js13 = "_toast(`Planted ${n} seed${n > 1 ? `s` : ``}. Water them every day!${rain ? ` (The rain waters them today.)` : ``}`);";
    var r13 = JsTemplateExtractor.Extract(js13, "t13.js");
    Check(r13.Candidates.Count == 2
        && r13.Candidates[0].Kind == "dynamic-template"
        && r13.Candidates[0].Template == "Planted ⟦0⟧ seed⟦1⟧. Water them every day!⟦2⟧"
        && r13.Candidates[0].PlaceholderCount == 3
        && r13.Candidates[0].Expressions[1] == "n > 1 ? `s` : ``"
        && r13.Candidates[0].Expressions[2] == "rain ? ` (The rain waters them today.)` : ``"
        && js13.Substring(r13.Candidates[0].Start, r13.Candidates[0].Length) == "`Planted ${n} seed${n > 1 ? `s` : ``}. Water them every day!${rain ? ` (The rain waters them today.)` : ``}`"
        && r13.Candidates[1].Kind == "nested-static" && r13.Candidates[1].Template == "(The rain waters them today.)"
        && r13.Stats.RejectedNested == 0 && r13.Stats.NestedOuterRetained == 1 && r13.Stats.NestedStaticCandidates == 1,
        "外层完整句保留 + 内层文案独立（plural 分支 s 不产噪声）",
        System.Text.Json.JsonSerializer.Serialize(r13.Candidates));

    // 14) 深度上限内：最深层静态文案可提取、偏移正确；纯占位骨架外层跳过。
    int mid = 8;
    var js14 = "const deep = `" + string.Concat(Enumerable.Repeat("${x?`", mid)) + "Deep text" + string.Concat(Enumerable.Repeat("`:``}", mid)) + "`;";
    var r14 = JsTemplateExtractor.Extract(js14, "t14.js");
    Check(r14.Candidates.Count == 1 && r14.Candidates[0].Kind == "nested-static" && r14.Candidates[0].Template == "Deep text"
        && js14.Substring(r14.Candidates[0].Start, r14.Candidates[0].Length) == "`Deep text`"
        && r14.Stats.RejectedNested == mid,
        "8 层嵌套：最深内层静态文案可提取、偏移正确",
        System.Text.Json.JsonSerializer.Serialize(r14.Candidates));

    // 15) 超过深度上限：不栈溢出/死循环，快速返回且不产出半成品候选。
    int deep = 2000;
    var js15 = "const deep = `" + string.Concat(Enumerable.Repeat("${x?`", deep)) + "Deep text" + string.Concat(Enumerable.Repeat("`:``}", deep)) + "`;";
    var sw15 = System.Diagnostics.Stopwatch.StartNew();
    var r15 = JsTemplateExtractor.Extract(js15, "t15.js");
    sw15.Stop();
    // 超过深度上限的外层被放弃；顶层扫描从后续反引号重新起步时，只可能把真实存在的深层内层当作独立模板恢复（偏移仍正确）。
    Check(sw15.ElapsedMilliseconds < 2000 && r15.Candidates.Count <= 1
        && r15.Candidates.All(c => c.Kind == "nested-static" && c.Template == "Deep text"
            && js15.Substring(c.Start, c.Length) == "`Deep text`"),
        "超深嵌套 2000 层：有界深度快速返回、无栈溢出/死循环，不产出半成品模板",
        "ms=" + sw15.ElapsedMilliseconds + " " + System.Text.Json.JsonSerializer.Serialize(r15.Stats));

    // 16) 嵌套内层 CSS/GLSL/class 代码片段不泄漏为候选。
    var js16 = "const a = `uniform vec3 ${x ? `float` : `vec3`};`;\nconst b = `background:${c ? `red` : `blue`};`;\nconst d = `lu-row lu-row--${x ? `on` : `off`}`;";
    js16 += "\nconst e = `g lu-worldmap__label${x ? ` lu-worldmap__label--area` : ``}`;";
    js16 += "\nconst g = `game.toast.${x ? `outside` : `weather`}.${y}`;";
    js16 += "\nconst h = `g tx fx-${N.fx}${N.cjk ? ` cjk` : ``} lu-endcard__title`;";
    var r16 = JsTemplateExtractor.Extract(js16, "t16.js");
    Check(r16.Candidates.Count == 0 && r16.Stats.RejectedCodeLike > 0,
        "嵌套内层/外层 CSS/GLSL/class/i18n key 不泄漏", System.Text.Json.JsonSerializer.Serialize(r16.Candidates));

    // 17) R118 玩家字段上下文：技能标题短骨架嵌套 MAX、Now/At Lv（labelkey/短散文）恢复，⟦n⟧ 编号正确。
    var js17 = "const o={title:`${r.name} — Lv ${i}${i>=qc?` MAX`:``}`,goals:[{text:`Now: ${r.perk(i)}`},{text:`At Lv ${i+1}: ${r.perk(i+1)}`}]};";
    var r17 = JsTemplateExtractor.Extract(js17, "t17.js");
    Check(r17.Candidates.Count == 3
        && r17.Candidates[0].Kind == "dynamic-template" && r17.Candidates[0].Template == "⟦0⟧ — Lv ⟦1⟧⟦2⟧"
        && r17.Candidates[0].PlaceholderCount == 3 && r17.Candidates[0].Expressions[0] == "r.name"
        && r17.Candidates[0].Expressions[2] == "i>=qc?` MAX`:``"
        && r17.Candidates[1].Template == "Now: ⟦0⟧" && r17.Candidates[1].Expressions.SequenceEqual(new[] { "r.perk(i)" })
        && r17.Candidates[2].Template == "At Lv ⟦0⟧: ⟦1⟧" && r17.Candidates[2].Expressions.SequenceEqual(new[] { "i+1", "r.perk(i+1)" }),
        "玩家字段：技能标题含 MAX 嵌套 ⟦2⟧ + Now/At Lv 恢复",
        System.Text.Json.JsonSerializer.Serialize(r17.Candidates));

    // 18) R118 pi(e) 文案收集器：eat: +⟦0⟧ stamina 不再被 .push 诊断规则误杀。
    var js18 = "function pi(e){let t=D[e];if(!t)return``;let n=[];return t.energy&&n.push(`eat: +${t.energy} stamina`),n.join(` · `)}";
    var r18 = JsTemplateExtractor.Extract(js18, "t18.js");
    Check(r18.Candidates.Count == 1 && r18.Candidates[0].Kind == "dynamic-template"
        && r18.Candidates[0].Template == "eat: +⟦0⟧ stamina" && r18.Candidates[0].PlaceholderCount == 1
        && r18.Candidates[0].Expressions.SequenceEqual(new[] { "t.energy" })
        && r18.Candidates[0].Context.Contains("n.push("),
        "玩家 push 上下文：eat: +⟦0⟧ stamina 恢复", System.Text.Json.JsonSerializer.Serialize(r18.Candidates));

    // 19) R118 纯静态玩家短语（pi 物品说明）：小写短语产新 Kind=static-template；大写句交旧静态提取；上下文外静态仍跳过。
    var js19 = "function pi(e){let n=[];t.energy&&n.push(`eat: +${t.energy} stamina`),t.cat===`staple`&&n.push(`cooking ingredient`),t.cat===`dish`&&n.push(`Claire loves home cooking`),t.cat===`meat`&&n.push(e.endsWith(`Carcass`)?`dress it at the butcher's table`:`cook it · keep it in the cold cellar`),e===`spoiledMeat`&&n.push(`gone off: not for eating or cooking`),n.join(` · `)}const plain=`not in player context`;";
    var r19 = JsTemplateExtractor.Extract(js19, "t19.js");
    var st19 = r19.Candidates.Where(c => c.Kind == "static-template").Select(c => c.Template).ToList();
    Check(st19.Count == 4
        && new[] { "cooking ingredient", "dress it at the butcher's table", "cook it · keep it in the cold cellar", "gone off: not for eating or cooking" }.All(st19.Contains)
        && !st19.Contains("Claire loves home cooking")
        && !st19.Contains("not in player context")
        && r19.Stats.StaticTemplateCandidates == 4 && r19.Candidates.Count(c => c.Kind == "static-folded") == 0
        && r19.Candidates.Count(c => c.Kind == "dynamic-template") == 1,
        "玩家 push 纯静态物品短语 → static-template（4条小写），大写句与上下文外静态跳过",
        System.Text.Json.JsonSerializer.Serialize(r19.Candidates));

    // 20) R118 任务目标字段 Go to ${t.where.place}. 保留并编号。
    var js20 = "t.push({goals:[{text:`Go to ${t.where.place}.`,done:n}]});";
    var r20 = JsTemplateExtractor.Extract(js20, "t20.js");
    Check(r20.Candidates.Count == 1 && r20.Candidates[0].Kind == "dynamic-template"
        && r20.Candidates[0].Template == "Go to ⟦0⟧." && r20.Candidates[0].Expressions.SequenceEqual(new[] { "t.where.place" }),
        "任务目标字段：Go to ⟦0⟧. 保留", System.Text.Json.JsonSerializer.Serialize(r20.Candidates));

    // 21) R118 上下文外不放宽：短骨架技能标题/Now/At Lv/静态物品短语/诊断 push 全部拒绝。
    var js21 = "const a=`${r.name} — Lv ${i}${i>=qc?` MAX`:``}`;\nconst b=`Now: ${r.perk(i)}`;\nconst c=`At Lv ${i+1}: ${r.perk(i+1)}`;\nconst d=`cooking ingredient`;\nconst e=`Claire loves home cooking`;\nr.push(`campaign ${id} is malformed — ignored`);";
    var r21 = JsTemplateExtractor.Extract(js21, "t21.js");
    Check(r21.Candidates.Count == 0 && r21.Stats.RejectedNested == 1
        && r21.Stats.RejectedCodeLike >= 2 && r21.Stats.RejectedDiagnostic >= 1,
        "上下文外短代码仍拒绝（无 static-template/Now/At Lv/技能标题泄漏）",
        System.Text.Json.JsonSerializer.Serialize(r21.Candidates) + " " + System.Text.Json.JsonSerializer.Serialize(r21.Stats));

    // 22) R119 玩家调用（_toast/_say 参数内）短骨架：upgraded! + 可选后缀、Missing: 句恢复；内层文案仍独立提取。
    var js22 = "this.sys._toast(`${Ks[a].name} upgraded! ${o.text}${a===`field`?` The new plots are ready the next time you come to the farm.`:``}`);\n_say(`Missing: ${items.join(`, `)}.`);";
    var r22 = JsTemplateExtractor.Extract(js22, "t22.js");
    Check(r22.Candidates.Any(c => c.Kind == "dynamic-template" && c.Template == "⟦0⟧ upgraded! ⟦1⟧⟦2⟧" && c.PlaceholderCount == 3)
        && r22.Candidates.Any(c => c.Kind == "nested-static" && c.Template == "The new plots are ready the next time you come to the farm.")
        && r22.Candidates.Any(c => c.Kind == "dynamic-template" && c.Template == "Missing: ⟦0⟧." && c.Expressions.Count == 1),
        "R119 玩家调用短骨架：upgraded! 可选后缀 + Missing: 句恢复",
        System.Text.Json.JsonSerializer.Serialize(r22.Candidates));

    // 23) R119 调用参数边界：调用已闭合/开发函数 devSeason 附近的 key 不被放宽；混合普通字符串分支的 _say 短骨架仍排除（test5）。
    var js23 = "this._toast(`Done.`);\nconst key=`fish-start:${id}`;\ndevSeason(e){this._toast(`Season look: ${t}${e<0?` (calendar)`:` (preset)`}`)}";
    var r23 = JsTemplateExtractor.Extract(js23, "t23.js");
    Check(r23.Candidates.All(c => c.Template != "fish-start:⟦0⟧" && c.Template != "Season look: ⟦0⟧⟦1⟧"),
        "R119 调用边界/开发函数不放宽（fish-start key、Season look 仍拒绝）",
        System.Text.Json.JsonSerializer.Serialize(r23.Candidates));

    Console.WriteLine($"M1 extractor self-test: {passed}/{total} PASS");
    return passed == total ? 0 : 1;
}
