using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using GTBox.Core.Engines;
using GTBox.Core.Models;

const string root = @"E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64";
const string project = root + @"\Sunmeadow Ranch-win32-x64.zh-CN.gtbproj";
var outPath = args.Length > 0 ? args[0] : Path.Combine(Path.GetTempPath(), "m1-electron-probe.json");
var game = new GameEntry { Id = "r114-probe", Title = "Sunmeadow Ranch", RootDir = root, EngineId = "electron" };
var adapter = new ElectronAdapter();
var result = adapter.Extract(game, new ExtractionOptions { SourceLang = "en" }, null, CancellationToken.None);
var tpls = result.Segments.Where(s => s.Kind == "runtime-template").ToList();
var statics = result.Segments.Where(s => s.Kind != "runtime-template").ToList();
using var pd = JsonDocument.Parse(File.ReadAllText(project, Encoding.UTF8));
var projSegs = pd.RootElement.GetProperty("Segments").EnumerateArray().ToList();
var projTpls = projSegs.Where(e => e.TryGetProperty("Kind", out var k) && k.GetString() == "runtime-template").ToList();
var projStaticCount = projSegs.Count - projTpls.Count;
var target = projTpls.Select(e => e.GetProperty("Original").GetString() ?? "").ToHashSet(StringComparer.Ordinal);
var got = tpls.Select(s => s.Original).ToHashSet(StringComparer.Ordinal);
var missing = target.Except(got).OrderBy(x => x).ToList();
var extra = got.Except(target).OrderBy(x => x).ToList();
var duplicateIds = tpls.GroupBy(s => s.Id).Count(g => g.Count() > 1);
var duplicateLocators = tpls.GroupBy(s => s.File + "|" + s.Locator).Count(g => g.Count() > 1);
var badPlaceholders = tpls.Count(s => !HasValidPlaceholders(s.Original));
var emptyTrans = tpls.Count(s => !string.IsNullOrEmpty(s.Translated));
var report = new
{
    generatedAt = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss"),
    totalSegments = result.Segments.Count,
    staticSegments = statics.Count,
    projectStaticSegments = projStaticCount,
    staticDelta = statics.Count - projStaticCount,
    runtimeTemplates = tpls.Count,
    projectRuntimeTemplates = projTpls.Count,
    targetMatched = target.Intersect(got).Count(),
    missingTarget = missing.Count,
    extra = extra.Count,
    duplicateIds,
    duplicateLocators,
    invalidPlaceholderSegments = badPlaceholders,
    nonEmptyTemplateTranslated = emptyTrans,
    byFile = tpls.GroupBy(s => s.File).ToDictionary(g => g.Key, g => g.Count()),
    extraSamples = extra.Take(10).ToList(),
    missingSamples = missing.Take(5).ToList(),
    sampleSegments = tpls.Take(4).Select(s => new { s.Id, s.File, s.Locator, s.Kind, s.Original, s.Translated }).ToList(),
    warnings = result.Warnings.Take(8).ToList()
};
File.WriteAllText(outPath, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }), new UTF8Encoding(false));
Console.WriteLine($"total={result.Segments.Count} static={statics.Count} projectStatic={projStaticCount} delta={statics.Count - projStaticCount} templates={tpls.Count} targetMatched={target.Intersect(got).Count()}/{target.Count} missing={missing.Count} extra={extra.Count} dupIds={duplicateIds} dupLocators={duplicateLocators} invalidPlaceholders={badPlaceholders} nonEmptyTranslated={emptyTrans}");
Console.WriteLine("byFile=" + string.Join(", ", tpls.GroupBy(s => Path.GetFileName(s.File)).Select(g => g.Key + ":" + g.Count())));
Console.WriteLine("out=" + outPath);
static bool HasValidPlaceholders(string text)
{
    var ms = System.Text.RegularExpressions.Regex.Matches(text, @"⟦(\d+)⟧");
    if (ms.Count is < 1 or > 8) return false;
    var seen = new HashSet<int>();
    foreach (System.Text.RegularExpressions.Match m in ms)
    {
        if (!int.TryParse(m.Groups[1].Value, out int i) || i < 0 || i >= ms.Count || !seen.Add(i)) return false;
    }
    return seen.Count == ms.Count;
}
