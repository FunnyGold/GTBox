using System.IO;
using System.Reflection;
using System.Text;
using GTBox.App;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Proofread;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

// GTBox 校对安全网后端 harness（隔离数据目录；不触碰真实 data/H 盘）
Console.OutputEncoding = Encoding.UTF8;
var root = Path.Combine(Path.GetTempPath(), "GTBoxProofreadHarness-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..6]);
Directory.CreateDirectory(root);
AppPaths.Initialize(root);
var pass = 0;
var fail = 0;

void Check(string name, bool ok, string detail = "")
{
    if (ok) { pass++; Console.WriteLine("[PASS] " + name + (detail.Length > 0 ? " | " + detail : "")); }
    else { fail++; Console.WriteLine("[FAIL] " + name + (detail.Length > 0 ? " | " + detail : "")); }
}

TranslationProject NewProject(string gameId, params (string original, string translated)[] pairs)
{
    var p = new TranslationProject
    {
        GameId = gameId, GameTitle = "Proofread-" + gameId, EngineId = "mv",
        SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo"
    };
    var i = 0;
    foreach (var (o, t) in pairs)
    {
        p.Segments.Add(new Segment
        {
            Id = "s" + i, File = "Map001.json", Locator = "loc" + i, Original = o,
            Translated = t, Kind = "message"
        });
        i++;
    }
    return p;
}

List<string> Snap(TranslationProject p) => p.Segments.Select(s => s.Translated).ToList();
string Join(List<string> xs) => string.Join(" | ", xs);
FindReplaceOptions Opt(string find, string with, bool matchCase = false, bool wholeWord = false, bool regex = false, bool protect = true, int timeoutMs = 500)
    => new() { Find = find, ReplaceWith = with, MatchCase = matchCase, WholeWord = wholeWord, UseRegex = regex, ProtectControlCodes = protect, RegexTimeoutMs = timeoutMs };

string ReadDisk(string gameId) => File.ReadAllText(ProjectStore.PathFor(gameId));
// MainViewModel.Project 的 setter 是 internal；harness 在另一程序集，用反射走同一个公开 setter（触发 VM 的 ApplyFilter/统计等）。
void SetProject(MainViewModel viewModel, TranslationProject project)
    => typeof(MainViewModel).GetProperty(nameof(MainViewModel.Project))!.SetValue(viewModel, project);

Console.WriteLine("== 隔离环境 ==");
Console.WriteLine("隔离根目录：" + root);
Console.WriteLine("AppPaths.DataDir：" + AppPaths.DataDir);
Check("隔离：数据目录在系统临时目录内（不碰真实数据目录）", AppPaths.DataDir == root && root.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase));

// ═════════════════════ 一、Core：保护扫描器与 ControlCodeGuard 同步 ═════════════════════
Console.WriteLine("\n== 1. 受保护标记扫描器 ==");
{
    var codes = new[]
    {
        @"\N[1]", @"\V[2]", @"\C[3]", @"\I[4]", @"\P[5]", @"\FS[6]",
        @"\G", @"\{", @"\}", @"\.", @"\|", @"\!", @"\>", @"\<", @"\^", @"\%", @"\\",
        "%1", "%2", "<br>", "<br/>", "&#160;", "&amp;", "&nbsp;"
    };
    var allMirror = true;
    var bad = new List<string>();
    foreach (var code in codes)
    {
        var sample = "前缀" + code + "后缀";
        var (protectedText, map) = ControlCodeGuard.Protect(sample);
        var expected = map.Values.ToList();
        var actual = ProtectedTextScanner.Scan(sample)
            .Where(s => s.Kind == ProtectedSpanKind.ControlCode).Select(s => s.Text).ToList();
        if (map.Count != 1 || !map.Values.Single().Equals(code, StringComparison.Ordinal) ||
            actual.Count != 1 || actual[0] != code)
        {
            allMirror = false;
            bad.Add($"{code}: guard={string.Join("+", expected)} scanner={string.Join("+", actual)}");
        }
        // 每个控制码单独替换或删除，都必须被识别为受保护而跳过（或整条拒绝）。
        var proj = NewProject("cc-one", ("原文", sample));
        var pv = FindReplaceEngine.Preview(proj, null, Opt(code, "X"));
        if (pv.AffectedSegments != 0 || pv.TotalMatches == 0 || proj.Segments[0].Translated != sample)
        {
            allMirror = false;
            bad.Add($"{code}: direct-replace 未被拦截 affected={pv.AffectedSegments} matches={pv.TotalMatches}");
        }
    }
    Check("控制码：扫描器与真实 ControlCodeGuard.Protect 规则逐项一致（25 种形态）", allMirror, string.Join("; ", bad.Take(4)));

    var sample2 = @"\N[1]は%2に<br>攻撃した&#160;\C[3]！";
    var guardCodes = ControlCodeGuard.Protect(sample2).map.Values.ToList();
    var scannerCodes = ProtectedTextScanner.Scan(sample2).Where(s => s.Kind == ProtectedSpanKind.ControlCode).Select(s => s.Text).ToList();
    Check("控制码：混合串的控制码序列与 ControlCodeGuard 一致", guardCodes.SequenceEqual(scannerCodes), $"{string.Join(" ", guardCodes)} / {string.Join(" ", scannerCodes)}");

    var marks = ProtectedTextScanner.Scan("你好{0}，[color=red]世界[/color]，%s，$name，<b>粗体</b>，⟦G1⟧，[[Go]]，<<set $x>>，%(count)d");
    Check("占位符：{0} {name} %s %(count)d 被识别为 Placeholder",
        marks.Any(s => s.Text == "{0}") && marks.Any(s => s.Text == "%s") && marks.Any(s => s.Text == "%(count)d"),
        string.Join(" | ", marks.Select(m => m.Text)));
    Check("占位符/富文本/变量：[color=red] [/color] [name] 与 $name 被识别",
        marks.Any(s => s.Text == "[color=red]") && marks.Any(s => s.Text == "[/color]") && marks.Any(s => s.Text == "$name"),
        string.Join(" | ", marks.Select(m => m.Text)));
    Check("占位符：⟦G1⟧ [[Go]] <<set $x>> <b> </b> 被识别",
        marks.Any(s => s.Text == "⟦G1⟧") && marks.Any(s => s.Text == "[[Go]]") && marks.Any(s => s.Text == "<<set $x>>") &&
        marks.Any(s => s.Text == "<b>") && marks.Any(s => s.Text == "</b>"),
        string.Join(" | ", marks.Select(m => m.Text)));
    Check("金额/普通文本不被误判：$5 不是变量，普通中文不是标记",
        ProtectedTextScanner.Scan("价格$5，共100件").All(s => s.Text != "$5") &&
        ProtectedTextScanner.Scan("こんにちは、勇者よ。").Count == 0, "ok");
    string? whyAdd = null, whyLose = null;
    var canRelocate = ProtectedTextScanner.TryPreserveStructure("你好{0}世界", "世界{0}你好", out _);
    var addOk = ProtectedTextScanner.TryPreserveStructure("你好世界", "你好{0}世界", out whyAdd);
    var loseOk = ProtectedTextScanner.TryPreserveStructure("你好{0}世界", "你好世界", out whyLose);
    Check("结构校验：只是把 {0} 换位置仍通过；新增或丢失 {0} 被拒绝",
        canRelocate && !addOk && whyAdd!.Contains("受保护") && !loseOk && whyLose!.Contains("受保护"),
        whyAdd + " / " + whyLose);
}

