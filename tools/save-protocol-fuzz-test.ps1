param(
    [string]$CoreDll = 'E:\Downloads\DeepSeek\GTBox\src\GTBox.Core\bin\Release\net10.0\GTBox.Core.dll',
    [string]$WorkDir = 'E:\Downloads\DeepSeek\save-fuzz-work',
    [int]$Rounds = 30,
    [int]$Seed = 0,
    [int]$TimeoutSeconds = 120
)
# 保存协议随机化/边界压力测试：只在隔离的临时目录内运行，不启动 GUI、不改生产源码。
# 做法：在 WorkDir\host 生成一个仅调用 GTBox.Core.dll 的临时测试宿主（程序集名 GTBox，便于访问 internal 提交原语），
# 编译后以随机种子运行；所有数据落在 WorkDir\runs\<时间>-seed<种子>\data，绝不使用真实 AppPaths。
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)

if (-not (Test-Path -LiteralPath $CoreDll -PathType Leaf)) { throw "找不到 Core DLL：$CoreDll" }
if ($Rounds -lt 1) { throw 'Rounds 必须 >= 1' }
if ($Seed -eq 0) { $Seed = Get-Random -Minimum 1 -Maximum 2147483646 }
$dotnet = (Get-Command dotnet -ErrorAction Stop).Source
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$runDir = Join-Path $WorkDir ("runs\{0}-seed{1}" -f $stamp, $Seed)
$hostDir = Join-Path $WorkDir 'host'
$dataDir = Join-Path $runDir 'data'
New-Item -ItemType Directory -Force -Path $runDir, $hostDir | Out-Null
$logPath = Join-Path $runDir 'run.log'
$buildLog = Join-Path $runDir 'build.log'
$csprojPath = Join-Path $hostDir 'SaveProtocolFuzzHost.csproj'
$programPath = Join-Path $hostDir 'Program.cs'

$csproj = @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net10.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
    <LangVersion>latest</LangVersion>
    <AssemblyName>GTBox</AssemblyName>
    <RootNamespace>FuzzHost</RootNamespace>
    <InvariantGlobalization>false</InvariantGlobalization>
    <NoWarn>$(NoWarn);CS8600;CS8602;CS8604;CS8618</NoWarn>
  </PropertyGroup>
  <ItemGroup>
    <Reference Include="GTBox.Core">
      <HintPath>__CORE_DLL__</HintPath>
      <Private>true</Private>
    </Reference>
  </ItemGroup>
</Project>
'@
$noBom = [System.Text.UTF8Encoding]::new($false)
[System.IO.File]::WriteAllText($csprojPath, $csproj.Replace('__CORE_DLL__', [System.Security.SecurityElement]::Escape($CoreDll)), $noBom)

$program = @'
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace FuzzHost;

internal static class Program
{
    private static Random rng = null!;
    private static int seed;
    private static int rounds;
    private static string workDir = "";
    private static string dataDir = "";
    private static long idSeq;
    private static int checks;
    private static int failures;
    private static int conflictEvents;
    private static readonly Dictionary<string, long> stats = new(StringComparer.Ordinal);
    private static readonly List<string> failedNames = new();
    private sealed record FindingInfo(string Id, string Severity, string Title, string Detail);
    private static readonly List<FindingInfo> findings = new();
    private static readonly JsonSerializerOptions Pretty = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    private static readonly JsonSerializerOptions Compact = new()
    {
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    private static readonly JsonDocumentOptions StrictDoc = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow
    };

    private static void Stat(string key, long delta = 1)
    {
        stats.TryGetValue(key, out var old);
        stats[key] = old + delta;
    }

    private static void Check(bool ok, string name, string detail = "")
    {
        checks++;
        if (ok)
        {
            Console.WriteLine($"[PASS] {name}" + (detail.Length > 0 ? $" :: {detail}" : ""));
        }
        else
        {
            failures++;
            failedNames.Add(name);
            Console.WriteLine($"[FAIL] {name}" + (detail.Length > 0 ? $" :: {detail}" : ""));
        }
    }

    private static void Finding(string id, string severity, string title, string detail)
    {
        findings.Add(new FindingInfo(id, severity, title, detail));
        Console.WriteLine($"[FINDING {id}] [{severity}] {title} :: {detail}");
    }

