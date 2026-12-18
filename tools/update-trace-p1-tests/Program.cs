using System.Text;
using GTBox.Core.Updates;

Console.OutputEncoding = new UTF8Encoding(false);
var failed = 0;
var total = 0;

void Check(string name, bool ok, string detail = "")
{
    total++;
    if (!ok) failed++;
    Console.WriteLine((ok ? "PASS " : "FAIL ") + name + (detail.Length > 0 ? " :: " + detail : ""));
}

// ── 版本严格解析 ──
var v1 = UpdateChecker.ParseVersion("1.48.0");
var v2 = UpdateChecker.ParseVersion("v1.48.0");
var v3 = UpdateChecker.ParseVersion("1.48");
var badVersions = new[]
{
    "1..2", "1.+2", "1.2.", ".1.2", "01.2", "1.02", " 1.2", "1.2 ", "+1.2", "-1.2",
    "1.2+build", "1.2.3.4", "1", "v", "vv1.2", "1.2.-3", "1.2.3 ", "", "abc"
};
var badRejected = badVersions.All(v => UpdateChecker.ParseVersion(v) is null);
Check("ParseVersion accepts canonical 2-3 segment forms and legacy v prefix",
    v1 == new Version(1, 48, 0, 0) && v2 == v1 && v3 == new Version(1, 48, 0, 0) &&
    UpdateChecker.ParseVersion(null) is null && badRejected,
    $"accepted={v1}/{v2}/{v3}; badRejected={badRejected}");

// ── 清单严格解析 ──
var sha = new string('a', 64);
var baseGood = "{\"version\":\"1.48.1\",\"url\":\"https://example.com/GTBox-Setup.exe\",\"sha256\":\"__SHA__\",\"size\":1024,\"notes\":\"n\",\"page\":\"https://example.com/releases\"}";
var good = baseGood.Replace("__SHA__", sha);
var info = UpdateChecker.Parse(good);
Check("Parse accepts fully valid manifest and keeps fields",
    info is not null && info.VersionText == "1.48.1" && info.Size == 1024 && info.Sha256 == sha && info.Notes == "n",
    info is null ? "null" : $"{info.VersionText}/{info.Size}/{info.Sha256.Length}");
var minimalGood = "{\"version\":\"1.48.1\",\"url\":\"https://example.com/GTBox-Setup.exe\",\"sha256\":\"" + sha + "\",\"size\":1024}";
Check("Parse accepts minimal manifest without optional notes/page", UpdateChecker.Parse(minimalGood) is not null);

var badManifests = new (string Label, string Json)[]
{
    ("missing size", baseGood.Replace("__SHA__", sha).Replace(",\"size\":1024", "")),
    ("size 0", baseGood.Replace("__SHA__", sha).Replace("\"size\":1024", "\"size\":0")),
    ("size -1", baseGood.Replace("__SHA__", sha).Replace("\"size\":1024", "\"size\":-1")),
    ("size float", baseGood.Replace("__SHA__", sha).Replace("\"size\":1024", "\"size\":1024.5")),
    ("size string", baseGood.Replace("__SHA__", sha).Replace("\"size\":1024", "\"size\":\"1024\"")),
    ("size over max", baseGood.Replace("__SHA__", sha).Replace("\"size\":1024", "\"size\":" + (UpdateChecker.MaxDownloadBytes + 1))),
    ("missing sha256", baseGood.Replace("__SHA__", sha).Replace(",\"sha256\":\"" + sha + "\"", "")),
    ("short sha256", baseGood.Replace("__SHA__", "ABC123")),
    ("nonhex sha256", baseGood.Replace("__SHA__", new string('z', 64))),
    ("sha256 spaces", baseGood.Replace("__SHA__", " " + sha + " ")),
    ("version 1..2", good.Replace("1.48.1", "1..2")),
    ("version 1.+2", good.Replace("1.48.1", "1.+2")),
    ("version leading zero", good.Replace("1.48.1", "01.48.1")),
    ("version four parts", good.Replace("1.48.1", "1.48.1.0")),
    ("version whitespace", good.Replace("1.48.1", " 1.48.1")),
    ("missing url", good.Replace(",\"url\":\"https://example.com/GTBox-Setup.exe\"", "")),
    ("blank url", good.Replace("https://example.com/GTBox-Setup.exe", "   ")),
    ("invalid json", "{"),
    ("root array", "[]")
};
var rejectedDetails = new List<string>();
foreach (var (label, json) in badManifests)
{
    if (UpdateChecker.Parse(json) is not null) rejectedDetails.Add(label);
}
Check("Parse rejects every malformed/missing-required-field manifest", rejectedDetails.Count == 0,
    rejectedDetails.Count == 0 ? $"{badManifests.Length} cases" : "accepted: " + string.Join(", ", rejectedDetails));

// ── 直接构造 UpdateInfo（绕过 Parse）时下载/可用性也必须拒绝 size<=0/超限/非法 SHA ──
var tmpDir = Path.Combine(Path.GetTempPath(), "gtbox-update-trace-p1-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(tmpDir);
var dest = Path.Combine(tmpDir, "pkg.exe");
var invalidInfos = new (string Label, UpdateInfo Info)[]
{
    ("size 0", new UpdateInfo { Version = new Version(9, 9, 9), Url = "http://127.0.0.1:1/pkg.exe", Sha256 = sha, Size = 0 }),
    ("size -1", new UpdateInfo { Version = new Version(9, 9, 9), Url = "http://127.0.0.1:1/pkg.exe", Sha256 = sha, Size = -1 }),
    ("size over max", new UpdateInfo { Version = new Version(9, 9, 9), Url = "http://127.0.0.1:1/pkg.exe", Sha256 = sha, Size = UpdateChecker.MaxDownloadBytes + 1 }),
    ("missing sha", new UpdateInfo { Version = new Version(9, 9, 9), Url = "http://127.0.0.1:1/pkg.exe", Sha256 = "", Size = 1024 }),
    ("short sha", new UpdateInfo { Version = new Version(9, 9, 9), Url = "http://127.0.0.1:1/pkg.exe", Sha256 = "ABC123", Size = 1024 }),
    ("non-loopback http", new UpdateInfo { Version = new Version(9, 9, 9), Url = "http://example.com/pkg.exe", Sha256 = sha, Size = 1024 })
};
var badDownloads = new List<string>();
foreach (var (label, badInfo) in invalidInfos)
{
    try
    {
        var ok = UpdateChecker.DownloadAsync(badInfo, dest).GetAwaiter().GetResult();
        if (ok) badDownloads.Add(label);
    }
    catch (Exception ex)
    {
        // 这些输入都应在发请求前被拒绝；异常即说明校验顺序/size 校验失效。
        badDownloads.Add(label + " threw " + ex.GetType().Name);
    }
}
Check("DownloadAsync rejects invalid direct UpdateInfo before any request or file write",
    badDownloads.Count == 0 && !File.Exists(dest) && !File.Exists(dest + ".part"),
    badDownloads.Count == 0 ? $"{invalidInfos.Length} cases, no file" : string.Join("; ", badDownloads));

Check("IsValidSha256 is exact 64 hex", UpdateChecker.IsValidSha256(sha) && UpdateChecker.IsValidSha256(sha.ToUpperInvariant()) &&
    !UpdateChecker.IsValidSha256("ABC123") && !UpdateChecker.IsValidSha256(null) && !UpdateChecker.IsValidSha256(new string('z', 64)));
try { Directory.Delete(tmpDir, true); } catch { }
Console.WriteLine($"SUMMARY total={total} failed={failed}");
return failed == 0 ? 0 : 1;