// ═════════════════════ 二、Core：查找替换引擎 ═════════════════════
Console.WriteLine("\n== 2. 查找替换引擎（纯 Core） ==");
{
    // 2.1 普通替换 + 预览只读 + 保留未命中内容
    var p = NewProject("fr-basic",
        ("勇者よ", "欢迎你，勇者。勇者，出发吧！"),
        ("hello", "Hello hello HELLO hello"),
        ("other", "无关文本，保持原样。"));
    var before = Snap(p);
    var pv = FindReplaceEngine.Preview(p, null, Opt("勇者", "英雄"));
    Check("普通替换：命中计数与受影响条目数", pv.TotalMatches == 2 && pv.ReplaceableMatches == 2 && pv.AffectedSegments == 1,
        $"matches={pv.TotalMatches} replaceable={pv.ReplaceableMatches} affected={pv.AffectedSegments}");
    Check("普通替换：预览不改任何数据", Snap(p).SequenceEqual(before), Join(Snap(p)));
    var e0 = pv.Entries.Single();
    Check("普通替换：前后值与未命中内容保留", e0.Before == before[0] && e0.After == "欢迎你，英雄。英雄，出发吧！" && e0.CanApply,
        e0.After);
    Check("普通替换：范围里未命中的条目不进入 Entries", pv.Entries.Count == 1 && pv.ScannedSegments == 3, $"entries={pv.Entries.Count} scanned={pv.ScannedSegments}");
    Check("普通替换：摘要包含命中/可替换/条目数", pv.Summary.Contains("命中 2 处") && pv.Summary.Contains("可替换 2 处") && pv.Summary.Contains("涉及 1 条"), pv.Summary);

    // 2.2 字面量：非正则模式下 $1 不做分组展开
    var pLit = NewProject("fr-literal", ("x", "a a"));
    var pvLit = FindReplaceEngine.Preview(pLit, null, Opt("a", "$1"));
    Check("普通模式：替换文本按字面量处理（$1 不展开）", pvLit.Entries.Single().After == "$1 $1", pvLit.Entries.Single().After);

    // 2.3 大小写
    var pCase = NewProject("fr-case", ("x", "Cat cat CAT cat"));
    var pvCs = FindReplaceEngine.Preview(pCase, null, Opt("cat", "狗", matchCase: true));
    var pvCi = FindReplaceEngine.Preview(pCase, null, Opt("cat", "狗", matchCase: false));
    Check("大小写：区分大小写只替换精确匹配", pvCs.TotalMatches == 2 && pvCs.Entries.Single().After == "Cat 狗 CAT 狗", $"{pvCs.TotalMatches} / {pvCs.Entries.Single().After}");
    Check("大小写：不区分大小写替换全部", pvCi.TotalMatches == 4 && pvCi.Entries.Single().After == "狗 狗 狗 狗", $"{pvCi.TotalMatches} / {pvCi.Entries.Single().After}");
    Check("大小写：预览不改大小写原文", pCase.Segments[0].Translated == "Cat cat CAT cat", pCase.Segments[0].Translated);

    // 2.4 全字
    var pWord = NewProject("fr-word", ("x", "cat category concatenate\ncat."));
    var pvW = FindReplaceEngine.Preview(pWord, null, Opt("cat", "猫", matchCase: true, wholeWord: true));
    Check("全字：cat 不匹配 category/concatenate，只匹配独立词（含句末标点前）",
        pvW.TotalMatches == 2 && pvW.Entries.Single().After == "猫 category concatenate\n猫.", $"{pvW.TotalMatches} / {pvW.Entries.Single().After}");
    var pZh = NewProject("fr-word-zh", ("x", "你好你好啊"));
    var pvZhW = FindReplaceEngine.Preview(pZh, null, Opt("你好", "您好", wholeWord: true));
    var pvZhNo = FindReplaceEngine.Preview(pZh, null, Opt("你好", "您好"));
    Check("全字：连续汉字视作同一个词（全字为 0，普通为 2）", pvZhW.TotalMatches == 0 && pvZhNo.TotalMatches == 2, $"whole={pvZhW.TotalMatches} normal={pvZhNo.TotalMatches}");

    // 2.5 正则
    var pRe = NewProject("fr-regex", ("x", "Item 12 costs 345, ok."));
    var pvRe = FindReplaceEngine.Preview(pRe, null, Opt(@"(\d+)", "[$1]", regex: true));
    Check("正则：捕获组替换", pvRe.Entries.Single().After == "Item [12] costs [345], ok." && pvRe.ReplaceableMatches == 2, pvRe.Entries.Single().After);
    var pReCase = NewProject("fr-regex-case", ("x", "Hello hello HELLO"));
    var pvReCs = FindReplaceEngine.Preview(pReCase, null, Opt("hello", "X", matchCase: true, regex: true));
    var pvReCi = FindReplaceEngine.Preview(pReCase, null, Opt("hello", "X", matchCase: false, regex: true));
    Check("正则：区分大小写生效", pvReCs.TotalMatches == 1 && pvReCs.Entries.Single().After == "Hello X HELLO", pvReCs.Entries.Single().After);
    Check("正则：不区分大小写生效", pvReCi.TotalMatches == 3 && pvReCi.Entries.Single().After == "X X X", pvReCi.Entries.Single().After);
    var pReWhole = NewProject("fr-regex-word", ("x", "cat category cat"));
    var pvReWhole = FindReplaceEngine.Preview(pReWhole, null, Opt("cat", "X", matchCase: true, wholeWord: true, regex: true));
    Check("正则+全字：整段分组后再加词边界", pvReWhole.TotalMatches == 2 && pvReWhole.Entries.Single().After == "X category X", pvReWhole.Entries.Single().After);
    var pvBad = FindReplaceEngine.Preview(pRe, null, Opt("([a-", "X", regex: true));
    Check("正则：非法表达式返回错误且没有被改数据", pvBad.HasError && pvBad.Error.Contains("无效") && !pvBad.HasChanges && pRe.Segments[0].Translated == "Item 12 costs 345, ok.", pvBad.Error);
    var pZero = NewProject("fr-regex-zero", ("x", "bbb"));
    var pvZero = FindReplaceEngine.Preview(pZero, null, Opt("a*", "X", regex: true));
    Check("正则：零长度匹配被跳过、不插入任何内容", pvZero.AffectedSegments == 0 && pvZero.BlockedMatches > 0 && pZero.Segments[0].Translated == "bbb",
        $"affected={pvZero.AffectedSegments} blocked={pvZero.BlockedMatches} after={pZero.Segments[0].Translated}");
    var pTo = NewProject("fr-regex-timeout", ("x", new string('a', 45) + "!"));
    var sw = System.Diagnostics.Stopwatch.StartNew();
    var pvTo = FindReplaceEngine.Preview(pTo, null, Opt("(a+)+$", "X", regex: true, timeoutMs: 50));
    sw.Stop();
    Check("正则：超时保护（灾难性回溯在超时后停止并报错、不改数据）",
        pvTo.HasError && pvTo.Error.Contains("超时") && pTo.Segments[0].Translated.Length == 46 && sw.ElapsedMilliseconds < 5000,
        $"{pvTo.Error} [{sw.ElapsedMilliseconds}ms]");

    // 2.6 控制码保护（真实规则）
    var cc = @"\N[1]は%2に<br>攻撃した&#160;\C[3]！";
    var pCc = NewProject("fr-cc", ("原文", "勇者\\N[1]在%2后<br>攻击&#160;&amp;\\C[2]"));
    var pvCc = FindReplaceEngine.Preview(pCc, null, Opt("勇者", "英雄"));
    Check("控制码：替换普通词后原文所有控制码/实体原样保留",
        pvCc.Entries.Single().After == "英雄\\N[1]在%2后<br>攻击&#160;&amp;\\C[2]" && pvCc.Entries.Single().CanApply,
        pvCc.Entries.Single().After);
    var pVars = NewProject("fr-cc-vars", ("原文", "{0} 和 {name}，[color=red]{1:N2}[/color]，%s，$var，<b>粗体</b>"));
    var pvVars = FindReplaceEngine.Preview(pVars, null, Opt("和", "与"));
    Check("占位符：替换普通词后 {0} {name} {1:N2} [color] %s $var <b> 全部保留",
        pvVars.Entries.Single().After == "{0} 与 {name}，[color=red]{1:N2}[/color]，%s，$var，<b>粗体</b>" && pvVars.Entries.Single().CanApply,
        pvVars.Entries.Single().After);
    var insideFind = new[] { "N[1]", "%2", "br", "amp", "160", "C[2]" };
    var ccText = "勇者\\N[1]在%2后<br>攻击&#160;&amp;\\C[2]";
    var allBlocked = true; var blockedDetail = new List<string>();
    foreach (var f in insideFind)
    {
        var pIn = NewProject("fr-cc-in-" + f.Length + f.GetHashCode().ToString("x"), ("原文", ccText));
        var pvIn = FindReplaceEngine.Preview(pIn, null, Opt(f, "X"));
        if (pvIn.AffectedSegments != 0 || pvIn.BlockedMatches == 0 || pIn.Segments[0].Translated != ccText || !pvIn.HasProtected)
        { allBlocked = false; blockedDetail.Add($"{f}: matches={pvIn.TotalMatches} affected={pvIn.AffectedSegments}"); }
    }
    Check("控制码：命中落在控制码/实体内（如 N[1]、br、amp、C[2]）被跳过并报告原因", allBlocked, string.Join("; ", blockedDetail));
    var pBadRep = NewProject("fr-cc-badrep", ("原文", "你好，世界！"));
    var pvBadRep = FindReplaceEngine.Preview(pBadRep, null, Opt("世界", "世界\\N[1]", matchCase: false));
    Check("控制码：替换文本引入控制码 \\N[1] → 整条拒绝并报告", pvBadRep.AffectedSegments == 0 && pvBadRep.ProtectedSegments == 1 &&
        pvBadRep.Entries.Single().BlockReason.Contains("受保护") && pvBadRep.Entries.Single().After == "你好，世界！", pvBadRep.Entries.Single().WhereTextSafe());
    var pBadBr = NewProject("fr-cc-badbr", ("原文", "生命值很高"));
    var pvBadBr = FindReplaceEngine.Preview(pBadBr, null, Opt("很高", "很高<br>"));
    Check("控制码：替换文本引入 <br> → 整条拒绝", pvBadBr.AffectedSegments == 0 && pvBadBr.Entries.Single().BlockReason.Length > 0, pvBadBr.Entries.Single().BlockReason);
    var pBadPh = NewProject("fr-ph-badrep", ("原文", "你好，世界！"));
    var pvBadPh = FindReplaceEngine.Preview(pBadPh, null, Opt("世界", "世界{0}"));
    Check("占位符：替换文本引入 {0} → 整条拒绝", pvBadPh.AffectedSegments == 0 && pvBadPh.Entries.Single().BlockReason.Contains("受保护"), pvBadPh.Entries.Single().BlockReason);
    var pBadTag = NewProject("fr-tag-badrep", ("原文", "[color=red]你好[/color]"));
    var pvBadTag = FindReplaceEngine.Preview(pBadTag, null, Opt("你好", "[b]您好[/b]"));
    Check("富文本：替换文本引入额外 [b] 标签改变标签结构 → 整条拒绝", pvBadTag.AffectedSegments == 0 && pvBadTag.Entries.Single().BlockReason.Length > 0, pvBadTag.Entries.Single().BlockReason);
    var pDelCode = NewProject("fr-cc-del", ("原文", "你好\\N[1]，世界"));
    var pvDelCode = FindReplaceEngine.Preview(pDelCode, null, Opt(@"\\N\[1\]", "", regex: true));
    Check("控制码：用正则试图删除 \\N[1] → 命中与保护区间相交，整段被跳过", pvDelCode.AffectedSegments == 0 && pvDelCode.BlockedMatches == 1 && pvDelCode.Entries.Single().After == "你好\\N[1]，世界",
        $"blocked={pvDelCode.BlockedMatches} after={pvDelCode.Entries.Single().After}");
    var pMulti = NewProject("fr-cc-multi", ("原文", "第1关\\N[1]第1名"));
    var pvMulti = FindReplaceEngine.Preview(pMulti, null, Opt("1", "一"));
    Check("控制码：同一文本里普通命中照常替换、保护区内命中跳过（部分保护）",
        pvMulti.AffectedSegments == 1 && pvMulti.ReplaceableMatches == 2 && pvMulti.BlockedMatches == 1 &&
        pvMulti.Entries.Single().After == "第一关\\N[1]第一名",
        $"after={pvMulti.Entries.Single().After} replaced={pvMulti.ReplaceableMatches} blocked={pvMulti.BlockedMatches}");
    var pStr = NewProject("fr-cc-struct", ("原文", "你好%1世界"));
    var pvStr = FindReplaceEngine.Preview(pStr, null, Opt("世界", "世界%2"));
    Check("控制码：替换把 %1 改成另一个控制码 %2 也视为结构变化 → 拒绝", pvStr.AffectedSegments == 0 && pvStr.Entries.Single().BlockReason.Length > 0 &&
        pStr.Segments[0].Translated == "你好%1世界", pvStr.Entries.Single().BlockReason);
    var pNoProtect = NewProject("fr-cc-off", ("原文", "你好%1世界"));
    var pvOff = FindReplaceEngine.Preview(pNoProtect, null, Opt("世界", "世界%2", protect: false));
    Check("保护关闭选项：关闭后才允许改写控制码（默认开启）", pvOff.AffectedSegments == 1 && pvOff.Entries.Single().After == "你好%1世界%2", pvOff.Entries.Single().After);
    var pPhInside = NewProject("fr-ph-inside", ("原文", "[color=red]你好[/color]{0}和%(name)s、$player、<b>粗体</b>、[[Go]]、⟦G1⟧"));
    var phFind = new[] { "color", "red", "name", "player", "b", "Go", "G1" };
    var allPhBlocked = true; var phDetail = new List<string>();
    foreach (var f in phFind)
    {
        var pIn = NewProject("fr-ph-in-" + phFind.ToList().IndexOf(f), ("原文", pPhInside.Segments[0].Translated));
        var pvIn = FindReplaceEngine.Preview(pIn, null, Opt(f, "X"));
        if (pvIn.AffectedSegments != 0 || pvIn.BlockedMatches == 0 || pvIn.Entries.Single().After != pPhInside.Segments[0].Translated)
        { allPhBlocked = false; phDetail.Add($"{f}: affected={pvIn.AffectedSegments} blocked={pvIn.BlockedMatches}"); }
    }
    Check("占位符：命中位于 [color]/%(name)s/$player/<b>/[[Go]]/⟦G1⟧ 内都被跳过", allPhBlocked, string.Join("; ", phDetail));

    // 2.7 范围与未翻译
    var pScope = NewProject("fr-scope",
        ("a", "苹果派"), ("b", "苹果汁"), ("c", ""), ("d", "   "), ("e", "苹果糖"), ("f", "苹果干"));
    var pvScope = FindReplaceEngine.Preview(pScope, new[] { pScope.Segments[1], pScope.Segments[4], pScope.Segments[1], pScope.Segments[2] }, Opt("苹果", "梨"));
    Check("范围：只扫描传入的景点集合、重复项只算一次、未翻译跳过",
        pvScope.ScannedSegments == 3 && pvScope.SkippedUntranslated == 1 && pvScope.TotalMatches == 2 && pvScope.AffectedSegments == 2 &&
        pvScope.Entries.Select(e => e.SegmentId).SequenceEqual(new[] { "s1", "s4" }),
        $"scanned={pvScope.ScannedSegments} skipped={pvScope.SkippedUntranslated} entries={string.Join(",", pvScope.Entries.Select(e => e.SegmentId))}");
    Check("范围：范围之外和未翻译条目不被修改", Snap(pScope).SequenceEqual(new[] { "苹果派", "苹果汁", "", "   ", "苹果糖", "苹果干" }), Join(Snap(pScope)));
    var foreign = NewProject("fr-foreign", ("x", "苹果不错"));
    var pvForeign = FindReplaceEngine.Preview(pScope, new[] { pScope.Segments[0], foreign.Segments[0] }, Opt("苹果", "梨"));
    Check("范围：不属于当前项目的 Segment 被忽略并给出警告",
        pvForeign.ScannedSegments == 1 && pvForeign.AffectedSegments == 1 && pvForeign.Warnings.Any(w => w.Contains("不属于当前项目")) && foreign.Segments[0].Translated == "苹果不错",
        pvForeign.Warnings.FirstOrDefault() ?? "");
    var pvEmpty = FindReplaceEngine.Preview(pScope, null, Opt("", "X"));
    Check("输入校验：空查找内容返回错误且不改数据", pvEmpty.HasError && pvEmpty.Error.Contains("请输入"), pvEmpty.Error);

    // 2.8 Apply / Undo 语义
    var pApply = NewProject("fr-apply", ("a", "猫狗狗猫"), ("b", "狗猫"), ("c", "无关"));
    var pa = FindReplaceEngine.Preview(pApply, null, Opt("猫", "咪"));
    var mix = Snap(pApply);
    // 预览后：b 被用户手工改成别的；a 未动
    pApply.Segments[1].Translated = "手工新译文";
    var res = FindReplaceEngine.Apply(pApply, pa);
    Check("应用：只改预览后未变动的条目，跳过被手工改过的条目",
        res.Success && res.AppliedSegments == 1 && res.AppliedMatches == 2 && res.SkippedStale == 1 &&
        pApply.Segments[0].Translated == "咪狗狗咪" && pApply.Segments[1].Translated == "手工新译文" && pApply.Segments[2].Translated == "无关",
        res.Summary);
    Check("应用：返回撤销批次（前后值清单）", res.Batch is not null && res.Batch.Items.Count == 1 &&
        res.Batch.Items[0].Before == "猫狗狗猫" && res.Batch.Items[0].After == "咪狗狗咪", res.Batch?.Summary ?? "");
    var resAgain = FindReplaceEngine.Apply(pApply, pa);
    Check("应用：同一份预览不能应用第二次（值已变，不会重复替换）", !resAgain.Success && pApply.Segments[0].Translated == "咪狗狗咪" && resAgain.Error.Length > 0, resAgain.Error);
    var undo1 = FindReplaceEngine.Undo(pApply, res.Batch);
    Check("撤销：恢复 After→Before（被手工改过的条目不存在于此批次）", undo1.Success && undo1.RestoredSegments == 1 && pApply.Segments[0].Translated == "猫狗狗猫", undo1.Summary);
    // 全部 stale 的撤销：先应用，再改掉被应用的条目，再撤销
    var pStale = NewProject("fr-stale", ("a", "猫猫"));
    var ps = FindReplaceEngine.Preview(pStale, null, Opt("猫", "咪"));
    var rs = FindReplaceEngine.Apply(pStale, ps);
    pStale.Segments[0].Translated = "用户后来改的";
    var us = FindReplaceEngine.Undo(pStale, rs.Batch);
    Check("撤销：条目又被修改后拒绝恢复、不覆盖新内容、给出原因", !us.Success && pStale.Segments[0].Translated == "用户后来改的" && us.Error.Contains("后续修改"), us.Error);
    // 部分 stale 的撤销
    var pPart = NewProject("fr-part", ("a", "猫猫"), ("b", "猫"));
    var pp = FindReplaceEngine.Preview(pPart, null, Opt("猫", "咪"));
    var rp = FindReplaceEngine.Apply(pPart, pp);
    pPart.Segments[1].Translated = "后来手改";
    var up = FindReplaceEngine.Undo(pPart, rp.Batch);
    Check("撤销：部分过期时恢复仍等于 After 的条目，其余报告跳过", up.Success && up.RestoredSegments == 1 && up.SkippedStale == 1 &&
        pPart.Segments[0].Translated == "猫猫" && pPart.Segments[1].Translated == "后来手改", up.Summary);
    // 错误项目/空输入
    var foreignProj = NewProject("fr-other", ("a", "猫"));
    Check("应用/撤销：拒绝跨项目批次", !FindReplaceEngine.Apply(foreignProj, pa).Success && !FindReplaceEngine.Undo(foreignProj, res.Batch).Success, "ok");
    Check("应用/撤销：空参数安全失败", !FindReplaceEngine.Apply(null, null).Success && !FindReplaceEngine.Undo(pApply, null).Success && !FindReplaceEngine.Preview(null, null, Opt("a", "b")).HasChanges, "ok");
    // 撤销批次相等的普通文本/表情（UTF-16 代理对）不被切坏
    var pEmoji = NewProject("fr-emoji", ("a", "🎉猫🎉猫🎉"));
    var pe = FindReplaceEngine.Preview(pEmoji, null, Opt("猫", "咪"));
    var re = FindReplaceEngine.Apply(pEmoji, pe);
    Check("Unicode：emoji 代理对周围替换后内容完整", re.Success && pEmoji.Segments[0].Translated == "🎉咪🎉咪🎉", pEmoji.Segments[0].Translated);
}

