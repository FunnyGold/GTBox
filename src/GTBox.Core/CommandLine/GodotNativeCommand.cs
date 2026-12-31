using System.IO;
using System.Text;
using System.Text.Json;
using GTBox.Core.Engines;

namespace GTBox.Core.CommandLine;

/// <summary>
/// T5-B（Round143）：Godot 原生桥只读版本桶校验 CLI（默认 opt-in；不注入、不启动、不写盘）。
/// 后续会话控制面/注入接线只能建立在“已知精确桶且校验通过”之上；未知桶/不匹配必须 fail-closed。
/// </summary>
public static class GodotNativeCommand
{
    public static int Run(string[] args)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var key = args[i].TrimStart('-');
            // --game-args 的值可能以 "--windowed ..." 开头：无条件消费下一个参数。
            if (key.Equals("game-args", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length) o[key] = args[++i];
            else o[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        }
        if (o.ContainsKey("list"))
        {
            Console.WriteLine("Godot 原生桥已知精确版本桶（只读）：");
            foreach (var b in GodotNativeBuckets.All)
            {
                Console.WriteLine($"  {b.Id}  sample={b.Sample}  file={b.FileSize}  image=0x{b.ImageSize:x}  early={(b.NeedsEarlyInject ? "yes" : "no")}");
                Console.WriteLine($"    sha256={b.Sha256}");
                foreach (var h in b.Hooks) Console.WriteLine($"    hook {h.Name} rva=0x{h.Rva:x} stolen={h.StolenLength} entry={h.ExpectedHex}");
            }
            return 0;
        }
        if (o.ContainsKey("map"))
        {
            if (!o.TryGetValue("project", out var project) || string.IsNullOrWhiteSpace(project) || project == "true"
                || !o.TryGetValue("out", out var outFile) || string.IsNullOrWhiteSpace(outFile) || outFile == "true")
            {
                Console.WriteLine("用法：godotnative --map --project <TranslationProject JSON> --out <file.map> [--capture <capture.jsonl>] [--report <stats.json>] [--preserve-raw-keys] [--escape-line-breaks]");
                Console.WriteLine("  说明：离线只读生成；与实验 project_to_map.py 语义对齐（筛选/规范化/64槽/线缆限制/capture 频次排序）；不启动/不注入/不改游戏文件。");
                return 1;
            }
            var capture = o.TryGetValue("capture", out var cp) && cp != "true" ? cp : null;
            var report = o.TryGetValue("report", out var rp) && rp != "true" ? rp : null;
            var preserveRaw = o.ContainsKey("preserve-raw-keys");
            var escapeLineBreaks = o.ContainsKey("escape-line-breaks");
            try
            {
                var mapResult = GodotNativeMap.Write(project, outFile, capture, report, preserveRaw, escapeLineBreaks);
                Console.WriteLine($"OK map_entries={mapResult.MapEntries} eligible_unique_keys={mapResult.EligibleUniqueKeys} omitted_due_to_bridge_cap={mapResult.OmittedDueToBridgeCap} selection_mode={mapResult.SelectionMode}");
                Console.WriteLine($"map={outFile}" + (report == null ? "" : $" report={report}"));
                return 0;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException
                or ArgumentException or DecoderFallbackException or EncoderFallbackException or NotSupportedException)
            {
                Console.WriteLine("godotnative map 错误：" + ex.Message);
                return 2;
            }
        }
        if (!o.TryGetValue("game", out var path) || string.IsNullOrWhiteSpace(path) || path == "true")
        {
            Console.WriteLine("用法：");
            Console.WriteLine("  godotnative --list                                      列出 4 个已知精确版本桶（只读）");
            Console.WriteLine("  godotnative --check --game <游戏目录或exe>               只读校验 exe 的 SHA-256/映像大小/入口字节是否匹配已知桶");
            Console.WriteLine("  godotnative --map --project <项目JSON> --out <file.map> [--capture <capture.jsonl>] [--report <stats.json>]");
            Console.WriteLine("                  [--preserve-raw-keys]（默认OFF；ON按raw original入map，native仍raw-exact，不自动规范化）");
            Console.WriteLine("                  [--escape-line-breaks]（默认OFF；ON允许CR/LF并写 # gtbox-map-exact=2，需配新injector；多行raw键需同时ON preserve-raw-keys）");
            Console.WriteLine("                                                          T5-C：C# project→map（离线只读；语义对齐实验 project_to_map.py）");
            Console.WriteLine("  godotnative --run --game <隔离副本exe> --injector <gtbox_inject64.exe> --dll <gtbox_godot_bridge.dll>");
            Console.WriteLine("                  [--observe-ms 8000] [--game-args \"--windowed --resolution 1024x576\"] [--state-dir <新空目录>] [--map-file <map>]");
            Console.WriteLine("                                                          T5-C 实验 opt-in 会话：校验精确桶→启动注入→等 hooks_installed→观察→stop.control 安全卸载→校验 report");
            Console.WriteLine("  godotnative --run-project --project <项目JSON> --game <隔离副本exe> --out-dir <新空目录> --injector <…> --dll <…>");
            Console.WriteLine("                  [--baseline-capture <capture.jsonl>] [--baseline-ms 8000] [--observe-ms 20000] [--game-args \"…\"]");
            Console.WriteLine("                  [--preserve-raw-keys] [--escape-line-breaks]（默认OFF；透传 GodotNativeMap.Generate）");
            Console.WriteLine("                                                          T5-C 两阶段编排：baseline 观察/复用 capture→C# project→map→live 应用→run-summary.json");
            Console.WriteLine("  说明：默认不注入/不启动游戏/不改 exe/pck/DLL；未知哈希返回 3（fail-closed），已知桶但头部/入口不匹配或读取失败返回 2，匹配返回 0。");
            Console.WriteLine("  --run 为实验 opt-in：不嵌入/不下载二进制，必须显式给出 --injector/--dll；仅用于隔离副本，不改 exe/pck/存档。");
            return 1;
        }
        if (Directory.Exists(path))
        {
            var exes = EngineDetector.FindCandidateExes(path);
            if (exes.Count == 0) { Console.WriteLine("目录里没有找到 exe：" + path); return 2; }
            path = exes[0];
        }
        if (!File.Exists(path)) { Console.WriteLine("找不到文件：" + path); return 2; }
        if (o.ContainsKey("run-project"))
        {
            if (!o.TryGetValue("injector", out var rpInj) || !o.TryGetValue("dll", out var rpDll))
            {
                Console.WriteLine("--run-project 需要显式 --injector <gtbox_inject64.exe> 与 --dll <gtbox_godot_bridge.dll>（实验二进制不嵌入产品/不自动下载）。");
                return 1;
            }
            if (!o.TryGetValue("project", out var rpProject) || string.IsNullOrWhiteSpace(rpProject) || rpProject == "true"
                || !o.TryGetValue("out-dir", out var rpOut) || string.IsNullOrWhiteSpace(rpOut) || rpOut == "true")
            {
                Console.WriteLine("用法：godotnative --run-project --project <TranslationProject JSON> --game <隔离副本exe> --out-dir <新空目录>");
            Console.WriteLine("        --injector <gtbox_inject64.exe> --dll <gtbox_godot_bridge.dll> [--baseline-capture <capture.jsonl>] [--preserve-raw-keys] [--escape-line-breaks]");
                Console.WriteLine("        [--baseline-ms 8000] [--observe-ms 20000] [--ready-timeout-ms 20000] [--stop-timeout-ms 20000] [--game-args \"…\"]");
                Console.WriteLine("  说明：baseline 无 map 观察（或复用 capture）→ GodotNativeMap 生成 live.map（0 条 fail-closed）→ live --map-file 应用 → run-summary.json；不嵌入/不下载二进制。");
                return 1;
            }
            var rpOpts = new GodotNativeRunProjectOptions
            {
                ProjectPath = rpProject, GameExe = path, InjectorPath = rpInj, DllPath = rpDll, OutputDir = rpOut,
                BaselineCapture = o.TryGetValue("baseline-capture", out var bc) && bc != "true" ? bc : null,
                GameArgs = o.GetValueOrDefault("game-args", ""),
                BaselineMs = int.TryParse(o.GetValueOrDefault("baseline-ms"), out var bm) && bm > 0 ? bm : 8000,
                ObserveMs = int.TryParse(o.GetValueOrDefault("observe-ms"), out var om2) && om2 > 0 ? om2 : 20000,
                ReadyTimeoutMs = int.TryParse(o.GetValueOrDefault("ready-timeout-ms"), out var rm2) && rm2 > 0 ? rm2 : 20000,
                StopTimeoutMs = int.TryParse(o.GetValueOrDefault("stop-timeout-ms"), out var sm2) && sm2 > 0 ? sm2 : 20000,
                PreserveRawKeys = o.ContainsKey("preserve-raw-keys"),
                EscapeLineBreaks = o.ContainsKey("escape-line-breaks"),
            };
            var rpResult = GodotNativeRunProject.Run(rpOpts, s => Console.WriteLine(s));
            Console.WriteLine($"summary={rpResult.SummaryPath}");
            if (rpResult.Ok)
            {
                Console.WriteLine($"结果：两阶段编排完成（status=ok，map_entries={rpResult.MapEntries}，live_clean=True；详见 summary）");
                return 0;
            }
            Console.WriteLine($"结果：两阶段编排失败（status={rpResult.Status}；未伪造 clean；详见 summary/上方日志）");
            return rpResult.ExitCode == 0 ? 1 : rpResult.ExitCode;
        }
        if (o.ContainsKey("run"))
        {
            if (!o.TryGetValue("injector", out var inj) || !o.TryGetValue("dll", out var dll))
            {
                Console.WriteLine("--run 需要显式 --injector <gtbox_inject64.exe> 与 --dll <gtbox_godot_bridge.dll>（实验二进制不嵌入产品/不自动下载）。");
                return 1;
            }
            var observe = int.TryParse(o.GetValueOrDefault("observe-ms"), out var om) && om > 0 ? om : 8000;
            var ready = int.TryParse(o.GetValueOrDefault("ready-timeout-ms"), out var rm) && rm > 0 ? rm : 20000;
            var stop = int.TryParse(o.GetValueOrDefault("stop-timeout-ms"), out var sm) && sm > 0 ? sm : 20000;
            var opts = new GodotNativeRunOptions
            {
                GameExe = path, InjectorPath = inj, DllPath = dll,
                MapFile = o.TryGetValue("map-file", out var mf) ? mf : null,
                StateDir = o.TryGetValue("state-dir", out var sd) ? sd : null,
                GameArgs = o.GetValueOrDefault("game-args", ""), ObserveMs = observe, ReadyTimeoutMs = ready, StopTimeoutMs = stop
            };
            var runResult = GodotNativeSession.Run(opts, s => Console.WriteLine(s));
            if (!string.IsNullOrEmpty(runResult.ReportJson))
            {
                Console.WriteLine("report 摘要：");
                foreach (var k in GodotNativeSession.ReportSummaryKeys)
                {
                    var v = GodotNativeSession.ReportField(runResult.ReportJson, k);
                    if (v is not null) Console.WriteLine($"  {k}={v}");
                }
            }
            Console.WriteLine($"state_dir={runResult.StateDir}");
            if (runResult.Ok)
            {
                Console.WriteLine($"结果：会话完成并安全卸载（bucket={runResult.Bucket}，pid={runResult.Pid}，module_unloaded/alive_after_unload/unload_worker_clean 均为 true）");
                return 0;
            }
            Console.WriteLine("结果：会话失败（未伪造 clean；详见上方错误/状态目录日志）");
            return runResult.ExitCode == 0 ? 1 : runResult.ExitCode;
        }
        var r = GodotNativeBuckets.Check(path);
        Console.WriteLine($"file={r.ExePath}");
        if (!string.IsNullOrEmpty(r.Sha256)) Console.WriteLine($"bytes={r.FileSize} sha256={r.Sha256}");
        if (r.Machine != 0) Console.WriteLine($"machine=0x{r.Machine:x4} magic=0x{r.Magic:x4} size_of_image=0x{r.ImageSize:x}");
        if (!string.IsNullOrEmpty(r.Error))
        {
            Console.WriteLine("错误：" + r.Error);
            Console.WriteLine("结果：无法校验（fail-closed；未注入、未启动游戏、未修改任何文件）");
            return 2;
        }
        Console.WriteLine($"bucket={(r.KnownBucket ? r.BucketId : "unknown")} known_bucket={r.KnownBucket} header_matches={r.HeaderMatches} entry_bytes_match={r.EntryBytesMatch}");
        foreach (var h in r.Hooks)
        {
            var raw = h.RawOffset is null ? "none" : $"0x{h.RawOffset.Value:x}";
            Console.WriteLine($"{h.Name}: rva=0x{h.Rva:x} raw={raw} stolen={h.StolenLength} bytes={h.ActualHex} matches={h.Matches}");
        }
        if (r.Matches)
        {
            var bucket = GodotNativeBuckets.All.First(b => b.Id == r.BucketId);
            Console.WriteLine($"结果：已知精确桶 {r.BucketId} 校验通过（{(bucket.NeedsEarlyInject ? "early-inject" : "suspended-inject")} 计划；本轮仅只读校验，未注入/未启动/未修改）");
            return 0;
        }
        if (!r.KnownBucket)
        {
            Console.WriteLine("结果：未知版本桶（SHA-256 不在已知桶中）→ fail-closed，后续不会注入/加载 DLL（未修改任何文件）");
            return 3;
        }
        Console.WriteLine("结果：已知桶哈希但头部/入口字节不匹配 → fail-closed，后续不会注入/加载 DLL（未修改任何文件）");
        return 2;
    }
}
