using System.Text;
using GTBox.Core.Models;
using GTBox.Core.Proofread;

Console.OutputEncoding = Encoding.UTF8;
var good = "Feed ⟦0⟧ Bag ⟦1⟧/10⟦2⟧";
var valid = "饲料 ⟦0⟧ 背包 ⟦1⟧/10⟦2⟧";
foreach (var (find, repl) in new[] { ("背包", "背包 ⟦0⟧"), ("⟦1⟧", ""), ("背包", "背包"), ("⟦1⟧", "⟦0⟧") })
{
    var p = new TranslationProject { GameId = "fr-test", SourceLang = "en", TargetLang = "zh-CN", Segments = new List<Segment> { new() { Id = "t1", File = "a.js", Locator = "1", Original = good, Translated = valid, Kind = "runtime-template" }, new() { Id = "n1", File = "a.js", Locator = "2", Original = "Start", Translated = "开始游戏 1", Kind = "runtime" } } };
    var preview = FindReplaceEngine.Preview(p, null, new FindReplaceOptions { Find = find, ReplaceWith = repl });
    Console.WriteLine($"FIND={find} REPL={repl} entries={preview.Entries.Count} canApply={preview.Entries.Count(e => e.CanApply)} err={preview.Error} summary={preview.Summary}");
    foreach (var e in preview.Entries) Console.WriteLine($"  seg={e.SegmentId} before={e.Before} after={e.After} can={e.CanApply} blocked={e.BlockReason}");
    var apply = FindReplaceEngine.Apply(p, preview);
    Console.WriteLine($"  APPLY success={apply.Success} rej={apply.RejectedTemplates} err={apply.Error} t0={p.Segments[0].Translated} t1={p.Segments[1].Translated}");
}

var fp = new TranslationProject { GameId = "fr-forced", SourceLang = "en", TargetLang = "zh-CN", Segments = new List<Segment> { new() { Id = "t1", File = "a.js", Locator = "1", Original = good, Translated = valid, Kind = "runtime-template" }, new() { Id = "n1", File = "a.js", Locator = "2", Original = "Start", Translated = "开始游戏 1", Kind = "runtime" } } };
var forced = new FindReplacePreview
{
    ProjectGameId = fp.GameId,
    Options = new FindReplaceOptions { Find = "背包", ReplaceWith = "背包 ⟦0⟧" },
    Entries = new List<FindReplaceEntry>
    {
        new() { Order = 0, Segment = fp.Segments[0], SegmentId = "t1", Before = valid, After = "饲料 ⟦0⟧ 背包 ⟦0⟧/10⟦2⟧", ReplacedMatches = 1, CanApply = true },
        new() { Order = 1, Segment = fp.Segments[1], SegmentId = "n1", Before = "开始游戏 1", After = "开始游戏 2", ReplacedMatches = 1, CanApply = true }
    }
};
var fa = FindReplaceEngine.Apply(fp, forced);
Console.WriteLine($"FORCED success={fa.Success} rej={fa.RejectedTemplates} err={fa.Error} t0={fp.Segments[0].Translated} t1={fp.Segments[1].Translated}");
var np = new TranslationProject { GameId = "fr-normal", SourceLang = "en", TargetLang = "zh-CN", Segments = new List<Segment> { new() { Id = "n1", File = "a.js", Locator = "1", Original = "Start", Translated = "开始游戏 1", Kind = "runtime" } } };
var nprev = FindReplaceEngine.Preview(np, null, new FindReplaceOptions { Find = "1", ReplaceWith = "2" });
var na = FindReplaceEngine.Apply(np, nprev);
Console.WriteLine($"NORMAL success={na.Success} rej={na.RejectedTemplates} applied={na.AppliedSegments} trans={np.Segments[0].Translated}");
