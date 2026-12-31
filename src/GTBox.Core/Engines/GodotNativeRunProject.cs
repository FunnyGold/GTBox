using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace GTBox.Core.Engines;

/// <summary>T5-C（Round150）：C# 两阶段编排参数（baseline 观察→project→map→live 应用）。</summary>
public sealed class GodotNativeRunProjectOptions
{
    public string ProjectPath { get; init; } = "";
    public string GameExe { get; init; } = "";
    public string InjectorPath { get; init; } = "";
    public string DllPath { get; init; } = "";
    public string OutputDir { get; init; } = "";
    public string? BaselineCapture { get; init; }
    public string GameArgs { get; init; } = "";
    public int BaselineMs { get; init; } = 8000;
    public int ObserveMs { get; init; } = 20000;
    public int ReadyTimeoutMs { get; init; } = 20000;
    public int StopTimeoutMs { get; init; } = 20000;
    public bool PreserveRawKeys { get; init; }
    public bool EscapeLineBreaks { get; init; }
}

public sealed class GodotNativeRunProjectResult
{
    public bool Ok { get; init; }
    public int ExitCode { get; init; } = 1;
    public string Status { get; init; } = "failed";
    public string Error { get; init; } = "";
    public string OutputDir { get; init; } = "";
    public string SummaryPath { get; init; } = "";
    public int MapEntries { get; init; }
    public int EligibleUniqueKeys { get; init; }
    public string SelectionMode { get; init; } = "";
    public string CapturePath { get; init; } = "";
    public GodotNativeRunResult? Baseline { get; init; }
    public GodotNativeRunResult? Live { get; init; }
}