// ═════════════════════ 三、Core：单条编辑历史 Journal ═════════════════════
Console.WriteLine("\n== 3. 单条译文编辑历史（Core Journal） ==");
{
    var seg = new Segment { Id = "j0", Original = "o", Translated = "v0" };
    var j = new TranslationEditJournal();
    Check("历史：旧值==新值不记录", !j.Record(seg, "v0", "v0") && j.Count(seg) == 0, $"count={j.Count(seg)}");
    Check("历史：记录一次编辑并返回最近旧/新值", j.Record(seg, "v0", "v1", "manual") && j.Count(seg) == 1 &&
        j.PeekLast(seg)!.OldValue == "v0" && j.PeekLast(seg)!.NewValue == "v1" && j.PeekLast(seg)!.Source == "manual", "ok");
    j.Record(seg, "v1", "v2");
    var snap = j.Snapshot(seg);
    j.PopLast(seg);
    Check("历史：Snapshot 是独立副本（弹出不影响已有快照）", snap.Count == 2 && snap[1].NewValue == "v2" && j.Count(seg) == 1, "ok");
    Check("历史：PopLast 返回最近一条（LIFO）", j.PeekLast(seg)!.OldValue == "v0" && j.PopLast(seg)!.NewValue == "v1" && j.PopLast(seg) is null && j.PopLast(seg) is null, "ok");

    var seg2 = new Segment { Id = "j1", Original = "o", Translated = "x" };
    j.Record(seg2, "a", "b");
    j.Record(seg2, "c", "d");   // 链断裂（上次新值 b 不等于本次旧值 c）
    Check("历史：链断裂时丢弃旧链，只保留本次（避免撤销跳回错误状态）",
        j.Count(seg2) == 1 && j.PeekLast(seg2)!.OldValue == "c" && j.PeekLast(seg2)!.NewValue == "d", $"count={j.Count(seg2)}");
    var seg3 = new Segment { Id = "j2", Original = "o", Translated = "z" };
    Check("历史：不同 Segment 互不串历史", j.Count(seg3) == 0 && j.Count(seg2) == 1, "ok");

    for (var i = 1; i <= 60; i++) j.Record(seg3, "v" + (i - 1), "v" + i);
    var s60 = j.Snapshot(seg3);
    Check("历史：每条上限 50 次，丢弃最旧", j.Count(seg3) == 50 && j.MaxPerSegment == 50 && s60.Count == 50 && s60[0].OldValue == "v10" && s60[^1].NewValue == "v60",
        $"count={j.Count(seg3)} first={s60[0].OldValue} last={s60[^1].NewValue}");
    var popped = new List<string>();
    while (j.PopLast(seg3) is { } it) popped.Add(it.OldValue);
    Check("历史：连续弹出 50 次按 v59→v10 逆序，之后为空", popped.Count == 50 && popped[0] == "v59" && popped[^1] == "v10" && j.Count(seg3) == 0, $"{popped.FirstOrDefault()} … {popped.LastOrDefault()}");
    j.Record(seg3, "a", "b"); j.ClearAll();
    Check("历史：ClearAll 清空", j.Count(seg2) == 0 && j.Count(seg3) == 0 && j.TotalEntries == 0, "ok");
}

