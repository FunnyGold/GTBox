using System.Text.Json;
using System.Text.Json.Nodes;
using GTBox.Core.Engines;
using GTBox.Core.Models;

// 独立只读探针：验证“开启 AllowTrailingCommas 后两个 JSON 有多少条通过 GenericTextFilter”，不回写。
var root = args.Length > 0 ? args[0] : @"E:\Downloads\DeepSeek\gtbox-compat-20261221\new-engines2\games\wifes";
var options = new ExtractionOptions();
var tolerant = new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };
var totalStrict = 0;
var totalTolerant = 0;
var totalAdded = 0;
foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "dialogue"), "*.json").OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
{
    var text = File.ReadAllText(file);
    var rel = "dialogue/" + Path.GetFileName(file);
    JsonNode strict = null, loose = null;
    string strictErr = null;
    try { strict = JsonNode.Parse(text); } catch (Exception ex) { strictErr = ex.Message; }
    try { loose = JsonNode.Parse(text, null, tolerant); }
    catch (Exception ex)
    {
        Console.WriteLine($"{rel}\tSTRICT={(strict != null ? "ok" : "fail")}\tTOLERANT_FAIL={ex.Message}");
        continue;
    }
    var strictStrings = new List<string>();
    if (strict != null) Collect(strict, "", strictStrings);
    else Collect(loose, "", strictStrings);
    var looseStrings = new List<string>();
    Collect(loose, "", looseStrings);
    var strictAccepted = strictStrings.Count(s => GenericTextFilter.IsLikelyGameText(s, options));
    var looseTexts = new List<string>();
    var loosePaths = new List<string>();
    CollectWithPath(loose, "", loosePaths, looseTexts);
    var accepted = new List<(string path, string text)>();
    for (int i = 0; i < looseTexts.Count; i++)
        if (GenericTextFilter.IsLikelyGameText(looseTexts[i], options)) accepted.Add((loosePaths[i], looseTexts[i]));
    var normalized = loose.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    string roundtrip = "n/a";
    try
    {
        var back = JsonNode.Parse(normalized);
        var backStrings = new List<string>(); Collect(back, "", backStrings);
        roundtrip = (backStrings.Count == looseStrings.Count && backStrings.SequenceEqual(looseStrings)) ? "strict-valid+text-equal" : "strict-valid-but-text-diff";
    }
    catch (Exception ex) { roundtrip = "roundtrip-fail:" + ex.Message; }
    var acceptedFile = accepted.Count;
    if (strict != null) { totalStrict += strictAccepted; totalTolerant += looseAccepted(acceptedFile); }
    else { totalTolerant += looseAccepted(acceptedFile); totalAdded += acceptedFile; }
    Console.WriteLine($"{rel}\tSTRICT={(strict != null ? "ok" : "fail")}\ttolerant=ok\tstrictAccepted={strictAccepted}\ttolerantAccepted={acceptedFile}\ttotalStrings={looseStrings.Count}\troundtrip={roundtrip}" + (strictErr != null ? $"\tstrictErr={strictErr.Split('\n')[0]}" : ""));
    if (strict == null)
    {
        foreach (var a in accepted) Console.WriteLine($"\tACCEPT\t{a.path}\t{a.text}");
        var rejected = looseTexts.Where(s => !GenericTextFilter.IsLikelyGameText(s, options)).ToList();
        Console.WriteLine($"\tREJECTED({rejected.Count}): " + string.Join(" | ", rejected.Select(s => s.Length > 60 ? s.Substring(0, 60) + "..." : s)));
    }
}
Console.WriteLine($"SUMMARY strictExistingFiles={totalStrict}\ttolerantExistingFiles={totalTolerant}\taddedFromTwoFiles={totalAdded}\tprojectedTotal={totalTolerant}");

static int looseAccepted(int x) => x;
static void Collect(JsonNode node, string path, List<string> output)
{
    switch (node)
    {
        case JsonObject obj:
            foreach (var kv in obj) Collect(kv.Value, string.IsNullOrEmpty(path) ? kv.Key : path + "." + kv.Key, output);
            break;
        case JsonArray arr:
            for (int i = 0; i < arr.Count; i++) Collect(arr[i], $"{path}[{i}]", output);
            break;
        case JsonValue v:
            if (v.TryGetValue<string>(out var s)) output.Add(s);
            break;
    }
}
static void CollectWithPath(JsonNode node, string path, List<string> paths, List<string> texts)
{
    switch (node)
    {
        case JsonObject obj:
            foreach (var kv in obj) CollectWithPath(kv.Value, string.IsNullOrEmpty(path) ? kv.Key : path + "." + kv.Key, paths, texts);
            break;
        case JsonArray arr:
            for (int i = 0; i < arr.Count; i++) CollectWithPath(arr[i], $"{path}[{i}]", paths, texts);
            break;
        case JsonValue v:
            if (v.TryGetValue<string>(out var s)) { paths.Add(path); texts.Add(s); }
            break;
    }
}