/// <summary>
/// T5-C（Round150）C# 两阶段编排（对应实验 run_project.py 的 baseline→map→live）：
/// ①baseline：无 map 启动游戏观察 --baseline-ms，安全停止并取其 capture.jsonl（或 --baseline-capture 复用已有真实捕获，不启动）；
/// ②GodotNativeMap 生成 live.map 与 stats（0 条则 fail-closed 不进入 live）；
/// ③live：--map-file live.map 再启动观察 --observe-ms，safe-stop 并校验报告；
/// ④写 run-summary.json；所有阶段失败不伪造 clean，输出目录必须为空/不存在。
/// </summary>
public static class GodotNativeRunProject
{
    public static GodotNativeRunProjectResult Run(GodotNativeRunProjectOptions o, Action<string> log)
    {
        if (string.IsNullOrWhiteSpace(o.ProjectPath) || !File.Exists(o.ProjectPath))
            return Fail(o, "找不到 TranslationProject：" + o.ProjectPath, 2, log);
        if (string.IsNullOrWhiteSpace(o.OutputDir))
            return Fail(o, "缺少 --out-dir（必须为空/不存在）", 2, log);
        var outDir = Path.GetFullPath(o.OutputDir);
        if (Directory.Exists(outDir) && Directory.EnumerateFileSystemEntries(outDir).Any())
            return Fail(o, "输出目录必须为空或不存在：" + outDir, 2, log);
        Directory.CreateDirectory(outDir);
        var summaryPath = Path.Combine(outDir, "run-summary.json");
        GodotNativeRunResult? baseline = null;
        string capture;
        string baselineMode;
        if (!string.IsNullOrWhiteSpace(o.BaselineCapture))
        {
            if (!File.Exists(o.BaselineCapture)) return Fail(o, "找不到 baseline capture：" + o.BaselineCapture, 2, log, outDir, summaryPath);
            capture = o.BaselineCapture;
            baselineMode = "reused";
            log("复用已有 baseline capture：" + capture + "（不启动 baseline）");
        }
        else
        {
            var bDir = Path.Combine(outDir, "baseline");
            log("阶段1/2 baseline 观察（无 map）：" + bDir);
            baseline = GodotNativeSession.Run(new GodotNativeRunOptions
            {
                GameExe = o.GameExe, InjectorPath = o.InjectorPath, DllPath = o.DllPath,
                MapFile = null, StateDir = bDir, GameArgs = o.GameArgs,
                ObserveMs = o.BaselineMs, ReadyTimeoutMs = o.ReadyTimeoutMs, StopTimeoutMs = o.StopTimeoutMs,
            }, log);
            if (!baseline.Ok)
            {
                var code = baseline.ExitCode == 0 ? 1 : baseline.ExitCode;
                WriteSummary(o, summaryPath, "baseline_failed", code, baseline, null, null, baseline.Error);
                log("结果：baseline 阶段失败（不作 live，不伪造 clean）；详见 " + summaryPath);
                return new GodotNativeRunProjectResult { Ok = false, ExitCode = code, Status = "baseline_failed", Error = baseline.Error, OutputDir = outDir, SummaryPath = summaryPath, Baseline = baseline };
            }
            capture = Path.Combine(bDir, "capture.jsonl");
            baselineMode = "launched";
        }

        GodotNativeMapResult map;
        try
        {
            map = GodotNativeMap.Write(o.ProjectPath, Path.Combine(outDir, "live.map"), capture, Path.Combine(outDir, "live.map.stats.json"), o.PreserveRawKeys, o.EscapeLineBreaks);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException or DecoderFallbackException or EncoderFallbackException or NotSupportedException)
        {
            WriteSummary(o, summaryPath, "map_failed", 2, baseline, null, null, ex.Message, capture);
            log("project→map 失败：" + ex.Message);
            return new GodotNativeRunProjectResult { Ok = false, ExitCode = 2, Status = "map_failed", Error = ex.Message, OutputDir = outDir, SummaryPath = summaryPath, Baseline = baseline, CapturePath = capture };
        }
        log($"project→map：entries={map.MapEntries} eligible={map.EligibleUniqueKeys} omitted={map.OmittedDueToBridgeCap} selection_mode={map.SelectionMode}");
        if (map.MapEntries == 0)
        {
            WriteSummary(o, summaryPath, "map_empty", 2, baseline, map, null, "project→map 产出 0 条（fail-closed）", capture);
            log("结果：map 0 条（fail-closed），不启动 live；详见 " + summaryPath);
            return new GodotNativeRunProjectResult { Ok = false, ExitCode = 2, Status = "map_empty", Error = "map_entries=0", OutputDir = outDir, SummaryPath = summaryPath, MapEntries = 0, EligibleUniqueKeys = map.EligibleUniqueKeys, SelectionMode = map.SelectionMode, Baseline = baseline, CapturePath = capture };
        }

        var lDir = Path.Combine(outDir, "live");
        log("阶段2/2 live 应用（--map-file " + Path.Combine(outDir, "live.map") + "）");
        var live = GodotNativeSession.Run(new GodotNativeRunOptions
        {
            GameExe = o.GameExe, InjectorPath = o.InjectorPath, DllPath = o.DllPath,
            MapFile = Path.Combine(outDir, "live.map"), StateDir = lDir, GameArgs = o.GameArgs,
            ObserveMs = o.ObserveMs, ReadyTimeoutMs = o.ReadyTimeoutMs, StopTimeoutMs = o.StopTimeoutMs,
        }, log);
        var ok = live.Ok;
        var exit = ok ? 0 : (live.ExitCode == 0 ? 1 : live.ExitCode);
        WriteSummary(o, summaryPath, ok ? "ok" : "live_failed", exit, baseline, map, live, live.Error, capture, baselineMode);
        log($"结果：status={(ok ? "ok" : "live_failed")} map_entries={map.MapEntries} live_clean={ok} summary={summaryPath}");
        return new GodotNativeRunProjectResult
        {
            Ok = ok, ExitCode = exit, Status = ok ? "ok" : "live_failed", Error = live.Error,
            OutputDir = outDir, SummaryPath = summaryPath, MapEntries = map.MapEntries,
            EligibleUniqueKeys = map.EligibleUniqueKeys, SelectionMode = map.SelectionMode, CapturePath = capture,
            Baseline = baseline, Live = live,
        };
    }

    private static GodotNativeRunProjectResult Fail(GodotNativeRunProjectOptions o, string error, int code, Action<string> log,
        string? outDir = null, string? summaryPath = null)
    {
        log("godotnative run-project 错误：" + error);
        if (!string.IsNullOrEmpty(outDir) && !string.IsNullOrEmpty(summaryPath))
            WriteSummary(o, summaryPath, "failed", code, null, null, null, error);
        return new GodotNativeRunProjectResult { Ok = false, ExitCode = code, Status = "failed", Error = error, OutputDir = outDir ?? "", SummaryPath = summaryPath ?? "" };
    }