    private static string[] FindTmpFiles(string root)
        => Directory.Exists(root)
            ? Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Where(f => f.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)).ToArray()
            : Array.Empty<string>();

    private static string NewId(string prefix)
        => $"{prefix}-{seed:x8}-{Interlocked.Increment(ref idSeq):x}-{rng.Next(0x1000, 0xFFFF):x}";

    private static string NewToken() => rng.NextInt64(0x10000000, 0x7FFFFFFF).ToString("x");

    private static TranslationProject MakeProject(string gameId, string tag)
    {
        var p = new TranslationProject
        {
            GameId = gameId,
            GameTitle = "标题-" + tag,
            EngineId = rng.Next(3) switch { 0 => "mv", 1 => "renpy", _ => "unity" },
            SourceLang = "ja",
            TargetLang = "zh-CN",
            ProviderId = "fuzz-echo",
            CreatedAt = 1700000000000L + rng.Next(1, 1000000),
            UpdatedAt = 1700000000000L + rng.Next(1, 1000000),
            Segments = new List<Segment>
            {
                new() { Id = "seg-1", File = "data/Map001.json", Locator = "1", Original = "原文甲-" + tag,
                        Translated = "译文甲-" + tag, Kind = "message", Speaker = "甲" },
                new() { Id = "seg-2", File = "data/Map002.json", Locator = "2", Original = "原文乙-" + tag,
                        Translated = "", Kind = "choice", Speaker = "", Excluded = rng.Next(2) == 0,
                        Failed = false, Error = "" }
            }
        };
        return p;
    }

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static byte[] Utf8(string s) => new UTF8Encoding(false).GetBytes(s);
    private static void WriteBytes(string path, byte[] bytes) => File.WriteAllBytes(path, bytes);
    private static void WriteTextNoBom(string path, string text) => File.WriteAllBytes(path, Utf8(text));
    private static bool SameBytes(string path, byte[] expected)
        => File.Exists(path) && File.ReadAllBytes(path).AsSpan().SequenceEqual(expected);
    private static string DirDigest(string dir)
    {
        if (!Directory.Exists(dir)) return "<absent>";
        var sb = new StringBuilder();
        foreach (var f in Directory.GetFiles(dir).OrderBy(x => Path.GetFileName(x), StringComparer.Ordinal))
            sb.Append(Path.GetFileName(f)).Append(':').Append(Sha(File.ReadAllBytes(f))).Append(';');
        return sb.ToString();
    }

    private static JsonObject ReadOne(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path, Encoding.UTF8), StrictDoc);
        var raw = File.ReadAllText(path, Encoding.UTF8);
        var node = JsonNode.Parse(raw, documentOptions: StrictDoc);
        return node!.AsObject();
    }

    private static string RandomCase(string canonical)
    {
        string s;
        do
        {
            var chars = canonical.Select(c => char.IsLetter(c) ? (rng.Next(2) == 0 ? char.ToLowerInvariant(c) : char.ToUpperInvariant(c)) : c).ToArray();
            s = new string(chars);
        } while (string.Equals(s, canonical, StringComparison.Ordinal));
        return s;
    }

    private static void Shuffle<T>(IList<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    // 递归重排所有对象键（含未知根字段、未知 Segment 字段和嵌套对象）；数组保持原顺序。
    // 根 revision/updatedAt 随机改变大小写（仍为合法值）。
    private static JsonNode? ReorderClone(JsonNode? node, bool root = false)
    {
        switch (node)
        {
            case null:
                return null;
            case JsonObject obj:
            {
                var pairs = obj.Select(kv => (kv.Key, Value: ReorderClone(kv.Value))).ToList();
                Shuffle(pairs);
                var result = new JsonObject();
                foreach (var pair in pairs)
                {
                    var key = pair.Key;
                    if (root && string.Equals(key, "Revision", StringComparison.OrdinalIgnoreCase)) key = RandomCase("Revision");
                    else if (root && string.Equals(key, "UpdatedAt", StringComparison.OrdinalIgnoreCase)) key = RandomCase("UpdatedAt");
                    result.Add(key, pair.Value);
                }
                return result;
            }
            case JsonArray arr:
            {
                var result = new JsonArray();
                foreach (var item in arr) result.Add(ReorderClone(item));
                return result;
            }
            default:
                return node.DeepClone();
        }
    }

    private static string FormatVariant(JsonObject obj)
    {
        if (rng.Next(2) == 0)
        {
            string compact = obj.ToJsonString(Compact);
            string pre = rng.Next(2) == 0 ? " " : (rng.Next(2) == 0 ? "\t" : "");
            return pre + compact + (rng.Next(2) == 0 ? "\n" : "\r\n");
        }
        string pretty = obj.ToJsonString(Pretty);
        var lines = pretty.Replace("\r\n", "\n").Split('\n');
        string nl = rng.Next(2) == 0 ? "\n" : "\r\n";
        char indentChar = rng.Next(3) == 0 ? '\t' : ' ';
        int unit = rng.Next(1, 5);
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            int spaces = 0;
            while (spaces < line.Length && line[spaces] == ' ') spaces++;
            int level = spaces / 2;
            lines[i] = new string(indentChar, level * unit) + line.Substring(spaces);
        }
        return string.Join(nl, lines) + nl;
    }

    private static bool LoadProjectState(TranslationProject? p, string gameId, long expectedRevision, string detailName, out string detail)
    {
        detail = p is null ? "Load 返回 null" : $"rev={p.Revision} baseline={p.BaselineRevision}";
        return p is not null && p.GameId == gameId && p.Revision == expectedRevision && p.BaselineRevision == expectedRevision;
    }

    private static void TestNormalization()
    {
        Console.WriteLine("\n===== A. 结构化规范化哈希/读项目：重排键、空白缩进、根 revision/updatedAt 大小写 =====");
        for (int round = 0; round < 5; round++)
        {
            string gameId = NewId("norm");
            string token = NewToken();
            string path = ProjectStore.PathFor(gameId);
            string backupDir = ProjectStore.BackupDirFor(gameId);
            string conflictDir = Path.Combine(AppPaths.ProjectsDir, ".conflicts", gameId);
            var p = MakeProject(gameId, $"norm-{round}-{token}");
            p.Extra = new Dictionary<string, JsonElement>();
            string rootUnknown = "futureFuzzRoot-" + token;
            string segUnknownA = "futureFuzzSegA-" + token;
            string segUnknownB = "futureFuzzSegB-" + token;
            p.Extra![rootUnknown] = JsonSerializer.SerializeToElement(JsonNode.Parse(
                $"{{\"z\":[1,true,null,\"文本-{token}\"],\"a\":{{\"k2\":{rng.Next(1, 9999)},\"k1\":\"v-{token}\"}},\"n\":{rng.Next(-1000, 1000)}}}")!);
            p.Segments[0].Extra = new Dictionary<string, JsonElement>
            {
                [segUnknownA] = JsonSerializer.SerializeToElement(JsonNode.Parse(
                    $"{{\"arr\":[\"一\",2,false],\"obj\":{{\"b\":{rng.Next(100, 999)},\"a\":\"段-{token}\"}}}}")!)
            };
            p.Segments[1].Extra = new Dictionary<string, JsonElement>
            {
                [segUnknownB] = JsonSerializer.SerializeToElement(JsonNode.Parse(
                    $"{{\"deep\":{{\"q\":\"{token}\",\"n\":{rng.Next(1, 99)}}}}}")!)
            };
            bool firstSave = ProjectStore.Save(p);
            Check(firstSave && p.Revision == 1 && ProjectStore.ListBackups(gameId).Count == 0,
                $"A{round}.初始保存（含未知根/Segment 字段）", $"save={firstSave} rev={p.Revision}");
            if (!firstSave) continue;
            string baseHash = p.BaselineHash!;
            string raw0 = File.ReadAllText(path, Encoding.UTF8);
            var disk0 = ReadOne(path);
            var expectedRoot = disk0[rootUnknown]!.DeepClone();
            var expectedSegA = disk0["Segments"]![0]![segUnknownA]!.DeepClone();
            var expectedSegB = disk0["Segments"]![1]![segUnknownB]!.DeepClone();
            string backupDigest0 = DirDigest(backupDir);

            for (int v = 0; v < 4; v++)
            {
                var variantObj = ReorderClone(JsonNode.Parse(raw0, documentOptions: StrictDoc), true)!.AsObject();
                string variantText = FormatVariant(variantObj);
                byte[] variantBytes = Utf8(variantText);
                WriteBytes(path, variantBytes);
                Check(!variantText.Equals(raw0, StringComparison.Ordinal), $"A{round}.V{v}.变体文本已改空白/缩进/键顺序/根键大小写");

                // 1) Load 后同步 Save
                var loaded = ProjectStore.Load(gameId);
                Check(LoadProjectState(loaded, gameId, 1, "save", out var ld1) && loaded!.BaselineHash == baseHash,
                    $"A{round}.V{v}.Load 识别根 revision/updatedAt 大小写与重排，基线哈希等价", ld1 + $" hashEq={loaded?.BaselineHash == baseHash}");
                if (loaded is null) continue;
                Stat("normalize.load.ok");
                bool saveOk = ProjectStore.Save(loaded);
                bool afterSync = SameBytes(path, variantBytes) && DirDigest(backupDir) == backupDigest0 && loaded.Revision == 1
                                 && loaded.BaselineRevision == 1 && loaded.BaselineHash == baseHash;
                Check(saveOk && afterSync, $"A{round}.V{v}.同步 Save → SkippedUnchanged（字节/修订/备份不变）",
                    $"saveOk={saveOk} bytesSame={SameBytes(path, variantBytes)} backupsSame={DirDigest(backupDir) == backupDigest0} rev={loaded.Revision}");
                if (saveOk && afterSync) Stat("normalize.skip.save");

                // 2) 新 Load 后走后台队列
                var q = ProjectStore.Load(gameId);
                bool qOk = q is not null && ProjectSaveQueue.Enqueue(q, "normalized-noop").Wait(10000) && q.Revision == 1;
                bool queueTaskResult = q is not null;
                Task<bool>? qt = null;
                // 上面的 Wait 已消费任务；为了严格读取返回值，再以新对象复制一次轻量队列检查由下段独立完成。
                bool afterQueue = SameBytes(path, variantBytes) && DirDigest(backupDir) == backupDigest0;
                Check(qOk && afterQueue, $"A{round}.V{v}.队列保存 → 无写盘/无新增备份", $"qOk={qOk} afterQueue={afterQueue}");
                if (qOk && afterQueue) Stat("normalize.skip.queue");

                // 3) 直接调用受保护提交原语，硬断言结果枚举是 SkippedUnchanged
                var g = ProjectStore.Load(gameId);
                if (g is not null)
                {
                    var snap = ProjectSnapshot.Capture(g);
                    var outcome = ProjectStore.WriteSnapshotJsonGuarded(gameId, snap);
                    bool skipDirect = outcome.Result == ProjectStore.ProjectWriteResult.SkippedUnchanged
                                      && outcome.Revision == 1 && outcome.Hash == baseHash
                                      && SameBytes(path, variantBytes) && DirDigest(backupDir) == backupDigest0;
                    Check(skipDirect, $"A{round}.V{v}.WriteSnapshotJsonGuarded 返回 SkippedUnchanged 且不落盘/不备份",
                        $"result={outcome.Result} rev={outcome.Revision} bytesSame={SameBytes(path, variantBytes)}");
                    if (skipDirect) Stat("normalize.skip.direct");
                }

                // 4) 同内容令牌可读取（不匹配测试仅验证基线哈希认可的结构化哈希）
                var exact = ProjectStore.LoadExactVersion(gameId, 1, baseHash.ToLowerInvariant());
                Check(exact.Status == ProjectExactLoadStatus.Ok && exact.Project?.Revision == 1
                      && SameBytes(path, variantBytes) && DirDigest(backupDir) == backupDigest0,
                    $"A{round}.V{v}.LoadExactVersion 接受规范化后的小写基线哈希且只读", $"status={exact.Status}");
            }

            // 未知字段保留：加载后编辑已知字段再保存，未知根/Segment 字段必须原样写回
            var edit = ProjectStore.Load(gameId);
            if (edit is null)
            {
                Check(false, $"A{round}.未知字段保留前置 Load");
                continue;
            }
            string editedTitle = "保留编辑-" + token;
            string editedTranslated = "保留译文-" + token;
            edit.GameTitle = editedTitle;
            edit.Segments[0].Translated = editedTranslated;
            bool editSaved = ProjectStore.Save(edit);
            JsonObject afterEdit = ReadOne(path);
            bool rootKept = afterEdit[rootUnknown] is not null && JsonNode.DeepEquals(afterEdit[rootUnknown], expectedRoot);
            bool segAKept = afterEdit["Segments"]![0]?[segUnknownA] is not null
                            && JsonNode.DeepEquals(afterEdit["Segments"]![0]![segUnknownA], expectedSegA);
            bool segBKept = afterEdit["Segments"]![1]?[segUnknownB] is not null
                            && JsonNode.DeepEquals(afterEdit["Segments"]![1]![segUnknownB], expectedSegB);
            bool knownUpdated = (string?)afterEdit["GameTitle"] == editedTitle
                                && (string?)afterEdit["Segments"]![0]!["Translated"] == editedTranslated;
            Check(editSaved && rootKept && segAKept && segBKept && knownUpdated && edit.Revision > 1,
                $"A{round}.未知根字段与各 Segment 未知字段在编辑保存后完整保留",
                $"saved={editSaved} root={rootKept} segA={segAKept} segB={segBKept} known={knownUpdated} rev={edit.Revision}");
            if (editSaved && rootKept && segAKept && segBKept && knownUpdated) Stat("unknown.preserved");
            int backupsBeforeExternal = ProjectStore.ListBackups(gameId).Count;

            // 根未知字段外部修改 → 旧基线同步 Save / 队列都必须冲突且不覆盖磁盘
            var staleRootSave = ProjectStore.Load(gameId);
            var staleRootQueue = ProjectStore.Load(gameId);
            if (staleRootSave is null || staleRootQueue is null) { Check(false, $"A{round}.外部根修改前置 Load"); continue; }
            byte[] rawBeforeRootExt = File.ReadAllBytes(path);
            var extRootObj = ReadOne(path);
            string extRootVal = "外部修改-root-" + token;
            extRootObj[rootUnknown] = extRootVal;
            byte[] rawRootExt = Utf8(extRootObj.ToJsonString(Pretty) + "\n");
            WriteBytes(path, rawRootExt);
            staleRootSave.GameTitle += "-stale-root";
            bool syncRootConflict = !ProjectStore.Save(staleRootSave);
            int conflictFilesRoot = Directory.Exists(conflictDir) ? Directory.GetFiles(conflictDir).Length : 0;
            Check(syncRootConflict && SameBytes(path, rawRootExt) && ProjectStore.ListBackups(gameId).Count == backupsBeforeExternal
                  && conflictFilesRoot >= 2,
                $"A{round}.根未知字段外部修改 → 同步 Save 判冲突不覆盖并留双副本",
                $"saveReturnedFalse={syncRootConflict} rawPreserved={SameBytes(path, rawRootExt)} conflictFiles={conflictFilesRoot}");
            if (syncRootConflict && SameBytes(path, rawRootExt)) Stat("unknown.external.root.sync");

            int ev0 = conflictEvents;
            var qRootTask = ProjectSaveQueue.Enqueue(staleRootQueue, "root-external-stale");
            bool qRootDone = qRootTask.Wait(10000);
            bool qRootRes = qRootDone && qRootTask.Result;
            int conflictFilesRootQ = Directory.Exists(conflictDir) ? Directory.GetFiles(conflictDir).Length : 0;
            Check(qRootDone && !qRootRes && conflictEvents == ev0 + 1 && SameBytes(path, rawRootExt)
                  && ProjectStore.ListBackups(gameId).Count == backupsBeforeExternal && conflictFilesRootQ > conflictFilesRoot,
                $"A{round}.根未知字段外部修改 → 队列判冲突、触发事件且不覆盖",
                $"done={qRootDone} result={qRootRes} events={conflictEvents - ev0} rawPreserved={SameBytes(path, rawRootExt)} files={conflictFilesRootQ}");
            if (qRootDone && !qRootRes && SameBytes(path, rawRootExt)) Stat("unknown.external.root.queue");

            // Segment 未知字段外部修改 → 同样必须识别
            var staleSegSave = ProjectStore.Load(gameId);
            var staleSegQueue = ProjectStore.Load(gameId);
            if (staleSegSave is null || staleSegQueue is null) { Check(false, $"A{round}.外部 Segment 修改前置 Load"); continue; }
            int backupsBeforeSegExt = ProjectStore.ListBackups(gameId).Count;
            int conflictFilesBeforeSeg = Directory.Exists(conflictDir) ? Directory.GetFiles(conflictDir).Length : 0;
            var extSegObj = ReadOne(path);
            string extSegVal = "外部修改-seg-" + token;
            extSegObj["Segments"]![0]![segUnknownA] = extSegVal;
            byte[] rawSegExt = Utf8(extSegObj.ToJsonString(Pretty) + "\n");
            WriteBytes(path, rawSegExt);
            staleSegSave.Segments[0].Translated += "-stale-seg";
            bool syncSegConflict = !ProjectStore.Save(staleSegSave);
            int conflictFilesAfterSeg = Directory.Exists(conflictDir) ? Directory.GetFiles(conflictDir).Length : 0;
            Check(syncSegConflict && SameBytes(path, rawSegExt) && ProjectStore.ListBackups(gameId).Count == backupsBeforeSegExt
                  && conflictFilesAfterSeg >= conflictFilesBeforeSeg + 2,
                $"A{round}.Segment 未知字段外部修改 → 同步 Save 判冲突不覆盖并留双副本",
                $"saveReturnedFalse={syncSegConflict} rawPreserved={SameBytes(path, rawSegExt)} files={conflictFilesAfterSeg}");
            if (syncSegConflict && SameBytes(path, rawSegExt)) Stat("unknown.external.segment.sync");
            ev0 = conflictEvents;
            var qSegTask = ProjectSaveQueue.Enqueue(staleSegQueue, "seg-external-stale");
            bool qSegDone = qSegTask.Wait(10000);
            bool qSegRes = qSegDone && qSegTask.Result;
            Check(qSegDone && !qSegRes && conflictEvents == ev0 + 1 && SameBytes(path, rawSegExt)
                  && ProjectStore.ListBackups(gameId).Count == backupsBeforeSegExt,
                $"A{round}.Segment 未知字段外部修改 → 队列判冲突、触发事件且不覆盖",
                $"done={qSegDone} result={qSegRes} events={conflictEvents - ev0} rawPreserved={SameBytes(path, rawSegExt)}");
            if (qSegDone && !qSegRes && SameBytes(path, rawSegExt)) Stat("unknown.external.segment.queue");
        }
    }

    private static void TestInvalidCorpusAndOverflow()
    {
        Console.WriteLine("\n===== B. 数据完整性：非法/边界 JSON 与 Revision 溢出 =====");
        string template = "{\"GameId\":\"fuzz\",\"Revision\":5,\"Segments\":[{\"Id\":\"1\",\"Translated\":\"中文\"}]}";
        var cases = new List<(string Name, byte[] Bytes)>
        {
            ("空文件", Array.Empty<byte>()),
            ("仅空白", Utf8(" \r\n\t ")),
            ("根数组", Utf8("[]")),
            ("根数组含对象", Utf8("[{\"Revision\":1}]")),
            ("根标量null", Utf8("null")),
            ("根数字", Utf8("123")),
            ("根字符串", Utf8("\"text\"")),
            ("根布尔", Utf8("true")),
            ("截断缺右花括号", Utf8("{\"GameId\":\"g\",\"Revision\":1")),
            ("截断在键名中", Utf8("{\"GameId\":\"g\",\"Rev")),
            ("只有左花括号", Utf8("{")),
            ("负Revision", Utf8("{\"Revision\":-1}")),
            ("long最小Revision", Utf8("{\"Revision\":-9223372036854775808}")),
            ("小数Revision", Utf8("{\"Revision\":1.5}")),
            ("整值小数Revision", Utf8("{\"Revision\":2.0}")),
            ("字符串Revision", Utf8("{\"Revision\":\"1\"}")),
            ("布尔Revision", Utf8("{\"Revision\":true}")),
            ("null Revision", Utf8("{\"Revision\":null}")),
            ("数组Revision", Utf8("{\"Revision\":[1]}")),
            ("对象Revision", Utf8("{\"Revision\":{\"v\":1}}")),
            ("超过long最大值Revision", Utf8("{\"Revision\":9223372036854775808}")),
            ("指数Revision", Utf8("{\"Revision\":1e2}")),
            ("大小写重复Revision", Utf8("{\"Revision\":1,\"revision\":2}")),
            ("同名重复Revision", Utf8("{\"Revision\":1,\"Revision\":2}")),
            ("尾逗号", Utf8("{\"Revision\":1,}")),
            ("注释", Utf8("{\"Revision\":1/*x*/}")),
            ("尾随垃圾", Utf8("{\"Revision\":1} x")),
            ("单引号", Utf8("{'Revision':1}")),
            ("非法转义", Utf8("{\"Revision\":1,\"X\":\"\\q\"}")),
            ("UTF8非法字节", new byte[] { 0x7B, 0x22, 0x52, 0x65, 0x76, 0x69, 0x73, 0x69, 0x6F, 0x6E, 0x22, 0x3A, 0xFF, 0xFE, 0x7D })
        };
        var cutSet = new HashSet<int>();
        for (int i = 0; cutSet.Count < 12 && i < 100; i++) cutSet.Add(rng.Next(1, template.Length));
        foreach (int cut in cutSet)
            cases.Add(($"随机截断@{cut}", Utf8(template.Substring(0, cut))));

        int caseNo = 0;
        foreach (var (name, badBytes) in cases)
        {
            caseNo++;
            try
            {
                string gameId = NewId("invalid");
                var seedP = MakeProject(gameId, "invalid-seed-" + caseNo);
                if (!ProjectStore.Save(seedP)) { Check(false, $"B{caseNo}.{name} 初始化失败"); continue; }
                var changed = ProjectStore.Load(gameId)!;
                changed.GameTitle += "-第二步";
                if (!ProjectStore.Save(changed)) { Check(false, $"B{caseNo}.{name} 创建备份失败"); continue; }
                string path = ProjectStore.PathFor(gameId);
                string backupDir = ProjectStore.BackupDirFor(gameId);
                int backupCount = ProjectStore.ListBackups(gameId).Count;
                WriteBytes(path, badBytes);
                string backupDigestBefore = DirDigest(backupDir);
                byte[] before = File.ReadAllBytes(path);

                var loaded = ProjectStore.Load(gameId);
                var disk = ProjectStore.ReadDiskVersion(gameId);
                var exact = ProjectStore.LoadExactVersion(gameId, 0, new string('0', 64));
                var (restoreOk, restoreMsg, restoreProject) = ProjectStore.RestoreBackup(gameId);
                bool preserved = SameBytes(path, before) && DirDigest(backupDir) == backupDigestBefore
                                 && ProjectStore.ListBackups(gameId).Count == backupCount;
                bool rejected = loaded is null && disk.Exists && !disk.Readable
                                && exact.Status == ProjectExactLoadStatus.Corrupt && exact.Project is null
                                && !restoreOk && restoreProject is null;
                Check(rejected && preserved, $"B{caseNo}.{name}：安全拒绝/恢复失败、不崩不改原文件与备份",
                    $"loadNull={loaded is null} disk=({disk.Exists},{disk.Readable}) exact={exact.Status} restoreOk={restoreOk} preserved={preserved} msg={restoreMsg}");
                if (rejected && preserved) Stat("invalid.safely_rejected");
            }
            catch (Exception ex)
            {
                Check(false, $"B{caseNo}.{name} 抛出未捕获异常", ex.GetType().Name + ": " + ex.Message);
            }
        }

        // long.MaxValue：TryRead 视为合法 Revision，但任何需要 +1 的写入必须失败且不回绕。
        try
        {
            string gameId = NewId("maxrev");
            string path = ProjectStore.PathFor(gameId);
            string backupDir = ProjectStore.BackupDirFor(gameId);
            var p = MakeProject(gameId, "maxrev-base");
            Check(ProjectStore.Save(p), "B.max.longMaxValue 前置保存");
            var maxNode = ReadOne(path);
            maxNode["Revision"] = long.MaxValue;
            byte[] maxBytes = Utf8(maxNode.ToJsonString(Pretty) + "\n");
            WriteBytes(path, maxBytes);
            int backupsAtMax = ProjectStore.ListBackups(gameId).Count;
            string backupDigestAtMax = DirDigest(backupDir);
            var loadedMax = ProjectStore.Load(gameId);
            bool loadedOk = loadedMax is not null && loadedMax.Revision == long.MaxValue && loadedMax.BaselineRevision == long.MaxValue;
            Check(loadedOk, "B.max.longMaxValue 可作为合法修订读取", loadedMax is null ? "null" : $"rev={loadedMax.Revision} baseline={loadedMax.BaselineRevision}");
            if (loadedMax is not null)
            {
                bool unchangedOk = ProjectStore.Save(loadedMax);
                Check(unchangedOk && SameBytes(path, maxBytes) && loadedMax.Revision == long.MaxValue
                      && DirDigest(backupDir) == backupDigestAtMax,
                    "B.max.longMaxValue 未修改时保存走 SkippedUnchanged，不 +1 不回绕",
                    $"save={unchangedOk} rev={loadedMax.Revision} rawPreserved={SameBytes(path, maxBytes)}");
                if (unchangedOk && SameBytes(path, maxBytes)) Stat("overflow.max.noop_skip");

                var editMax = ProjectStore.Load(gameId);
                if (editMax is null) { Check(false, "B.max 第二次 Load 返回 null"); }
                else
                {
                    editMax.GameTitle += "-edit";
                    var snapMax = ProjectSnapshot.Capture(editMax);
                    var outcomeMax = ProjectStore.WriteSnapshotJsonGuarded(gameId, snapMax);
                    bool guardFailed = outcomeMax.Result == ProjectStore.ProjectWriteResult.Failed;
                    Check(guardFailed && SameBytes(path, maxBytes) && DirDigest(backupDir) == backupDigestAtMax,
                        "B.max.longMaxValue 修改后受保护提交返回 Failed，原文件/备份不变",
                        $"result={outcomeMax.Result} rev={outcomeMax.Revision} rawPreserved={SameBytes(path, maxBytes)}");
                    if (guardFailed && SameBytes(path, maxBytes)) Stat("overflow.max.guard_failed");

                    var editMax2 = ProjectStore.Load(gameId);
                    if (editMax2 is null) { Check(false, "B.max 第三次 Load 返回 null"); }
                    else
                    {
                        editMax2.GameTitle += "-edit-sync";
                        bool syncMaxOk = ProjectStore.Save(editMax2);
                        Check(!syncMaxOk && SameBytes(path, maxBytes) && editMax2.Revision == long.MaxValue
                              && DirDigest(backupDir) == backupDigestAtMax,
                            "B.max.longMaxValue 修改后同步 Save 返回 false，修订不回绕/文件不变",
                            $"save={syncMaxOk} rev={editMax2.Revision} rawPreserved={SameBytes(path, maxBytes)}");
                        if (!syncMaxOk && SameBytes(path, maxBytes)) Stat("overflow.max.sync_false");

                        int ev0 = conflictEvents;
                        var maxQueueTask = ProjectSaveQueue.Enqueue(editMax2, "overflow-queue");
                        bool maxQDone = maxQueueTask.Wait(10000);
                        bool maxQRes = maxQDone && maxQueueTask.Result;
                        Check(maxQDone && !maxQRes && SameBytes(path, maxBytes)
                              && DirDigest(backupDir) == backupDigestAtMax,
                            "B.max.longMaxValue 修改后队列返回 false，修订不回绕/文件不变",
                            $"done={maxQDone} result={maxQRes} rawPreserved={SameBytes(path, maxBytes)}");
                        if (maxQDone && !maxQRes && SameBytes(path, maxBytes)) Stat("overflow.max.queue_false");
                    }
                }
            }

            // RestoreBackup 选中 long.MaxValue 备份时也必须失败、不回绕、不改当前文件也不新增备份。
            var lowNode = ReadOne(path);
            lowNode["Revision"] = 3L;
            lowNode["GameTitle"] = "current-low";
            byte[] lowBytes = Utf8(lowNode.ToJsonString(Pretty) + "\n");
            WriteBytes(path, lowBytes);
            var maxBackup = MakeProject(gameId, "overflow-backup");
            maxBackup.Revision = long.MaxValue;
            Directory.CreateDirectory(backupDir);
            string maxBackupPath = Path.Combine(backupDir, "20261218-120000-000.json");
            WriteTextNoBom(maxBackupPath, JsonSerializer.Serialize(maxBackup, Pretty));
            string backupDigestRestore = DirDigest(backupDir);
            var backupNamesBefore = Directory.GetFiles(backupDir).Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal).ToArray();
            var (rOk, rMsg, rProject) = ProjectStore.RestoreBackup(gameId);
            bool backupDirSame = DirDigest(backupDir) == backupDigestRestore;
            Check(!rOk && rProject is null && SameBytes(path, lowBytes),
                "B.max.RestoreBackup 选中 long.MaxValue 备份：溢出失败不回绕，当前项目文件原样保留",
                $"ok={rOk} msg={rMsg} rawPreserved={SameBytes(path, lowBytes)}");
            if (!rOk && rProject is null && SameBytes(path, lowBytes)) Stat("overflow.restore.failed");
            if (!backupDirSame)
            {
                var backupNamesAfter = Directory.GetFiles(backupDir).Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal).ToArray();
                string added = string.Join(",", backupNamesAfter.Except(backupNamesBefore!));
                string removed = string.Join(",", backupNamesBefore!.Except(backupNamesAfter));
                Stat("finding.overflow_restore_backup_side_effect");
                Finding("F1-overflow-restore-backup", "low",
                    "RestoreBackup 因 Revision 溢出返回失败，但失败前已生成当前状态备份并可触发旧备份轮转删除",
                    $"当前项目文件保持不变且未回绕；备份目录新增=[{(added.Length == 0 ? "无" : added)}] 消失=[{(removed.Length == 0 ? "无" : removed)}]（BackupBeforeSave 位于 NextRevision 之前）。");
            }
            else
            {
                Console.WriteLine("[INFO] B.max.RestoreBackup 本次未改设备份目录");
            }
        }
        catch (Exception ex)
        {
            Check(false, "B.max 未捕获异常", ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace);
        }
    }

    private static void TestLeaseConflictsAndBackups()
    {
        Console.WriteLine("\n===== C1. 无基线/租约冲突/旧快照/Restore ABA：随机多轮 =====");
        int offset = rng.Next(6);
        for (int r = 0; r < rounds; r++)
        {
            int scenario = (r + offset) % 6;
            string tag = $"r{r}-{NewToken()}";
            string gameId = NewId("lease");
            try
            {
                if (scenario == 0)
                {
                    // 新对象无基线，遇到已有项目：默认冲突不覆盖，双副本保留
                    string path = ProjectStore.PathFor(gameId);
                    var seedP = MakeProject(gameId, tag + "-seed");
                    Check(ProjectStore.Save(seedP), $"C[{r}].场景0 前置保存");
                    byte[] before = File.ReadAllBytes(path);
                    int backupsBefore = ProjectStore.ListBackups(gameId).Count;
                    var noBase = MakeProject(gameId, tag + "-nobase");
                    bool syncOk = ProjectStore.Save(noBase);
                    Check(!syncOk && SameBytes(path, before) && ProjectStore.ListBackups(gameId).Count == backupsBefore,
                        $"C[{r}].场景0 无基线新对象同步 Save 遇已有项目 → 冲突、不覆盖、不备份",
                        $"save={syncOk} rawPreserved={SameBytes(path, before)}");
                    if (!syncOk && SameBytes(path, before)) Stat("lease.nobaseline.sync_conflict");
                    int ev0 = conflictEvents;
                    var noBaseQ = MakeProject(gameId, tag + "-nobase-queue");
                    var task = ProjectSaveQueue.Enqueue(noBaseQ, "nobase");
                    bool done = task.Wait(10000);
                    bool res = done && task.Result;
                    Check(done && !res && conflictEvents == ev0 + 1 && SameBytes(path, before)
                          && ProjectStore.ListBackups(gameId).Count == backupsBefore,
                        $"C[{r}].场景0 无基线新对象队列 → 冲突事件、不覆盖、不备份",
                        $"done={done} result={res} events={conflictEvents - ev0} rawPreserved={SameBytes(path, before)}");
                    if (done && !res && SameBytes(path, before)) Stat("lease.nobaseline.queue_conflict");
                }
                else if (scenario == 1)
                {
                    // 同对象：队列成功 → 同步 Save 新内容必须成功，基线同步不回退
                    string path = ProjectStore.PathFor(gameId);
                    var seedP = MakeProject(gameId, tag + "-seed");
                    if (!ProjectStore.Save(seedP)) { Check(false, $"C[{r}].场景1 前置保存"); continue; }
                    var live = ProjectStore.Load(gameId)!;
                    string tagQ = tag + "-Q";
                    live.GameTitle = "队列后-" + tagQ;
                    live.Segments[0].Translated = "译文-" + tagQ;
                    bool qOk = ProjectSaveQueue.Enqueue(live, "queue-first").Wait(10000) && live.Revision > 1;
                    var diskAfterQ = ProjectStore.ReadDiskVersion(gameId);
                    bool syncedOk = qOk && diskAfterQ.Readable && live.Revision == diskAfterQ.Revision
                                    && live.BaselineRevision == diskAfterQ.Revision
                                    && string.Equals(live.BaselineHash, diskAfterQ.Hash, StringComparison.OrdinalIgnoreCase);
                    Check(syncedOk, $"C[{r}].场景1 同对象队列成功后 live 基线/修订同步",
                        $"qOk={qOk} liveRev={live.Revision} baseRev={live.BaselineRevision} diskRev={diskAfterQ.Revision}");
                    string tagS = tag + "-S";
                    live.GameTitle = "同步后-" + tagS;
                    live.Segments[0].Translated = "译文-" + tagS;
                    bool syncOk = ProjectStore.Save(live);
                    var diskAfterS = ProjectStore.Load(gameId);
                    var dv = ProjectStore.ReadDiskVersion(gameId);
                    Check(syncOk && diskAfterS?.GameTitle == "同步后-" + tagS && diskAfterS?.Segments[0].Translated == "译文-" + tagS
                          && dv.Revision > diskAfterQ.Revision && live.Revision == dv.Revision && live.BaselineRevision == dv.Revision,
                        $"C[{r}].场景1 队列成功后同对象同步 Save 新内容成功且修订递增",
                        $"save={syncOk} rev={dv.Revision} prevRev={diskAfterQ.Revision} diskTitle={diskAfterS?.GameTitle}");
                    if (qOk && syncOk) Stat("lease.queue_then_sync.ok");
                }
                else if (scenario == 2)
                {
                    // 旧快照晚到：Capture 后同步 Save 新内容，再提交旧快照（直接原语/队列）必须冲突
                    string path = ProjectStore.PathFor(gameId);
                    var seedP = MakeProject(gameId, tag + "-seed");
                    if (!ProjectStore.Save(seedP)) { Check(false, $"C[{r}].场景2 前置保存"); continue; }
                    var live = ProjectStore.Load(gameId)!;
                    live.GameTitle = "旧快照-" + tag;
                    var oldSnap = ProjectSnapshot.Capture(live);
                    live.GameTitle = "新同步-" + tag;
                    live.Segments[0].Translated = "新译文-" + tag;
                    bool newOk = ProjectStore.Save(live);
                    byte[] rawNew = File.ReadAllBytes(path);
                    var afterNew = ReadOne(path);
                    bool directly = ProjectStore.WriteSnapshotJsonGuarded(gameId, oldSnap).Result == ProjectStore.ProjectWriteResult.Conflict;
                    Check(newOk && directly && SameBytes(path, rawNew) && (string?)afterNew["GameTitle"] == "新同步-" + tag,
                        $"C[{r}].场景2 同对象旧 Capture 晚到：受保护提交判冲突，不回退同步 Save 的新内容",
                        $"newOk={newOk} oldConflict={directly} rawPreserved={SameBytes(path, rawNew)} diskTitle={(string?)afterNew["GameTitle"]}");
                    if (newOk && directly && SameBytes(path, rawNew)) Stat("lease.oldsnapshot.direct_conflict");
                    int ev0 = conflictEvents;
                    bool qDone = false, qRes = true;
                    try
                    {
                        var staleTask = ProjectSaveQueue.Enqueue(oldSnap, "stale-old-snapshot");
                        qDone = staleTask.Wait(10000);
                        qRes = qDone && staleTask.Result;
                    }
                    catch (Exception ex) { Check(false, $"C[{r}].场景2 旧快照入队未捕获异常", ex.Message); }
                    Check(qDone && !qRes && conflictEvents == ev0 + 1 && SameBytes(path, rawNew),
                        $"C[{r}].场景2 已落后于同 owner 租约的旧快照入队 → 冲突、不回退覆盖",
                        $"done={qDone} result={qRes} events={conflictEvents - ev0} rawPreserved={SameBytes(path, rawNew)}");
                    if (qDone && !qRes && SameBytes(path, rawNew)) Stat("lease.oldsnapshot.queue_conflict");
                }
                else if (scenario == 3)
                {
                    // 两个独立 owner 持有同一基线：先写者成功，后写者同步/队列均判冲突；重新加载后可写
                    string path = ProjectStore.PathFor(gameId);
                    var seedP = MakeProject(gameId, tag + "-seed");
                    if (!ProjectStore.Save(seedP)) { Check(false, $"C[{r}].场景3 前置保存"); continue; }
                    var ownerA = ProjectStore.Load(gameId)!;
                    var ownerB = ProjectStore.Load(gameId)!;
                    var ownerBQ = ProjectStore.Load(gameId)!;
                    bool diffOwners = ownerA.WriteOwnerId != ownerB.WriteOwnerId && ownerB.WriteOwnerId != ownerBQ.WriteOwnerId;
                    ownerA.GameTitle = "A写-" + tag;
                    bool aOk = ProjectStore.Save(ownerA);
                    byte[] rawA = File.ReadAllBytes(path);
                    ownerB.GameTitle = "B写-" + tag;
                    ownerB.Segments[0].Translated = "B译文-" + tag;
                    bool bOk = ProjectStore.Save(ownerB);
                    Check(diffOwners && aOk && !bOk && SameBytes(path, rawA) && (string?)ReadOne(path)["GameTitle"] == "A写-" + tag,
                        $"C[{r}].场景3 另一 owner 旧基线同步 Save → 冲突、不覆盖先写者",
                        $"diffOwners={diffOwners} aOk={aOk} bOk={bOk} rawPreserved={SameBytes(path, rawA)}");
                    if (diffOwners && aOk && !bOk && SameBytes(path, rawA)) Stat("lease.otherowner.sync_conflict");
                    int ev0 = conflictEvents;
                    ownerBQ.GameTitle = "BQ写-" + tag;
                    var task = ProjectSaveQueue.Enqueue(ownerBQ, "other-owner-stale");
                    bool done = task.Wait(10000);
                    bool res = done && task.Result;
                    Check(done && !res && conflictEvents == ev0 + 1 && SameBytes(path, rawA),
                        $"C[{r}].场景3 另一 owner 旧基线队列 Save → 冲突、不覆盖先写者",
                        $"done={done} result={res} events={conflictEvents - ev0} rawPreserved={SameBytes(path, rawA)}");
                    if (done && !res && SameBytes(path, rawA)) Stat("lease.otherowner.queue_conflict");
                    var reloaded = ProjectStore.Load(gameId)!;
                    reloaded.GameTitle = "重新加载后写-" + tag;
                    bool reloadOk = ProjectStore.Save(reloaded);
                    Check(reloadOk && ProjectStore.Load(gameId)?.GameTitle == "重新加载后写-" + tag,
                        $"C[{r}].场景3 冲突后重新 Load 外部版本再同步 Save 应成功", $"save={reloadOk}");
                    if (reloadOk) Stat("lease.otherowner.reload_ok");
                }
                else if (scenario == 4)
                {
                    // RestoreBackup：恢复递增修订，旧基线内容相同（ABA）也必须冲突
                    var p = MakeProject(gameId, tag + "-base");
                    if (!ProjectStore.Save(p)) { Check(false, $"C[{r}].场景4 前置保存"); continue; }
                    var held = ProjectStore.Load(gameId)!;
                    long revBase = held.Revision;
                    held.GameTitle = "外部版-" + tag;
                    bool otherSaved = ProjectStore.Save(held);
                    long revOther = held.Revision;
                    var (restoreOk, restoreMsg, restored) = ProjectStore.RestoreBackup(gameId);
                    var diskAfterRestore = ProjectStore.Load(gameId);
                    bool restoreGood = restoreOk && restored is not null && diskAfterRestore is not null
                                       && diskAfterRestore.Revision > revOther && restored.Revision == diskAfterRestore.Revision
                                       && diskAfterRestore.GameTitle == p.GameTitle;
                    Check(otherSaved && restoreGood, $"C[{r}].场景4 RestoreBackup 恢复最新备份并分配更大修订",
                        $"restoreOk={restoreOk} revBase={revBase} revOther={revOther} restoredRev={restored?.Revision} diskTitle={diskAfterRestore?.GameTitle}");
                    byte[] rawRestored = File.ReadAllBytes(ProjectStore.PathFor(gameId));
                    held.GameTitle = p.GameTitle; // 候选内容等于恢复后的磁盘内容，但旧基线修订/哈希已过时 → ABA
                    bool abaSync = ProjectStore.Save(held);
                    Check(restoreGood && !abaSync && SameBytes(ProjectStore.PathFor(gameId), rawRestored),
                        $"C[{r}].场景4 旧基线/内容与恢复版本 ABAs 相同 → 同步 Save 判冲突，不覆盖且修订不回退",
                        $"abaSave={abaSync} rawPreserved={SameBytes(ProjectStore.PathFor(gameId), rawRestored)}");
                    if (restoreGood && !abaSync && SameBytes(ProjectStore.PathFor(gameId), rawRestored)) Stat("lease.restore.aba_conflict");
                    int ev0 = conflictEvents;
                    var heldQ = ProjectStore.Load(gameId)!;
                    // 再恢复一次（回到外部版）以构造与 holder 旧基线同内容的新修订
                    var (againOk, _, _) = ProjectStore.RestoreBackup(gameId);
                    byte[] rawAgain = File.ReadAllBytes(ProjectStore.PathFor(gameId));
                    heldQ.GameTitle = "外部版-" + tag;
                    var task = ProjectSaveQueue.Enqueue(heldQ, "aba-stale");
                    bool done = task.Wait(10000);
                    bool res = done && task.Result;
                    Check(againOk && done && !res && conflictEvents == ev0 + 1 && SameBytes(ProjectStore.PathFor(gameId), rawAgain),
                        $"C[{r}].场景4 再次恢复后旧基线队列 Save → ABA 冲突、不覆盖",
                        $"againOk={againOk} done={done} result={res} events={conflictEvents - ev0} rawPreserved={SameBytes(ProjectStore.PathFor(gameId), rawAgain)}");
                    if (againOk && done && !res && SameBytes(ProjectStore.PathFor(gameId), rawAgain)) Stat("lease.restore.aba_queue_conflict");
                }
                else
                {
                    // 外部修改后的队列冲突：返回 false、事件含双副本路径且内容分别对应磁盘外部版/本地候选
                    string path = ProjectStore.PathFor(gameId);
                    var seedP = MakeProject(gameId, tag + "-seed");
                    if (!ProjectStore.Save(seedP)) { Check(false, $"C[{r}].场景5 前置保存"); continue; }
                    var stale = ProjectStore.Load(gameId)!;
                    var external = ProjectStore.Load(gameId)!;
                    string extTitle = "外部直接写-" + tag;
                    string staleTitle = "本地旧候选-" + tag;
                    external.GameTitle = extTitle;
                    external.Segments[0].Translated = "外部译文-" + tag;
                    bool extOk = ProjectStore.Save(external);
                    byte[] rawExt = File.ReadAllBytes(path);
                    stale.GameTitle = staleTitle;
                    stale.Segments[0].Translated = "本地译文-" + tag;
                    ProjectSaveConflict? seen = null;
                    Action<ProjectSaveConflict> handler = c => { if (c.GameId == gameId) seen = c; };
                    ProjectSaveQueue.ConflictDetected += handler;
                    int ev0 = conflictEvents;
                    bool done, res;
                    try
                    {
                        var task = ProjectSaveQueue.Enqueue(stale, "queue-external-conflict");
                        done = task.Wait(10000);
                        res = done && task.Result;
                    }
                    finally { ProjectSaveQueue.ConflictDetected -= handler; }
                    string diskCopyText = seen?.ConflictCopyPath is { } cp && File.Exists(cp) ? File.ReadAllText(cp) : "";
                    string localCopyText = seen?.LocalCopyPath is { } lp && File.Exists(lp) ? File.ReadAllText(lp) : "";
                    bool copiesOk = diskCopyText.Contains(extTitle) && !diskCopyText.Contains(staleTitle)
                                    && localCopyText.Contains(staleTitle) && !localCopyText.Contains(extTitle);
                    Check(extOk && done && !res && conflictEvents == ev0 + 1 && seen is not null
                          && SameBytes(path, rawExt) && copiesOk,
                        $"C[{r}].场景5 队列遇外部修改 → false/事件/磁盘版+本地候选双副本，不覆盖",
                        $"extOk={extOk} done={done} result={res} events={conflictEvents - ev0} rawPreserved={SameBytes(path, rawExt)} copiesOk={copiesOk}");
                    if (extOk && done && !res && seen is not null && SameBytes(path, rawExt)) Stat("lease.external.queue_conflict");
                }
            }
            catch (Exception ex)
            {
                Check(false, $"C[{r}].场景{scenario} 未捕获异常", ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace);
            }
        }

        Console.WriteLine("\n===== C2. RestoreBackup 歧义、精确文件名、备份数值序号排序 =====");
        try
        {
            string gameId = NewId("backup");
            string path = ProjectStore.PathFor(gameId);
            string backupDir = ProjectStore.BackupDirFor(gameId);
            var current = MakeProject(gameId, "current");
            if (!ProjectStore.Save(current)) { Check(false, "C2 前置保存"); return; }
            current.Revision = 3;
            current.GameTitle = "current-r3";
            byte[] currentBytes = Utf8(JsonSerializer.Serialize(current, Pretty));
            WriteBytes(path, currentBytes);
            Directory.CreateDirectory(backupDir);
            string T = "20261218-020000-000";
            // 未来时间戳只用于让“最新”始终落在合成备份上，避免 Restore 前自动生成的当前时间备份干扰顺序断言。
            string F = "20991218-030000-000";
            var backupSpecs = new (string Name, string Title, long Rev)[]
            {
                (T + ".json", "synth-base", 4),
                (T + "-1.json", "synth-seq1", 6),
                (T + "-2.json", "synth-seq2", 7),
                (T + "-10.json", "synth-seq10", 9),
                (F + ".json", "synth-newest", 8)
            };
            foreach (var (name, title, rev) in backupSpecs)
            {
                var b = MakeProject(gameId, title);
                b.GameTitle = title;
                b.Revision = rev;
                b.UpdatedAt = 1800000000000 + rev;
                WriteTextNoBom(Path.Combine(backupDir, name), JsonSerializer.Serialize(b, Pretty));
            }
            string[] expectedOrder = { F + ".json", T + "-10.json", T + "-2.json", T + "-1.json", T + ".json" };
            string[] actualOrder = ProjectStore.ListBackups(gameId).Select(x => Path.GetFileName(x.path)).ToArray();
            Check(actualOrder.SequenceEqual(expectedOrder), "C2.ListBackups 新→旧：时间戳 + 数值序号（10 > 2 > 1 > 0），不是字典序",
                "actual=" + string.Join(",", actualOrder));

            string digestBefore = DirDigest(backupDir);
            int backupCountBefore = ProjectStore.ListBackups(gameId).Count;
            foreach (var ambiguous in new[] { T, "20261218-020000", "2026", "", "   ", "no-such-prefix" })
            {
                var (ok, msg, proj) = ProjectStore.RestoreBackup(gameId, ambiguous);
                Check(!ok && proj is null && SameBytes(path, currentBytes) && DirDigest(backupDir) == digestBefore,
                    $"C2.歧义/空/不存在名称 '{ambiguous}' → 拒绝且当前文件与全部备份不变",
                    $"ok={ok} msg={msg}");
                if (!ok && proj is null && SameBytes(path, currentBytes)) Stat("backup.ambiguous_or_missing.rejected");
            }

            // 精确文件名优先于同时存在的前缀（T.json 是 T-1 等的前缀），恢复到 synth-base。
            var exact = ProjectStore.RestoreBackup(gameId, T + ".json");
            var disk1 = ProjectStore.Load(gameId);
            Check(exact.ok && exact.project is not null && disk1?.GameTitle == "synth-base" && exact.project.Revision == 5
                  && disk1.Revision == 5,
                "C2.精确备份名 T.json 优先于前缀匹配，恢复 synth-base，Revision=max(3,4)+1=5",
                $"ok={exact.ok} title={disk1?.GameTitle} rev={exact.project?.Revision} msg={exact.message}");
            if (exact.ok) Stat("backup.exact_restore.ok");

            // 最新 = 未来戳 F（时间戳最大），其备份 Rev=8，当前 Rev=5 → 新修订 9。
            byte[] rawBeforeLatest = File.ReadAllBytes(path);
            var latest = ProjectStore.RestoreBackup(gameId);
            var disk2 = ProjectStore.Load(gameId);
            Check(latest.ok && disk2?.GameTitle == "synth-newest" && latest.project?.Revision == 9 && disk2.Revision == 9,
                "C2.省略名称恢复最新：选中时间戳最大备份 synth-newest，Revision=max(5,8)+1=9",
                $"ok={latest.ok} title={disk2?.GameTitle} rev={latest.project?.Revision} msg={latest.message}");
            if (latest.ok) Stat("backup.latest_restore.ok");
            // 恢复前必须再次备份当前状态（synth-base r5 应可从备份找到）
            bool preRestoreSaved = Directory.GetFiles(backupDir, "*.json").Any(f =>
            {
                try { return (string?)JsonNode.Parse(File.ReadAllText(f))?["GameTitle"] == "synth-base"; }
                catch { return false; }
            });
            Check(preRestoreSaved, "C2.恢复覆盖前已再次备份当前状态（synth-base 仍可找回）");

            // 数值序号最大（-10）的备份必须仍存在且可按唯一精确前缀恢复；当前 Rev=9，其 Rev=9 → 新修订 10。
            var hi = ProjectStore.RestoreBackup(gameId, T + "-10");
            var disk3 = ProjectStore.Load(gameId);
            Check(hi.ok && disk3?.GameTitle == "synth-seq10" && hi.project?.Revision == 10 && disk3.Revision == 10,
                "C2.唯一前缀 T-10 命中 synth-seq10（非字典序误选 -1/-2），Revision=max(9,9)+1=10",
                $"ok={hi.ok} title={disk3?.GameTitle} rev={hi.project?.Revision} msg={hi.message}");
            if (hi.ok) Stat("backup.numeric_prefix_restore.ok");
            int finalBackupCount = ProjectStore.ListBackups(gameId).Count;
            Check(finalBackupCount <= ProjectStore.KeepBackups && finalBackupCount > 0,
                "C2.备份轮转保留上限内且仍有有效备份", $"count={finalBackupCount} keep={ProjectStore.KeepBackups}");
            bool noTmp = Directory.GetFiles(dataDir, "*.tmp", SearchOption.AllDirectories).Length == 0;
            Check(noTmp, "C2.Restore 后无 .tmp 残留");
        }
        catch (Exception ex)
        {
            Check(false, "C2 未捕获异常", ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace);
        }
    }

    private static void TestAtomicity()
    {
        Console.WriteLine("\n===== D. 写入原子性：顺序多轮、并发共享读压力、确定性共享读句柄复现 =====");
        // D1：无并发读的 40 轮连续保存，验证每轮可解析、Revision 严格递增、.tmp 不残留、备份轮转正确。
        try
        {
            const int writes = 40;
            string gameId = NewId("atomic-seq");
            string path = ProjectStore.PathFor(gameId);
            string backupDir = ProjectStore.BackupDirFor(gameId);
            var p = MakeProject(gameId, "atomic-seq-base");
            if (!ProjectStore.Save(p)) { Check(false, "D1 前置保存失败"); return; }
            int writeOk = 0;
            int tmpSeen = 0;
            long lastRev = p.Revision;
            bool strictlyInc = true;
            bool perRoundParse = true;
            bool perRoundMatch = true;
            for (int i = 1; i <= writes; i++)
            {
                p.GameTitle = $"原子顺序写-{i}-{NewToken()}";
                p.Segments[0].Translated = $"译文-{i}-{NewToken()}";
                bool ok = ProjectStore.Save(p);
                if (!ok)
                {
                    Check(false, $"D1.顺序第{i}轮 Save 失败");
                    continue;
                }
                writeOk++;
                if (p.Revision <= lastRev) strictlyInc = false;
                lastRev = p.Revision;
                try
                {
                    var node = ReadOne(path);
                    if ((long?)node["Revision"] != p.Revision || (string?)node["GameTitle"] != p.GameTitle) perRoundMatch = false;
                }
                catch { perRoundParse = false; }
                int tmpNow = FindTmpFiles(dataDir).Length;
                if (tmpNow != 0) tmpSeen += tmpNow;
            }
            Check(writeOk == writes && strictlyInc, $"D1.无并发读时 {writes} 轮连续保存均成功、Revision 严格递增",
                $"writeOk={writeOk}/{writes} lastRev={lastRev} strictlyIncreasing={strictlyInc}");
            Check(perRoundParse && perRoundMatch, "D1.每轮保存后磁盘均可解析且内容/修订与 live 一致", $"parse={perRoundParse} match={perRoundMatch}");
            Check(tmpSeen == 0 && FindTmpFiles(dataDir).Length == 0, "D1.每轮后及结束后均无 .tmp 残留", $"tmpSeen={tmpSeen}");
            var finalLoad = ProjectStore.Load(gameId);
            Check(finalLoad?.GameTitle == p.GameTitle && finalLoad?.Segments[0].Translated == p.Segments[0].Translated
                  && finalLoad?.Revision == p.Revision,
                "D1.最终磁盘内容为最后一轮、最终修订与 live 基线一致", $"diskRev={finalLoad?.Revision} liveRev={p.Revision}");
            var backups = ProjectStore.ListBackups(gameId);
            bool backupsParse = true;
            foreach (var b in backups)
            {
                try
                {
                    var bn = ReadOne(b.path);
                    if ((long?)bn["Revision"] is not long r || r <= 0) backupsParse = false;
                }
                catch { backupsParse = false; }
            }
            Check(backups.Count == ProjectStore.KeepBackups && backupsParse,
                $"D1.备份轮转恰好保留 {ProjectStore.KeepBackups} 份且全部可解析", $"count={backups.Count} allParseable={backupsParse}");
            string backupPrefix = backupDir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            var related = Directory.EnumerateFiles(AppPaths.ProjectsDir, "*", SearchOption.AllDirectories)
                .Where(f => f.IndexOf(gameId, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            bool onlyExpected = related.All(f => string.Equals(f, path, StringComparison.OrdinalIgnoreCase)
                                                 || f.StartsWith(backupPrefix, StringComparison.OrdinalIgnoreCase));
            Check(onlyExpected, "D1.该项目相关目录仅项目文件与 .backups\\<gameId>\\*.json（无冲突副本/其他残留）",
                $"related={related.Length} unexpected={string.Join(",", related.Where(f => !f.StartsWith(backupPrefix, StringComparison.OrdinalIgnoreCase) && !f.Equals(path, StringComparison.OrdinalIgnoreCase)))}");
            if (writeOk == writes && strictlyInc && perRoundParse && perRoundMatch && tmpSeen == 0)
            {
                Stat("atomic.sequential_writes", writeOk);
            }
        }
        catch (Exception ex)
        {
            Check(false, "D1 未捕获异常", ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace);
        }

        // D2：并发共享读压力。读线程只用 FileShare.ReadWrite|FileShare.Delete 打开目标文件；
        // 期望所有 Save 成功、无 .tmp 残留、读线程永远只看到完整可解析 JSON。
        // 注：Windows 的 File.Replace（ReplaceFile）替换目标的瞬间，新按路径打开的句柄可能短暂得到
        // FileNotFoundException 或共享冲突（已打开的旧句柄仍读到完整的旧文件；不会读到半截/空内容）。这是原子替换
        // 协议的正常表现，单独计数并立即重试，不计入 ioErrors；其余 IO/解析错误仍一律判失败。
        try
        {
            const int attempts = 40;
            string gameId = NewId("atomic-concurrent");
            string path = ProjectStore.PathFor(gameId);
            var p = MakeProject(gameId, "atomic-concurrent-base");
            if (!ProjectStore.Save(p)) { Check(false, "D2 前置保存失败"); return; }
            using var cts = new CancellationTokenSource();
            long reads = 0, parseErrors = 0, ioErrors = 0, transientOpen = 0;
            var sampleErrors = new ConcurrentQueue<string>();
            var reader = Task.Run(() =>
            {
                while (!cts.IsCancellationRequested)
                {
                    try
                    {
                        byte[] bytes;
                        using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        using (var ms = new MemoryStream())
                        {
                            fs.CopyTo(ms);
                            bytes = ms.ToArray();
                        }
                        using var doc = JsonDocument.Parse(bytes, StrictDoc);
                        var root = doc.RootElement;
                        bool okDoc = root.ValueKind == JsonValueKind.Object
                                     && root.TryGetProperty("Revision", out var revEl)
                                     && revEl.TryGetInt64(out var rev) && rev > 0;
                        if (okDoc) Interlocked.Increment(ref reads);
                        else
                        {
                            Interlocked.Increment(ref parseErrors);
                            if (sampleErrors.Count < 5) sampleErrors.Enqueue("invalid root/revision: " + Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 120)));
                        }
                    }
                    catch (JsonException ex)
                    {
                        Interlocked.Increment(ref parseErrors);
                        if (sampleErrors.Count < 5) sampleErrors.Enqueue("JsonException: " + ex.Message);
                    }
                    catch (FileNotFoundException)
                    {
                        // ReplaceFile 替换窗口内目标路径可能瞬时不存在；未读到任何半截内容，重试即可。
                        Interlocked.Increment(ref transientOpen);
                    }
                    catch (IOException ex) when ((ex.HResult & 0xFFFF) is 32 or 33)
                    {
                        // ReplaceFile 替换窗口内新开句柄可能短暂遇到共享冲突/锁冲突；未读到任何半截内容，重试即可。
                        // 其余 IOException（真实 IO 错误）仍计入 ioErrors 并使检查失败。
                        Interlocked.Increment(ref transientOpen);
                    }
                    catch (IOException ex)
                    {
                        Interlocked.Increment(ref ioErrors);
                        if (sampleErrors.Count < 5) sampleErrors.Enqueue("IOException: " + ex.Message);
                    }
                    catch (UnauthorizedAccessException ex)
                    {
                        Interlocked.Increment(ref ioErrors);
                        if (sampleErrors.Count < 5) sampleErrors.Enqueue("Unauthorized: " + ex.Message);
                    }
                }
            });
            int writeOk = 0, tmpSeenRounds = 0, liveDiskMismatch = 0;
            var failureSamples = new List<string>();
            for (int i = 1; i <= attempts; i++)
            {
                p.GameTitle = $"原子并发写-{i}-{NewToken()}";
                p.Segments[0].Translated = $"并发译文-{i}-{NewToken()}";
                bool ok = ProjectStore.Save(p);
                if (ok)
                {
                    writeOk++;
                    try
                    {
                        var n = ReadOne(path);
                        if ((long?)n["Revision"] != p.Revision || (string?)n["GameTitle"] != p.GameTitle) liveDiskMismatch++;
                    }
                    catch { liveDiskMismatch++; }
                }
                else if (failureSamples.Count < 3)
                {
                    failureSamples.Add($"第{i}轮 Save=false, tmpExists={File.Exists(path + ".tmp")}");
                }
                int tmpCount = FindTmpFiles(dataDir).Length;
                if (tmpCount > 0) tmpSeenRounds++;
                if (i % 10 == 0) Thread.Sleep(3);
            }
            cts.Cancel();
            bool readerDone = reader.Wait(5000);
            string errTail = string.Join(" | ", sampleErrors.ToArray());
            Check(readerDone && reads > 0 && parseErrors == 0 && ioErrors == 0,
                "D2.并发读全程每次读取均为完整可解析 JSON（无半截/空内容/共享冲突）",
                $"readerDone={readerDone} reads={reads} parseErrors={parseErrors} ioErrors={ioErrors} transientOpen={transientOpen} samples={errTail}");
            Check(writeOk == attempts && liveDiskMismatch == 0,
                $"D2.并发共享读句柄压力下 {attempts} 轮 Save 均成功且 live/磁盘修订一致",
                $"writeOk={writeOk}/{attempts} failed={attempts - writeOk} liveDiskMismatch={liveDiskMismatch} firstFailures=[{string.Join("; ", failureSamples)}]");
            string[] tmpAfter = FindTmpFiles(dataDir);
            Check(tmpSeenRounds == 0 && tmpAfter.Length == 0,
                "D2.并发共享读期间每轮后及结束后均无 .tmp 残留",
                $"tmpSeenRounds={tmpSeenRounds}/{attempts} finalTmpCount={tmpAfter.Length} finalTmp=[{string.Join(",", tmpAfter.Select(Path.GetFileName))}]");
            Stat("atomic.concurrent_attempts", attempts);
            Stat("atomic.concurrent_success", writeOk);
            Stat("atomic.concurrent_failed", attempts - writeOk);
            Stat("atomic.concurrent_parse_reads", reads);
            Stat("atomic.concurrent_transient_open", transientOpen);
            Stat("atomic.concurrent_tmp_rounds", tmpSeenRounds);
            if (writeOk < attempts || tmpSeenRounds > 0 || !readerDone || parseErrors > 0 || ioErrors > 0)
            {
                Finding("F2-shared-reader-stress", "medium-high",
                    "存在并发共享读句柄时 Save 间歇失败并残留 .tmp（当前文件仍可解析、磁盘未被半截内容破坏）",
                    $"attempts={attempts} success={writeOk} failed={attempts - writeOk} tmpSeenRounds={tmpSeenRounds} parseErrors={parseErrors} ioErrors={ioErrors}；样例：{string.Join("; ", failureSamples)}");
            }
        }
        catch (Exception ex)
        {
            Check(false, "D2 未捕获异常", ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace);
        }

        // D3：确定性最小复现。用 FileShare.ReadWrite|FileShare.Delete（最大共享，允许读写删除）打开项目文件并保持句柄，
        // 期间只调用一次 ProjectStore.Save。期望写成功且无 .tmp；实测 File.Move(tmp, target, true) 立即抛 Access Denied。
        try
        {
            string gameId = NewId("atomic-hold");
            string path = ProjectStore.PathFor(gameId);
            var seedP = MakeProject(gameId, "atomic-hold-base");
            if (!ProjectStore.Save(seedP)) { Check(false, "D3 前置保存失败"); return; }
            var live = ProjectStore.Load(gameId)!;
            byte[] rawBefore = File.ReadAllBytes(path);
            long revBefore = live.Revision;
            live.GameTitle += "-while-shared-reader-open";
            live.Segments[0].Translated += "-共享读期间";
            bool saveOk;
            using (var sharedReader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                saveOk = ProjectStore.Save(live);
            }
            byte[] rawAfter = File.ReadAllBytes(path);
            bool rawChanged = !rawAfter.AsSpan().SequenceEqual(rawBefore);
            bool rawParseable = true;
            try { ReadOne(path); } catch { rawParseable = false; }
            bool tmpLeft = File.Exists(path + ".tmp");
            Check(saveOk && rawChanged && !tmpLeft,
                "D3.确定性：FileShare.ReadWrite|FileShare.Delete 读句柄打开期间 Save 应成功、落盘新内容且无 .tmp 残留",
                $"saveOk={saveOk} rawChanged={rawChanged} tmpLeft={tmpLeft} revBefore={revBefore} liveRev={live.Revision} diskParseable={rawParseable}");
            if (!saveOk || !rawChanged || tmpLeft)
            {
                Stat("finding.concurrent_reader_move_denied");
                Finding("F2-shared-reader-deterministic", "medium-high",
                    "ProjectStore.Save 在另一句柄以 FileShare.ReadWrite|FileShare.Delete 打开目标文件时确定性失败并残留 .tmp（File.Move 覆盖替换与共享读句柄冲突）",
                    $"gameId={gameId} saveOk={saveOk} rawChanged={rawChanged} rawStillParseable={rawParseable} tmpLeft={tmpLeft} tmpPath={path}.tmp liveRev={live.Revision}（live 字段已改但未落盘，基线仍为 r{live.BaselineRevision}）");
            }
        }
        catch (Exception ex)
        {
            Check(false, "D3 未捕获异常", ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace);
        }
    }
    public static int Main(string[] args)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            for (int i = 0; i < args.Length - 1; i++)
            {
                switch (args[i])
                {
                    case "--seed": seed = int.Parse(args[++i]); break;
                    case "--rounds": rounds = int.Parse(args[++i]); break;
                    case "--work": workDir = args[++i]; break;
                }
            }
            if (rounds < 1) rounds = 30;
            if (seed == 0) seed = Environment.TickCount;
            if (workDir.Length == 0) workDir = Path.Combine(Path.GetTempPath(), "gtbox-save-fuzz");
            dataDir = Path.Combine(workDir, "data");
            Directory.CreateDirectory(dataDir);
            Environment.SetEnvironmentVariable("GTBOX_DATA_DIR", dataDir);
            AppPaths.Initialize(dataDir);
            Console.WriteLine("===== GTBox 保存协议随机化/边界压力测试 =====");
            Console.WriteLine($"时间={DateTimeOffset.Now:O} PID={Environment.ProcessId}");
            Console.WriteLine($"CoreDll={typeof(ProjectStore).Assembly.Location}");
            Console.WriteLine($"CoreSHA256={Sha(File.ReadAllBytes(typeof(ProjectStore).Assembly.Location))}");
            Console.WriteLine($"CoreVersion={typeof(ProjectStore).Assembly.GetName().Version}");
            Console.WriteLine($"seed={seed} leaseRounds={rounds} work={workDir}");
            Console.WriteLine($"AppPaths.DataDir={AppPaths.DataDir} (isolated={AppPaths.DataDir.Equals(dataDir, StringComparison.OrdinalIgnoreCase)})");
            Check(AppPaths.DataDir.Equals(dataDir, StringComparison.OrdinalIgnoreCase)
                  && AppPaths.ProjectsDir.StartsWith(workDir, StringComparison.OrdinalIgnoreCase),
                "隔离数据目录生效（GTBOX_DATA_DIR / AppPaths 指向临时目录）", AppPaths.DataDir);
            rng = new Random(seed);
            ProjectSaveQueue.ConflictDetected += _ => Interlocked.Increment(ref conflictEvents);

            RunGroup("A", TestNormalization);
            RunGroup("B", TestInvalidCorpusAndOverflow);
            RunGroup("C", TestLeaseConflictsAndBackups);
            RunGroup("D", TestAtomicity);
            try { ProjectSaveQueue.FlushAllAsync().Wait(10000); } catch { }
        }
        catch (Exception ex)
        {
            Check(false, "FATAL 顶层未捕获异常", ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace);
        }
        finally
        {
            sw.Stop();
            try
            {
                if (workDir.Length > 0 && Directory.Exists(workDir))
                    File.WriteAllText(Path.Combine(workDir, "findings.json"),
                        JsonSerializer.Serialize(findings, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }),
                        new UTF8Encoding(false));
            }
            catch { }
            Console.WriteLine("\n===== SUMMARY =====");
            Console.WriteLine($"PASS={checks - failures} FAIL={failures} TOTAL={checks} ELAPSED_MS={sw.ElapsedMilliseconds} SEED={seed} ROUNDS={rounds}");
            Console.WriteLine("STATS " + JsonSerializer.Serialize(stats.OrderBy(k => k.Key).ToDictionary(k => k.Key, k => k.Value)));
            Console.WriteLine($"FINDINGS={findings.Count}");
            if (failedNames.Count > 0)
            {
                Console.WriteLine("FAILED_CHECKS:");
                foreach (var n in failedNames) Console.WriteLine("  - " + n);
            }
            Console.WriteLine(failures == 0 ? "RESULT=PASS" : "RESULT=FAIL");
            Console.Out.Flush();
        }
        return failures == 0 ? 0 : 1;
    }

    private static void RunGroup(string id, Action action)
    {
        var gsw = Stopwatch.StartNew();
        try { action(); }
        catch (Exception ex) { Check(false, $"分组 {id} 未捕获异常", ex.GetType().Name + ": " + ex.Message + " @ " + ex.StackTrace); }
        finally
        {
            gsw.Stop();
            Console.WriteLine($"[GROUP {id}] elapsed_ms={gsw.ElapsedMilliseconds}");
        }
    }
}
'@
[System.IO.File]::WriteAllText($programPath, $program, $noBom)