// ═════════════════════ 四、VM 层：真实隔离项目落盘 ═════════════════════
Console.WriteLine("\n== 4. MainViewModel：预览/应用/保存/撤销 ==");
{
    // 4.1 默认范围（VM 当前筛选后的 Segments）+ 两步 + 保存 + 重读
    var id = "vm-basic";
    var p = NewProject(id,
        ("1", "猫和猫"), ("2", "猫"), ("3", ""), ("4", "猫粮"));
    Check("VM 准备：隔离项目初始保存", ProjectStore.Save(p), ProjectStore.PathFor(id));
    var loaded = ProjectStore.Load(id)!;
    var vm = new MainViewModel(new HarnessUi());
    SetProject(vm, loaded);
    vm.FilterIndex = 2; // 旧 VM 筛选：仅已翻译（s2/s3/s4? s2 与 s3 空 => 实际 s0,s1,s3）
    var initialVisible = vm.Segments.Select(s => s.Id).ToList();
    vm.FindReplaceFind = "猫";
    vm.FindReplaceWith = "咪";
    var diskBefore = ReadDisk(id);
    var pv = vm.FindReplacePreview();
    Check("VM 预览：无参范围 = VM 当前筛选后的 Segments（未翻译不在范围）",
        pv.ScannedSegments == initialVisible.Count && pv.AffectedSegments == 3 && pv.TotalMatches == 4 && pv.SkippedUntranslated == 0,
        $"scanned={pv.ScannedSegments} visible={string.Join(",", initialVisible)} affected={pv.AffectedSegments} matches={pv.TotalMatches}");
    Check("VM 预览：不改内存、不改磁盘", Snap(loaded).SequenceEqual(new[] { "猫和猫", "猫", "", "猫粮" }) && ReadDisk(id) == diskBefore, Join(Snap(loaded)));
    Check("VM 预览：待应用状态与命令可用", vm.HasPendingFindReplacePreview && vm.FindReplaceApplyCommand.CanExecute(null) && vm.FindReplacePreviewCommand.CanExecute(null) &&
        vm.LastFindReplacePreview == pv && vm.FindReplaceSummary.Contains("可替换"), vm.FindReplaceSummary);
    Check("VM 预览：未命中/无变化时不出现可应用状态（筛选外的译文未进入预览）", pv.Entries.All(e => e.Segment.Id != "s2"), "s2 不在范围");

    // 4.1b 选项改动会让待应用预览失效
    vm.FindReplaceWith = "咪咪";
    Check("VM 两步：预览后改选项会使旧预览失效", !vm.HasPendingFindReplacePreview && !vm.FindReplaceApplyCommand.CanExecute(null), vm.FindReplaceSummary);
    var staleApply1 = await vm.ApplyFindReplaceAsync(pv);
    Check("VM 两步：选项改动后应用旧预览被拒绝且不改数据", !staleApply1.Success && loaded.Segments[0].Translated == "猫和猫" && ReadDisk(id) == diskBefore, staleApply1.Error);
    vm.FindReplaceWith = "咪";

    // 4.1c 预览只读后再应用 → 保存并重新读取生效
    var pv2 = vm.FindReplacePreview();
    var res = await vm.ApplyFindReplaceAsync();
    Check("VM 应用：成功摘要（3 条 4 处）", res.Success && res.AppliedSegments == 3 && res.AppliedMatches == 4 && vm.FindReplaceUndoCount == 1, res.Summary);
    Check("VM 应用：内存中已替换且未命中的 s2 仍为空", Snap(loaded).SequenceEqual(new[] { "咪和咪", "咪", "", "咪粮" }), Join(Snap(loaded)));
    var diskAfterApply = ReadDisk(id);
    var reread = ProjectStore.Load(id)!;
    Check("VM 应用：等待保存后重新读取项目文件生效（磁盘）", reread.Segments.Select(s => s.Translated).SequenceEqual(new[] { "咪和咪", "咪", "", "咪粮" }) && diskAfterApply != diskBefore,
        Join(reread.Segments.Select(s => s.Translated).ToList()));
    Check("VM 应用：预览被消费、撤销命令可用、状态更新", !vm.HasPendingFindReplacePreview && vm.CanUndoFindReplace && vm.UndoFindReplaceCommand.CanExecute(null) && vm.FindReplaceUndoCount == 1,
        vm.FindReplaceUndoSummary);
    var replay = await vm.ApplyFindReplaceAsync(pv2);
    Check("VM 两步：已应用过的预览不能再次应用", !replay.Success && loaded.Segments[0].Translated == "咪和咪", replay.Error);

    // 4.1d 撤销 → 保存 → 重读恢复
    var undo = await vm.UndoFindReplaceAsync();
    Check("VM 撤销：恢复 3 条并已保存", undo.Success && undo.RestoredSegments == 3 && undo.SkippedStale == 0 && vm.FindReplaceUndoCount == 0, undo.Summary);
    Check("VM 撤销：内存恢复为替换前", Snap(loaded).SequenceEqual(new[] { "猫和猫", "猫", "", "猫粮" }), Join(Snap(loaded)));
    var reread2 = ProjectStore.Load(id)!;
    Check("VM 撤销：重新读取项目文件已恢复", reread2.Segments.Select(s => s.Translated).SequenceEqual(new[] { "猫和猫", "猫", "", "猫粮" }),
        Join(reread2.Segments.Select(s => s.Translated).ToList()));
    Check("VM 撤销：撤销批次清空后再次撤销安全失败", !vm.CanUndoFindReplace && !(await vm.UndoFindReplaceAsync()).Success && vm.FindReplaceUndoCount == 0, "ok");
    vm.OnClosing();

    // 4.2 显式传入当前行集合（模拟 Shell 新前端 TranslateRows）与谓词范围
    var id2 = "vm-scope";
    var p2 = NewProject(id2, ("a", "猫猫"), ("b", "猫猫"), ("c", "猫猫"), ("d", "猫猫"));
    ProjectStore.Save(p2);
    var loaded2 = ProjectStore.Load(id2)!;
    var vm2 = new MainViewModel(new HarnessUi());
    SetProject(vm2, loaded2);
    vm2.FindReplaceFind = "猫";
    vm2.FindReplaceWith = "狗";
    // 新 Shell 列表可能只包含某两行（并非 vm.Segments 全部）
    var rows = new[] { loaded2.Segments[1], loaded2.Segments[3] };
    var pvs = vm2.FindReplacePreview(rows);
    Check("VM 范围：显式传入行集合时只统计这些行（不走 vm.Segments）", pvs.ScannedSegments == 2 && pvs.AffectedSegments == 2 && pvs.TotalMatches == 4, pvs.Summary);
    var rs2 = await vm2.ApplyFindReplaceAsync();
    Check("VM 范围：只应用传入集合里的行并保存落盘",
        rs2.Success && loaded2.Segments[0].Translated == "猫猫" && loaded2.Segments[1].Translated == "狗狗" &&
        loaded2.Segments[2].Translated == "猫猫" && loaded2.Segments[3].Translated == "狗狗" &&
        ProjectStore.Load(id2)!.Segments[1].Translated == "狗狗" && ProjectStore.Load(id2)!.Segments[0].Translated == "猫猫", rs2.Summary);
    await vm2.UndoFindReplaceAsync();
    var pvsWhere = vm2.FindReplacePreviewWhere(s => s.Id is "s0" or "s2");
    var rsWhere = await vm2.ApplyFindReplaceAsync();
    Check("VM 范围：谓词重载（全项目内满足条件的两条）生效并落盘",
        pvsWhere.ScannedSegments == 2 && rsWhere.Success && loaded2.Segments[0].Translated == "狗狗" && loaded2.Segments[2].Translated == "狗狗" &&
        loaded2.Segments[1].Translated == "猫猫" && ProjectStore.Load(id2)!.Segments[2].Translated == "狗狗", rsWhere.Summary);
    await vm2.UndoFindReplaceAsync();

    // 4.3 无参默认范围提示（筛选时给出警告）：另建含未翻译条目的项目，不设 FilterIndex
    var pWarn = NewProject("vm-warn", ("a", "猫"), ("b", "猫"), ("c", ""));
    var vmWarn = new MainViewModel(new HarnessUi());
    SetProject(vmWarn, pWarn);
    vmWarn.FindReplaceFind = "猫"; vmWarn.FindReplaceWith = "咪";
    var pvWarn = vmWarn.FindReplacePreview();
    Check("VM 范围提示：默认范围是全部可见行（含未翻译），未翻译跳过并计入摘要",
        pvWarn.ScannedSegments == 3 && pvWarn.SkippedUntranslated == 1 && pvWarn.AffectedSegments == 2 && vmWarn.FindReplaceSummary.Contains("未翻译跳过 1 条"), vmWarn.FindReplaceSummary);
    var vmWarnFiltered = new MainViewModel(new HarnessUi());
    SetProject(vmWarnFiltered, pWarn);
    vmWarnFiltered.FilterIndex = 2;
    vmWarnFiltered.FindReplaceFind = "猫"; vmWarnFiltered.FindReplaceWith = "咪";
    var pvWarnFiltered = vmWarnFiltered.FindReplacePreview();
    Check("VM 范围提示：当前筛选范围小于项目总条数时给出醒目警告", pvWarnFiltered.Warnings.Any(w => w.Contains("仅是界面筛选后的 2")) && vmWarnFiltered.FindReplaceSummary.Contains("注意"), vmWarnFiltered.FindReplaceSummary);

    // 4.4 连续两批替换 → 撤销后进先出（并且每步落盘）
    var id3 = "vm-lifo";
    var p3 = NewProject(id3, ("a", "苹果派和苹果汁，苹果"), ("b", "苹果"));
    ProjectStore.Save(p3);
    var loaded3 = ProjectStore.Load(id3)!;
    var vm3 = new MainViewModel(new HarnessUi());
    SetProject(vm3, loaded3);
    vm3.FindReplaceFind = "苹果"; vm3.FindReplaceWith = "梨";
    var a1 = await vm3.ApplyFindReplaceAsync(vm3.FindReplacePreview());
    vm3.FindReplaceFind = "梨"; vm3.FindReplaceWith = "桃";
    var a2 = await vm3.ApplyFindReplaceAsync(vm3.FindReplacePreview());
    Check("VM 连续替换：两批都成功并已落盘", a1.Success && a2.Success && vm3.FindReplaceUndoCount == 2 &&
        Snap(loaded3).SequenceEqual(new[] { "桃派和桃汁，桃", "桃" }) &&
        ProjectStore.Load(id3)!.Segments[0].Translated == "桃派和桃汁，桃", Join(Snap(loaded3)));
    var u1 = await vm3.UndoFindReplaceAsync();
    Check("VM 连续撤销：第一次撤销最新一批（桃→梨）并落盘", u1.Success && vm3.FindReplaceUndoCount == 1 &&
        loaded3.Segments[0].Translated == "梨派和梨汁，梨" && ProjectStore.Load(id3)!.Segments[0].Translated == "梨派和梨汁，梨", u1.Summary);
    var u2 = await vm3.UndoFindReplaceAsync();
    Check("VM 连续撤销：第二次撤销上一批（梨→苹果）并落盘", u2.Success && vm3.FindReplaceUndoCount == 0 &&
        loaded3.Segments[0].Translated == "苹果派和苹果汁，苹果" && ProjectStore.Load(id3)!.Segments[0].Translated == "苹果派和苹果汁，苹果", u2.Summary);
    var u3 = await vm3.UndoFindReplaceAsync();
    Check("VM 连续撤销：栈空后再次撤销失败且数据不变", !u3.Success && loaded3.Segments[0].Translated == "苹果派和苹果汁，苹果", u3.Error);
    vm3.OnClosing();

    // 4.5 预览后手改（stale）→ 只应用未变条目；全部 stale → 应用被拒绝且磁盘未变
    var id4 = "vm-stale";
    var p4 = NewProject(id4, ("a", "猫猫"), ("b", "猫猫"));
    ProjectStore.Save(p4);
    var loaded4 = ProjectStore.Load(id4)!;
    var vm4 = new MainViewModel(new HarnessUi());
    SetProject(vm4, loaded4);
    vm4.FindReplaceFind = "猫"; vm4.FindReplaceWith = "咪";
    var pv4 = vm4.FindReplacePreview();
    loaded4.Segments[1].Translated = "我先手改了";
    var diskBefore4 = ReadDisk(id4);
    var r4 = await vm4.ApplyFindReplaceAsync();
    Check("VM 过期预览：部分手改时只应用未变条目并报告跳过", r4.Success && r4.AppliedSegments == 1 && r4.SkippedStale == 1 &&
        loaded4.Segments[0].Translated == "咪咪" && loaded4.Segments[1].Translated == "我先手改了", r4.Summary);
    var reread4 = ProjectStore.Load(id4)!;
    Check("VM 过期预览：磁盘体现未变条目的替换且保留手改内容", reread4.Segments[0].Translated == "咪咪" && reread4.Segments[1].Translated == "我先手改了", Join(reread4.Segments.Select(s => s.Translated).ToList()));
    // 撤销该批时 s1 不是本批（早已跳过）；然后重建全 stale 场景
    await vm4.UndoFindReplaceAsync();
    vm4.FindReplaceFind = "猫"; vm4.FindReplaceWith = "咪";
    var pv4b = vm4.FindReplacePreview();
    Check("VM 过期预览：仅剩手改条目的 s1 不再命中（被改成了其他文字）", pv4b.AffectedSegments == 1 && pv4b.Entries.Single().SegmentId == "s0", pv4b.Summary);
    loaded4.Segments[0].Translated = "手改第一条";
    loaded4.Segments[1].Translated = "猫猫";
    var pv4c = vm4.FindReplacePreview();
    loaded4.Segments[1].Translated = "手改第二条";
    var diskBefore4c = ReadDisk(id4);
    var r4c = await vm4.ApplyFindReplaceAsync();
    Check("VM 全部过期：应用失败、不写磁盘、不产生撤销批次", !r4c.Success && loaded4.Segments[1].Translated == "手改第二条" && ReadDisk(id4) == diskBefore4c && vm4.FindReplaceUndoCount == 0,
        r4c.Error);
    vm4.OnClosing();

    // 4.6 保存失败（外部修改冲突）→ 回滚内存、不产生撤销批次、不改磁盘外部版本
    var id5 = "vm-savefail";
    var p5 = NewProject(id5, ("a", "猫猫猫"));
    ProjectStore.Save(p5);
    var loaded5 = ProjectStore.Load(id5)!;
    var vm5 = new MainViewModel(new HarnessUi());
    SetProject(vm5, loaded5);
    vm5.FindReplaceFind = "猫"; vm5.FindReplaceWith = "狗";
    var pv5 = vm5.FindReplacePreview();
    var ext = ProjectStore.Load(id5)!;
    ext.Segments[0].Translated = "另一个程序写的内容";
    Check("VM 保存失败准备：外部版本先写入磁盘", ProjectStore.Save(ext), ext.Segments[0].Translated);
    var diskExternal = ReadDisk(id5);
    var r5 = await vm5.ApplyFindReplaceAsync();
    Check("VM 保存失败：应用返回失败并说明已回滚", !r5.Success && r5.Error.Contains("回滚") && r5.AppliedSegments == 0, r5.Error);
    Check("VM 保存失败：内存回滚到应用前、不推撤销批次、不覆盖外部版本",
        loaded5.Segments[0].Translated == "猫猫猫" && vm5.FindReplaceUndoCount == 0 && !vm5.CanUndoFindReplace && ReadDisk(id5) == diskExternal &&
        ProjectStore.Load(id5)!.Segments[0].Translated == "另一个程序写的内容",
        $"memory={loaded5.Segments[0].Translated} undo={vm5.FindReplaceUndoCount}");
    Check("VM 保存失败：保留待应用预览以便重试，状态给出失败原因", vm5.HasPendingFindReplacePreview && vm5.FindReplaceSummary.Contains("回滚"), vm5.FindReplaceSummary);
    vm5.OnClosing();
}