    private static void WriteSummary(GodotNativeRunProjectOptions o, string summaryPath, string status, int exitCode,
        GodotNativeRunResult? baseline, GodotNativeMapResult? map, GodotNativeRunResult? live, string? error,
        string? capturePath = null, string baselineMode = "")
    {
        var root = new JsonObject
        {
            ["schema"] = 1,
            ["tool"] = "GTBox.Core/Engines/GodotNativeRunProject.cs (T5-C two-stage C# orchestration)",
            ["status"] = status,
            ["ok"] = status == "ok",
            ["exit_code"] = exitCode,
            ["error"] = error ?? "",
            ["project"] = o.ProjectPath,
            ["game"] = o.GameExe,
            ["output_dir"] = o.OutputDir,
            ["baseline_mode"] = string.IsNullOrEmpty(baselineMode) ? (o.BaselineCapture is null ? "launched" : "reused") : baselineMode,
            ["capture"] = capturePath,
            ["map"] = map is null ? null : new JsonObject
            {
                ["path"] = Path.Combine(o.OutputDir, "live.map"),
                ["entries"] = map.MapEntries,
                ["eligible_unique_keys"] = map.EligibleUniqueKeys,
                ["omitted_due_to_bridge_cap"] = map.OmittedDueToBridgeCap,
                ["selection_mode"] = map.SelectionMode,
                ["preserve_raw_keys"] = o.PreserveRawKeys,
                ["escape_line_breaks"] = o.EscapeLineBreaks,
            },
            ["baseline"] = baseline is null ? null : new JsonObject
            {
                ["ok"] = baseline.Ok, ["exit_code"] = baseline.ExitCode, ["state"] = baseline.State,
                ["bucket"] = baseline.Bucket, ["pid"] = baseline.Pid, ["hooks_installed"] = baseline.HooksInstalled,
                ["state_dir"] = baseline.StateDir,
            },
            ["live"] = live is null ? null : new JsonObject
            {
                ["ok"] = live.Ok, ["exit_code"] = live.ExitCode, ["state"] = live.State,
                ["bucket"] = live.Bucket, ["pid"] = live.Pid, ["hooks_installed"] = live.HooksInstalled,
                ["state_dir"] = live.StateDir,
                ["captured"] = ReportNumber(live.ReportJson, "ring_produced_captured"),
                ["applied"] = ReportNumber(live.ReportJson, "ring_produced_applied"),
                ["dropped_full"] = ReportNumber(live.ReportJson, "ring_dropped_full"),
                ["map_reload_attempts"] = ReportNumber(live.ReportJson, "map_reload_attempts"),
                ["map_reload_success"] = ReportNumber(live.ReportJson, "map_reload_success"),
                ["alive_after_observe"] = ReportBool(live.ReportJson, "alive_after_observe"),
                ["unload_worker_clean"] = ReportBool(live.ReportJson, "unload_worker_clean"),
                ["module_unloaded"] = ReportBool(live.ReportJson, "module_unloaded"),
                ["alive_after_unload"] = ReportBool(live.ReportJson, "alive_after_unload"),
                ["maps_configured"] = ReportNumber(live.ReportJson, "translation_maps_configured") ?? MapConfiguredCount(live.ReportJson),
            },
        };
        var json = root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        try
        {
            var tmp = summaryPath + ".tmp";
            File.WriteAllText(tmp, json.Replace("\r\n", "\n") + "\n", new UTF8Encoding(false));
            File.Move(tmp, summaryPath, true);
        }
        catch (IOException) { }
    }

    private static JsonNode? ReportNumber(string reportJson, string key)
    {
        try
        {
            using var doc = JsonDocument.Parse(reportJson);
            if (doc.RootElement.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var i)) return i;
        }
        catch (JsonException) { }
        return null;
    }

    private static JsonNode? ReportBool(string reportJson, string key)
    {
        try
        {
            using var doc = JsonDocument.Parse(reportJson);
            if (doc.RootElement.TryGetProperty(key, out var v) && (v.ValueKind == JsonValueKind.True || v.ValueKind == JsonValueKind.False)) return v.GetBoolean();
        }
        catch (JsonException) { }
        return null;
    }

    private static int? MapConfiguredCount(string reportJson)
    {
        try
        {
            using var doc = JsonDocument.Parse(reportJson);
            if (doc.RootElement.TryGetProperty("translation_maps_configured", out var v) && v.ValueKind == JsonValueKind.Array) return v.GetArrayLength();
        }
        catch (JsonException) { }
        return null;
    }
}