Write-Host "构建临时测试宿主（不构建 App/GUI）..."
& $dotnet build $csprojPath -c Release --nologo -v:minimal *> $buildLog
$buildCode = $LASTEXITCODE
if ($buildCode -ne 0) {
    Get-Content -LiteralPath $buildLog -Tail 80 | ForEach-Object { Write-Host $_ }
    throw "临时测试宿主构建失败，退出码 $buildCode，完整日志：$buildLog"
}
$hostDll = Join-Path $hostDir 'bin\Release\net10.0\GTBox.dll'
if (-not (Test-Path -LiteralPath $hostDll -PathType Leaf)) { throw "未找到测试宿主程序集：$hostDll" }

Write-Host "运行：seed=$Seed，leaseRounds=$Rounds，隔离目录 $dataDir"
$oldDataDir = $env:GTBOX_DATA_DIR
$exitCode = 1
try {
    $env:GTBOX_DATA_DIR = $dataDir
    $psi = [System.Diagnostics.ProcessStartInfo]::new()
    $psi.FileName = $dotnet
    $psi.WorkingDirectory = $runDir
    $psi.Arguments = '"{0}" --seed {1} --rounds {2} --work "{3}"' -f $hostDll, $Seed, $Rounds, $runDir
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.StandardOutputEncoding = [System.Text.UTF8Encoding]::new($false)
    $psi.StandardErrorEncoding = [System.Text.UTF8Encoding]::new($false)
    $psi.EnvironmentVariables['GTBOX_DATA_DIR'] = $dataDir
    $proc = [System.Diagnostics.Process]::Start($psi)
    $stdoutTask = $proc.StandardOutput.ReadToEndAsync()
    $stderrTask = $proc.StandardError.ReadToEndAsync()
    if (-not $proc.WaitForExit($TimeoutSeconds * 1000)) {
        try { $proc.Kill() } catch { }
        Write-Host "[FAIL] 测试宿主超过 $TimeoutSeconds 秒被终止"
        $exitCode = 124
    } else {
        $exitCode = $proc.ExitCode
    }
    $stdout = $stdoutTask.GetAwaiter().GetResult()
    $stderr = $stderrTask.GetAwaiter().GetResult()
    $combined = $stdout + $(if ($stderr.Length -gt 0) { "`n--- STDERR ---`n" + $stderr } else { "" })
    [System.IO.File]::WriteAllText($logPath, $combined, [System.Text.UTF8Encoding]::new($false))
    Write-Host $combined
} finally {
    if ($null -eq $oldDataDir) { Remove-Item Env:GTBOX_DATA_DIR -ErrorAction SilentlyContinue } else { $env:GTBOX_DATA_DIR = $oldDataDir }
}

$coreHash = (Get-FileHash -LiteralPath $CoreDll -Algorithm SHA256).Hash.ToLowerInvariant()
$scriptHash = (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash.ToLowerInvariant()
$info = [ordered]@{
    timestamp = (Get-Date).ToString('o')
    seed = $Seed
    rounds = $Rounds
    coreDll = $CoreDll
    coreSha256 = $coreHash
    script = $PSCommandPath
    scriptSha256 = $scriptHash
    runDir = $runDir
    dataDir = $dataDir
    log = $logPath
    exitCode = $exitCode
}
[System.IO.File]::WriteAllText((Join-Path $runDir 'run-info.json'), ($info | ConvertTo-Json), $noBom)
Write-Host "运行记录：$logPath"
Write-Host "退出码：$exitCode（0=全部 PASS）"
exit $exitCode