// ═════════════════════ 五、VM 层：单条译文编辑历史 ═════════════════════
Console.WriteLine("\n== 5. MainViewModel：单条编辑历史/撤销/上限 ==");
{
    // 5.1 CommitTranslationEdit + 撤销 + 保存/重读 + 空历史
    var id = "vm-edit";
    var p = NewProject(id, ("原文一", "旧译文一"), ("原文二", "旧译文二"));
    ProjectStore.Save(p);
    var loaded = ProjectStore.Load(id)!;
    var vm = new MainViewModel(new HarnessUi());
    SetProject(vm, loaded);
    var seg0 = loaded.Segments[0];
    var seg1 = loaded.Segments[1];
    vm.ProofreadSelectedSegment = seg0;
    Check("单条历史：空历史时不可撤销、说明为空", !vm.CanUndoLastTranslationEdit && vm.LastTranslationEditUndo == "" && vm.GetTranslationEditHistoryCount(seg0) == 0 && !vm.UndoLastTranslationEditCommand.CanExecute(null), "ok");
    var undoEmpty = await vm.UndoLastTranslationEditAsync(seg0);
    Check("单条历史：空历史撤销安全失败且不改数据", !undoEmpty.Success && undoEmpty.Error.Length > 0 && seg0.Translated == "旧译文一", undoEmpty.Error);
    var changed = vm.CommitTranslationEdit(seg0, "新译文一");
    Check("单条历史：CommitTranslationEdit 写回并记录旧值/新值", changed && seg0.Translated == "新译文一" && vm.GetTranslationEditHistoryCount(seg0) == 1 &&
        vm.GetTranslationEditHistory(seg0)[0].OldValue == "旧译文一" && vm.GetTranslationEditHistory(seg0)[0].NewValue == "新译文一", "ok");
    Check("单条历史：选中条目的撤销可用与预览文案", vm.CanUndoLastTranslationEdit && vm.LastTranslationEditUndo.Contains("新译文一") && vm.LastTranslationEditUndo.Contains("旧译文一") &&
        vm.UndoLastTranslationEditCommand.CanExecute(null) && vm.UndoLastTranslationEditCommand.CanExecute(seg0) && vm.UndoLastTranslationEditCommand.CanExecute("s0"),
        vm.LastTranslationEditUndo);
    Check("单条历史：相同值再次提交不产生重复历史", !vm.CommitTranslationEdit(seg0, "新译文一") && vm.GetTranslationEditHistoryCount(seg0) == 1, "ok");
    Check("单条历史：另一条译文互不影响", vm.GetTranslationEditHistoryCount(seg1) == 0 && !vm.UndoLastTranslationEditCommand.CanExecute(seg1), "ok");
    Check("单条历史：Commit 不自动写盘（沿用 Shell 防抖保存），显式保存成功后才落盘", ProjectStore.Load(id)!.Segments[0].Translated == "旧译文一" && await vm.SaveProofreadChangesAsync() &&
        ProjectStore.Load(id)!.Segments[0].Translated == "新译文一", "ok");
    var u = await vm.UndoLastTranslationEditAsync(seg0);
    Check("单条历史：撤销恢复旧值并保存、历史出栈", u.Success && u.RestoredValue == "旧译文一" && u.PreviousValue == "新译文一" && seg0.Translated == "旧译文一" &&
        vm.GetTranslationEditHistoryCount(seg0) == 0 && ProjectStore.Load(id)!.Segments[0].Translated == "旧译文一", u.Summary);
    var uAgain = await vm.UndoLastTranslationEditAsync(seg0);
    Check("单条历史：撤销后再次撤销安全失败", !uAgain.Success && seg0.Translated == "旧译文一", uAgain.Error);

    // 5.2 RecordTranslationEdit（现有 TwoWay 绑定 + LostFocus 事后记录）
    seg0.Translated = "失焦写入的值"; // 模拟 TwoWay 绑定先写入
    Check("单条历史：RecordTranslationEdit 校验当前值必须等于新值（过期记录被拒绝）",
        !vm.RecordTranslationEdit(seg0, "旧译文一", "不是当前值") && vm.GetTranslationEditHistoryCount(seg0) == 0, "ok");
    Check("单条历史：RecordTranslationEdit 记录已有绑定写入", vm.RecordTranslationEdit(seg0, "旧译文一", "失焦写入的值", "inline") &&
        vm.GetTranslationEditHistoryCount(seg0) == 1, "ok");
    seg0.Translated = "第二次绑定写入"; // 模拟 TwoWay 绑定又一次把值写进属性
    Check("单条历史：NotifyTranslationEdited 用当前值作为新值", vm.NotifyTranslationEdited(seg0, "失焦写入的值") == true && vm.GetTranslationEditHistoryCount(seg0) == 2, "ok");
    var uInline = await vm.UndoLastTranslationEditAsync();   // 使用 ProofreadSelectedSegment
    Check("单条历史：无参撤销作用于选中条目，按 LIFO 先撤销第二次编辑", uInline.Success && seg0.Translated == "失焦写入的值" && vm.GetTranslationEditHistoryCount(seg0) == 1, uInline.Summary);
    var uInline2 = await vm.UndoLastTranslationEditAsync(seg0);
    Check("单条历史：再撤销回绑定写入前的旧值并落盘", uInline2.Success && seg0.Translated == "旧译文一" && ProjectStore.Load(id)!.Segments[0].Translated == "旧译文一", uInline2.Summary);

    // 5.3 历史断裂：外部（未记录）修改后撤销被拒绝并清空过期历史，不覆盖新内容
    vm.CommitTranslationEdit(seg0, "经过记录的值");
    seg0.Translated = "绕过历史直接改的值";
    var uStale = await vm.UndoLastTranslationEditAsync(seg0);
    Check("单条历史：译文被外部改动后拒绝撤销、清空过期历史、保留新内容", !uStale.Success && uStale.Error.Contains("无法安全撤销") &&
        seg0.Translated == "绕过历史直接改的值" && vm.GetTranslationEditHistoryCount(seg0) == 0, uStale.Error);

    // 5.4 上限 50 + 逆序撤销
    seg1.Translated = "v0";
    for (var i = 1; i <= 60; i++) vm.CommitTranslationEdit(seg1, "v" + i);
    Check("单条历史：VM 连续 60 次编辑只保留最近 50 条（上限）", vm.GetTranslationEditHistoryCount(seg1) == 50 &&
        vm.GetTranslationEditHistory(seg1)[0].OldValue == "v10" && vm.GetTranslationEditHistory(seg1)[^1].NewValue == "v60", $"count={vm.GetTranslationEditHistoryCount(seg1)}");
    var okUndo = 0; var ordered = true; var prevRestored = "";
    for (var i = 0; i < 50; i++)
    {
        var ru = await vm.UndoLastTranslationEditAsync(seg1);
        if (!ru.Success) break;
        okUndo++;
        var expect = "v" + (59 - i);
        if (seg1.Translated != expect || ru.RestoredValue != expect) { ordered = false; prevRestored = $"i={i} got={seg1.Translated} expect={expect}"; break; }
    }
    Check("单条历史：连续撤销 50 次全部成功且严格逆序", okUndo == 50 && ordered && seg1.Translated == "v10" && prevRestored == "", prevRestored);
    var u51 = await vm.UndoLastTranslationEditAsync(seg1);
    Check("单条历史：第 51 次撤销失败（更早的历史已被上限淘汰）且译文保持 v10、磁盘为 v10",
        !u51.Success && seg1.Translated == "v10" && ProjectStore.Load(id)!.Segments[1].Translated == "v10" && vm.GetTranslationEditHistoryCount(seg1) == 0, u51.Error);

    // 5.5 单条编辑历史与查找替换叠加
    var idOverlay = "vm-overlay";
    var po = NewProject(idOverlay, ("a", "起点"));
    ProjectStore.Save(po);
    var lo = ProjectStore.Load(idOverlay)!;
    var vmo = new MainViewModel(new HarnessUi());
    SetProject(vmo, lo);
    var so = lo.Segments[0];
    vmo.CommitTranslationEdit(so, "中间", "manual");
    vmo.FindReplaceFind = "中间"; vmo.FindReplaceWith = "终点";
    var pvo = vmo.FindReplacePreview(lo.Segments);
    var ro = await vmo.ApplyFindReplaceAsync();
    Check("叠加：手工编辑后查找替换成功，单条历史形成链（起点→中间→终点）",
        ro.Success && so.Translated == "终点" && vmo.GetTranslationEditHistoryCount(so) == 2 &&
        vmo.GetTranslationEditHistory(so)[1].Source == "find-replace" && vmo.GetTranslationEditHistory(so)[1].OldValue == "中间", $"count={vmo.GetTranslationEditHistoryCount(so)}");
    var uo1 = await vmo.UndoLastTranslationEditAsync(so);
    Check("叠加：单条撤销先撤掉查找替换的改动（终点→中间）并保存", uo1.Success && uo1.Source == "find-replace" && so.Translated == "中间" &&
        ProjectStore.Load(idOverlay)!.Segments[0].Translated == "中间", uo1.Summary);
    var uo2 = await vmo.UndoLastTranslationEditAsync(so);
    Check("叠加：再单条撤销回到最初的手工编辑前（中间→起点）并保存", uo2.Success && uo2.Source == "manual" && so.Translated == "起点" &&
        ProjectStore.Load(idOverlay)!.Segments[0].Translated == "起点" && vmo.GetTranslationEditHistoryCount(so) == 0, uo2.Summary);
    // 撤销查找替换也会记入单条历史（reversible 的编辑记录）
    var idOverlay2 = "vm-overlay2";
    var po2 = NewProject(idOverlay2, ("a", "猫"), ("b", "猫"));
    ProjectStore.Save(po2);
    var lo2 = ProjectStore.Load(idOverlay2)!;
    var vmo2 = new MainViewModel(new HarnessUi());
    SetProject(vmo2, lo2);
    vmo2.FindReplaceFind = "猫"; vmo2.FindReplaceWith = "咪";
    await vmo2.ApplyFindReplaceAsync(vmo2.FindReplacePreview());
    var u2 = await vmo2.UndoFindReplaceAsync();
    Check("叠加：撤销查找替换后该条历史再追加一条 undo-find-replace", u2.Success && vmo2.GetTranslationEditHistoryCount(lo2.Segments[0]) == 2 &&
        vmo2.GetTranslationEditHistory(lo2.Segments[0])[1].Source == "undo-find-replace" &&
        vmo2.GetTranslationEditHistory(lo2.Segments[0])[1].OldValue == "咪" && vmo2.GetTranslationEditHistory(lo2.Segments[0])[1].NewValue == "猫", "ok");
    var u2b = await vmo2.UndoLastTranslationEditAsync(lo2.Segments[0]);
    Check("叠加：随后单条撤销把该条恢复为替换后的值（撤销的逆操作），再撤回到替换前",
        u2b.Success && lo2.Segments[0].Translated == "咪" && ProjectStore.Load(idOverlay2)!.Segments[0].Translated == "咪", u2b.Summary);

    // 5.6 项目切换：懒同步清空旧撤销/历史/预览，旧批次不能作用到新项目
    var idA = "vm-switch-a"; var idB = "vm-switch-b";
    var pA = NewProject(idA, ("a", "猫猫")); ProjectStore.Save(pA);
    var pB = NewProject(idB, ("b", "猫猫")); ProjectStore.Save(pB);
    var la = ProjectStore.Load(idA)!; var lb = ProjectStore.Load(idB)!;
    var vmSw = new MainViewModel(new HarnessUi());
    SetProject(vmSw, la);
    vmSw.FindReplaceFind = "猫"; vmSw.FindReplaceWith = "狗";
    await vmSw.ApplyFindReplaceAsync(vmSw.FindReplacePreview());
    vmSw.CommitTranslationEdit(la.Segments[0], "又是猫猫");
    var oldPv = vmSw.LastFindReplacePreview;
    Check("切换准备：项目 A 有 1 个撤销批次和历史", vmSw.FindReplaceUndoCount == 1 && vmSw.GetTranslationEditHistoryCount(la.Segments[0]) == 2, $"undo={vmSw.FindReplaceUndoCount}");
    SetProject(vmSw, lb);
    var pvB = vmSw.FindReplacePreview();
    Check("切换：新项目的历史/撤销/预览已清空", vmSw.FindReplaceUndoCount == 0 && !vmSw.CanUndoFindReplace && vmSw.GetTranslationEditHistoryCount(lb.Segments[0]) == 0 &&
        vmSw.GetTranslationEditHistoryCount(la.Segments[0]) == 0 && vmSw.ProofreadSelectedSegment is null, $"undo={vmSw.FindReplaceUndoCount}");
    var undoSwith = await vmSw.UndoFindReplaceAsync();
    Check("切换：切项目后不能撤销旧项目的批次", !undoSwith.Success && lb.Segments[0].Translated == "猫猫" && la.Segments[0].Translated == "又是猫猫", undoSwith.Error);
    vmSw.OnClosing();
    vm.OnClosing();

    // 5.7 撤销批次栈上限 10（后进先出丢弃最旧）
    var idCap = "vm-undocap";
    var pCap = NewProject(idCap, ("a", "abcdefghijk"));
    ProjectStore.Save(pCap);
    var lCap = ProjectStore.Load(idCap)!;
    var vmCap = new MainViewModel(new HarnessUi());
    SetProject(vmCap, lCap);
    var letters = "abcdefghijk";
    for (var i = 0; i < 11; i++)
    {
        var lower = letters[i].ToString(); var upper = letters[i].ToString().ToUpperInvariant();
        vmCap.FindReplaceFind = lower; vmCap.FindReplaceWith = upper;
        var r = await vmCap.ApplyFindReplaceAsync(vmCap.FindReplacePreview(lCap.Segments));
        if (!r.Success) { Check("撤销栈上限准备：第 " + (i + 1) + " 批替换失败", false, r.Error); break; }
    }
    Check("VM 撤销栈：连续 11 批后只保留最近 10 批", vmCap.FindReplaceUndoCount == 10 && lCap.Segments[0].Translated == "ABCDEFGHIJK",
        $"count={vmCap.FindReplaceUndoCount} text={lCap.Segments[0].Translated}");
    var undone = 0;
    while (vmCap.FindReplaceUndoCount > 0) { var rr = await vmCap.UndoFindReplaceAsync(); if (!rr.Success) break; undone++; }
    Check("VM 撤销栈：撤销 10 批后最早一批已被丢弃（只剩 A 保持大写）", undone == 10 && lCap.Segments[0].Translated == "Abcdefghijk" &&
        ProjectStore.Load(idCap)!.Segments[0].Translated == "Abcdefghijk", $"undone={undone} text={lCap.Segments[0].Translated}");
    vmCap.OnClosing();
}

