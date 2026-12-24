using System.IO;
using System.Windows.Input;
using GTBox.Core;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>
/// Unity 游戏的「运行时汉化包」导出 / 导入（XUnity.AutoTranslator 格式）。
/// GTBox 不注入进程，只生成 XUnity 认的译文表；用户在游戏里装一次 BepInEx + XUnity 即可。
/// </summary>
public partial class MainViewModel
{
    public AsyncRelayCommand ExportXUnityCommand { get; private set; } = null!;
    public AsyncRelayCommand ImportXUnityCommand { get; private set; } = null!;

    private void InitXUnity()
    {
        ExportXUnityCommand = new AsyncRelayCommand(ExportXUnityAsync,
            () => Project is not null && !Busy && Project.DoneCount > 0);
        ImportXUnityCommand = new AsyncRelayCommand(ImportXUnityAsync,
            () => Project is not null && !Busy);
    }

    /// <summary>导出提示：说明这是给 XUnity.AutoTranslator 用的，Unity 只能靠运行时替换。</summary>
    public string XUnityHintText =>
        "Unity 游戏没有能安全改写的文本资源（IL2CPP 的类型信息在 GameAssembly.dll 里），" +
        "所以走社区通用做法：装一次 BepInEx + XUnity.AutoTranslator，GTBox 只负责生成它的译文表。";

    private async Task ExportXUnityAsync()
    {
        var project = Project;
        if (project is null) return;
        if (project.DoneCount == 0) { Ui.Info("还没有已翻译的条目。"); return; }

        var dir = Ui.PickFolder("选择 Translation 目录（建议放到 BepInEx\\Translation\\ 下）", ExportDefaultDirectory);
        if (string.IsNullOrWhiteSpace(dir)) return;

        try
        {
            var (count, path) = await Task.Run(() => UnityXUnity.Export(project, dir));
            if (count == 0) { Ui.Info("没有可导出的译文。"); return; }
            StatusText = $"已导出 {count} 条 XUnity 译文";
            if (Ui.Confirm($"已导出 {count} 条译文到：\n{path}\n\n" +
                           "用法：把 Translation 目录放到 BepInEx\\Translation\\ 下（或游戏根目录\\Translation\\），" +
                           "在 XUnity 里选对应语言，重启游戏即生效。\n\n现在打开这个目录吗？", "导出完成"))
                Ui.OpenFolder(Path.GetDirectoryName(Path.GetDirectoryName(path)) ?? dir);
        }
        catch (Exception ex)
        {
            Log.Error(ex.ToString());
            Ui.Error("导出失败：" + ex.Message);
        }
    }

    private async Task ImportXUnityAsync()
    {
        var project = Project;
        if (project is null) return;

        var dir = Ui.PickFolder("选择 XUnity 的 Translation 目录（会递归读取里面的 .txt）");
        if (string.IsNullOrWhiteSpace(dir)) return;
        if (!Directory.Exists(dir)) { Ui.Error("目录不存在：" + dir); return; }

        try
        {
            int added = 0;
            var (matched, entries, files) = await Task.Run(() => UnityXUnity.Import(project, dir, out added));
            if (entries == 0)
            {
                Ui.Info("这个目录里没读到译文（XUnity 的译文表是「原文=译文」一行一条的 .txt）。");
                return;
            }
            await ProjectSaveQueue.Enqueue(project, "xunity-import");
            MarkTranslationsEdited();
            RefreshPipeline();
            RefreshCommands();
            StatusText = $"已导入 XUnity 译文：匹配 {matched} 条";
            Ui.Info($"读了 {files.Count} 个文件、{entries} 条缓存条目，匹配到项目里已有 {matched} 条" +
                    (added > 0 ? $"，回填新增 {added} 条原文（XUnity 缓存里项目还没有的文本；原文=原文的自缓存只回填为待翻译）" : "") + "。" +
                    (matched == 0 && added == 0 ? "\n\n一条都没匹配上：多半是原文和游戏里的实际文本不完全一致（大小写/空格/换行）。" : ""));
        }
        catch (Exception ex)
        {
            Log.Error(ex.ToString());
            Ui.Error("导入失败：" + ex.Message);
        }
    }
}
