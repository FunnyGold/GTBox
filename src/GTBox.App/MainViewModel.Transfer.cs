using System.IO;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>翻译中心统一导入/导出译文：一个入口探测/选择格式后再分派到既有流程。</summary>
public partial class MainViewModel
{
    private async Task ImportTranslationAsync()
    {
        if (Busy) return;
        var path = Ui.PickFile("译文文件|*.csv;*.jsonl;*.ndjson;*.json;*.gtbpack;*.gtboxpatch;*.zip|所有文件|*.*",
            "选择要导入的译文文件（分片整套导入请选择 _index.csv；只导入单张分片 CSV 直接选该文件）");
        if (string.IsNullOrWhiteSpace(path)) return;
        // 只读探测放后台线程；不执行、不解压到磁盘、不改任何数据。
        var detected = await Task.Run(() => PortableText.DetectTranslationFormat(path));
        // 弹窗确认/手选在 UI 线程（await 已回到 UI 上下文）。
        var chosen = Ui.ChooseTranslationTransferFormat("import", detected, path);
        if (string.IsNullOrWhiteSpace(chosen)) return;
        try
        {
            switch (chosen)
            {
                case "csv":
                case "jsonl":
                case "json":
                    await ImportTextAsync(path, chosen);
                    break;
                case "split":
                    await ImportSplitAsync(path);
                    break;
                case "assetpack":
                    await ImportAssetPackInteractiveAsync(path);
                    break;
                case "gamepatch":
                    await ImportGamePatchInteractiveAsync(path);
                    break;
                default:
                    Ui.Error("不支持的译文格式：" + chosen);
                    break;
            }
        }
        catch (Exception ex)
        {
            Ui.Error("导入失败（" + chosen + "）：" + ex.Message);
        }
    }

    private async Task ExportTranslationAsync()
    {
        if (Project is null) { Ui.Info("先选一个游戏并提取文本。"); return; }
        var format = Ui.ChooseTranslationTransferFormat("export", null, null);
        if (string.IsNullOrWhiteSpace(format)) return;
        switch (format)
        {
            case "csv": await ExportCsvAsync(); break;
            case "jsonl": await ExportJsonLinesAsync(); break;
            case "split": await ExportSplitAsync(); break;
            case "json": await ExportJsonAsync(); break;
            case "assetpack": await ExportAssetPackInteractiveAsync(); break;
            case "gamepatch": await ExportGamePatchInteractiveAsync(); break;
            default: Ui.Error("不支持的导出格式：" + format); break;
        }
    }

    private async Task ImportTextAsync(string path, string format)
    {
        if (Project is null)
        {
            Ui.Info("还没有选中游戏的翻译项目。\n\n先在游戏库选中游戏、点「提取」把原文读出来，再导入译文。");
            return;
        }
        if (Project.Segments.Count == 0)
        {
            Ui.Info("当前游戏还没有提取到任何原文（0 条），所以没有东西可以匹配。\n\n先点「提取」，再导入译文。");
            return;
        }
        var project = Project;
        try
        {
            var res = await Task.Run(() => PortableText.Import(project, path, format));
            await ProjectSaveQueue.Enqueue(project, "import");
            ApplyFilter();
            RefreshStats();
            StatusText = "导入：" + res.Summary;
            if (res.Updated > 0 || res.Matched > 0)
            {
                Ui.Info("导入完成。" + res.Summary);
                return;
            }

            // 一条都没匹配上：保留原有诊断，把“文件里有什么、项目里有什么”摆出来。
            var (fileCount, sample) = PortableText.PeekKeys(path);
            var projectSample = string.Join("\n", project.Segments.Take(3)
                .Select(s => "· " + (s.Original.Length > 60 ? s.Original[..60] + "…" : s.Original)));
            var fileSample = sample.Count == 0 ? "（读不出条目）" :
                string.Join("\n", sample.Select(k => "· " + (k.Length > 60 ? k[..60] + "…" : k)));
            var probe = project.Segments.Take(200).ToList();
            var looksTranslated = !IsCjkLanguage(Settings.SourceLang) && probe.Count > 0 &&
                                  probe.Count(s => HasCjk(s.Original)) > probe.Count * 0.5;
            var translatedHint = looksTranslated
                ? "\n\n⚠ 当前项目里的原文看起来已经是中文——多半是在已经应用过译文的文件上重新提取了。\n" +
                  "   请先还原原始文件再提取，否则英文译文一条也匹配不上。\n"
                : "";
            Ui.Error($"没有匹配到任何条目。\n\n" +
                     $"文件里：{fileCount} 条\n当前项目：{project.Segments.Count} 条\n\n" +
                     $"文件前几条：\n{fileSample}\n\n项目前几条：\n{projectSample}{translatedHint}\n\n" +
                     "常见原因：\n" +
                     "· 在已经应用过译文的文件上重新提取了（项目里的原文已经变成中文）——先用还原包/备份恢复原始文件，再提取\n" +
                     "· 选错了游戏（导入只匹配当前选中的那个游戏）\n" +
                     "· 文件是从另一个游戏导出的");
        }
        catch (Exception ex)
        {
            Ui.Error("导入失败（" + format + "）：" + ex.Message);
        }
    }

    private async Task ImportSplitAsync(string path)
    {
        if (Project is null)
        {
            Ui.Info("还没有选中游戏的翻译项目。\n\n先在游戏库选中游戏、点「提取」把原文读出来，再导入译文。");
            return;
        }
        if (Project.Segments.Count == 0)
        {
            Ui.Info("当前游戏还没有提取到任何原文（0 条），所以没有东西可以匹配。\n\n先点「提取」，再导入译文。");
            return;
        }
        var project = Project;
        try
        {
            var res = await Task.Run(() => PortableText.ImportSplit(project, path));
            if (res.Files == 0)
            {
                var missing = res.MissingShards.Count > 0 ? "\n\n缺失/跳过分片：" + string.Join("、", res.MissingShards) : "";
                Ui.Error("没有可导入的分片 CSV。\n\n请选择含有效 _index.csv 的分片导出目录（_index.csv 需含「导出文件」列）；只导入单张分片 CSV 请直接选该分片文件（自动按 CSV 单文件导入）。_index.csv 不会当作译文导入。" + missing);
                return;
            }
            await ProjectSaveQueue.Enqueue(project, "import");
            ApplyFilter();
            RefreshStats();
            StatusText = "导入（分片）：" + res.Summary;
            var detail = res.SplitDetail;
            if (res.Updated > 0 || res.Matched > 0)
            {
                Ui.Info("分片导入完成。" + res.Summary + (detail.Length > 0 ? "\n\n各分片：\n" + detail : ""));
                return;
            }
            Ui.Error("没有匹配到任何条目。\n\n" + res.Summary + (detail.Length > 0 ? "\n\n各分片：\n" + detail : "") +
                     "\n\n请确认选中的分片来自当前项目，且原文没有被修改。");
        }
        catch (Exception ex)
        {
            Ui.Error("分片导入失败：" + ex.Message);
        }
    }
}