// ═════════════════════ 六、App 内 SelfTest.Proofread（通过反射执行，不改 SelfTest.cs） ═════════════════════
Console.WriteLine("\n== 6. SelfTest.Proofread（App 内自测片段，反射调用） ==");
{
    var selfTestType = typeof(MainViewModel).Assembly.GetType("GTBox.App.SelfTest");
    var method = selfTestType?.GetMethod("TestProofread", BindingFlags.NonPublic | BindingFlags.Static);
    if (method is null)
    {
        Check("SelfTest.Proofread：找到已注册到 GTBox.App.SelfTest 的 TestProofread 方法", false, "未找到（SelfTest.Proofread.cs 未编译进 App？）");
    }
    else
    {
        int ReadStatic(string name) => (int)(selfTestType!.GetField(name, BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null) ?? -1);
        var p0 = ReadStatic("_pass"); var f0 = ReadStatic("_fail");
        var ex = method.Invoke(null, null) as Exception;
        var p1 = ReadStatic("_pass"); var f1 = ReadStatic("_fail");
        Check("SelfTest.Proofread：执行完成且全部通过", ex is null && f1 == f0 && p1 > p0, $"新增通过 {p1 - p0}，失败增量 {f1 - f0}，异常：{ex?.Message ?? "无"}");
        var report = (StringBuilder?)selfTestType!.GetField("Report", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
        if (report is not null)
        {
            var lines = report.ToString().Split('\n').Where(l => l.Contains("校对") || l.Contains("查找替换") || l.Contains("单条历史") || l.Contains("控制码")).ToList();
            foreach (var l in lines.TakeLast(40)) Console.WriteLine("  [selftest] " + l.TrimEnd('\r'));
        }
    }
}

Console.WriteLine();
Console.WriteLine("================ 汇总 ================");
Console.WriteLine($"通过：{pass}  失败：{fail}");
Console.WriteLine("隔离根目录：" + root);
return fail == 0 ? 0 : 1;

sealed class HarnessUi : IUiService
{
    public string? PickFile(string filter, string title) => null;
    public string? PickFolder(string title) => null;
    public string? SaveFile(string filter, string defaultName, string title) => null;
    public bool Confirm(string message, string title = "确认") => false;
    public void Info(string message) { }
    public void Error(string message) { }
    public void OpenFolder(string path) { }
    public void OpenUrl(string url) { }
}

internal static class HarnessExtensions
{
    public static string WhereTextSafe(this FindReplaceEntry e) => e.BlockReason.Length > 0 ? e.BlockReason : e.Reason;
}
