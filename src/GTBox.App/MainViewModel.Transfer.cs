using System.IO;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>翻译中心统一导入/导出译文：一个入口探测/选择格式后再分派到既有流程。</summary>
public partial class MainViewModel
{
    private async Task ImportTranslationAsync()
    {
        if (Busy) return;
        var path = Ui.PickFile("译文/翻译工程|*.gtbproj;*.csv;*.jsonl;*.ndjson;*.json;*.gtbpack;*.gtboxpatch;*.zip|所有文件|*.*",
            "选择要导入的译文文件（分片整套导入请选择 _index.csv；只导入单张分片 CSV 直接选该文件）");
        if (string.IsNullOrWhiteSpace(path)) return;
        // 只读探测放后台线程；不执行、不解压到磁盘、不改任何数据。
        var detected = path.EndsWith(ProjectFileFormat.Extension, StringComparison.OrdinalIgnoreCase)
            ? "gtbproj"
            : await Task.Run(() => PortableText.DetectTranslationFormat(path));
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
                case "gtbproj":
                    await ImportTranslationProjectAsync(path);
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
            case "gtbproj": await ExportTranslationProjectAsync(); break;
            case "csv": await ExportCsvAsync(); break;
            case "jsonl": await ExportJsonLinesAsync(); break;
            case "split": await ExportSplitAsync(); break;
            case "json": await ExportJsonAsync(); break;
            case "assetpack": await ExportAssetPackInteractiveAsync(); break;
            case "gamepatch": await ExportGamePatchInteractiveAsync(); break;
            default: Ui.Error("不支持的导出格式：" + format); break;
        }
    }

    /// <summary>Round106：导出完整 .gtbproj 工程；默认文件名与目录=当前游戏 RootDir。当前活动工程走队列原子保存，另存路径写完整工程不改变活动基线。</summary>
    private async Task ExportTranslationProjectAsync()
    {
        var project = Project; var game = SelectedGame;
        if (project is null) { Ui.Info("先选一个游戏并提取文本。"); return; }
        var defaultName = ProjectFileFormat.DefaultFileName(project.GameTitle, project.TargetLang);
        var path = Ui.SaveFile("GTBox 翻译工程 (*.gtbproj)|*.gtbproj", defaultName, "保存翻译工程 .gtbproj（推荐；注入/后续读取用）", ExportDefaultDirectory);
        if (string.IsNullOrWhiteSpace(path)) return;
        if (!path.EndsWith(ProjectFileFormat.Extension, StringComparison.OrdinalIgnoreCase)) path += ProjectFileFormat.Extension;
        try
        {
            if (game is not null && ProjectStore.GetActiveProjectPath(game.Id) is { Length: > 0 } active
                && string.Equals(Path.GetFullPath(path), Path.GetFullPath(active), StringComparison.OrdinalIgnoreCase))
            {
                var ok = await ProjectSaveQueue.Enqueue(project, "export-gtbproj");
                if (!ok) { Ui.Error("保存翻译工程失败：当前工程版本冲突或文件不可写。\n可点「选择翻译文件…」或再次导出到其他位置（外部工程）。"); return; }
            }
            else if (!ProjectStore.SaveCopyToPath(project, path, out var error))
            {
                Ui.Error("保存翻译工程失败：" + error + "\n可重新选择其他位置（外部工程）保存。");
                return;
            }
            if (game is not null) { RefreshTranslationFileStatusForGame(game); }
            StatusText = "已保存翻译工程：" + path;
            Ui.Info("已保存完整翻译工程（.gtbproj）：\n" + path + "\n\n后续可继续用 GTBox 打开/导入该工程。");
        }
        catch (Exception ex) { Ui.Error("保存翻译工程失败：" + ex.Message); }
    }

    /// <summary>Round106：导入 .gtbproj 校验签名/版本/语言/段落；不匹配需确认；作为当前活动工程（外部则记住外部路径，不覆盖文件内容）。</summary>
    private async Task ImportTranslationProjectAsync(string path)
    {
        var game = SelectedGame;
        if (game is null) { Ui.Info("先在游戏库选一个游戏，再导入翻译工程。"); return; }
        TranslationProject? incoming; string error;
        try
        {
            var raw = await Task.Run(() => File.ReadAllText(path));
            if (!ProjectFileFormat.TryReadValidProject(raw, out incoming, out error) || incoming is null)
            { Ui.Error("导入翻译工程失败：" + error + "\n未修改当前项目/未记住该文件。"); return; }
        }
        catch (Exception ex) { Ui.Error("读取翻译工程失败：" + ex.Message); return; }
        if ((!string.IsNullOrWhiteSpace(incoming.GameId) && !string.Equals(incoming.GameId, game.Id, StringComparison.OrdinalIgnoreCase))
            || !string.Equals(incoming.TargetLang, Settings.TargetLang, StringComparison.OrdinalIgnoreCase))
        {
            if (!Ui.Confirm($"所选工程与当前游戏/目标语言不一致：\n\n工程游戏：{incoming.GameTitle}（{incoming.GameId}）\n当前游戏：{game.DisplayTitle}（{game.Id}）\n工程目标语言：{incoming.TargetLang} / 当前：{Settings.TargetLang}\n\n仍要作为当前外部工程使用吗？", "翻译工程不匹配"))
                return;
        }
        try { await ProjectSaveQueue.FlushAllAsync(); } catch { }
        if (!ReferenceEquals(SelectedGame, game)) return;
        if (!ProjectFileService.SaveSelection(game, path, out var selErr)) { Ui.Error("使用翻译工程失败：" + selErr); return; }
        _unmigratedLegacyGameIds.Remove(game.Id);
        ProjectStore.SetActiveProjectPath(game.Id, path);
        TranslationProject? loaded;
        try { loaded = ProjectStore.Load(game.Id); } catch { loaded = null; }
        if (loaded is null) { Ui.Error("读取翻译工程失败：无法按有效工程加载。"); return; }
        Settings.SourceLang = loaded.SourceLang;
        Settings.TargetLang = loaded.TargetLang;
        OnPropertyChanged(nameof(SelectedSourceLang));
        OnPropertyChanged(nameof(SelectedTargetLang));
        Project = loaded;
        RefreshTranslationFileStatusForGame(game);
        StatusText = "已导入翻译工程：" + Path.GetFileName(path);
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
