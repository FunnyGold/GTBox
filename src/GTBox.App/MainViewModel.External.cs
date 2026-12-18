using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using GTBox.Core.Models;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

namespace GTBox.App;

/// <summary>外部文件页的一行。</summary>
public sealed class ExternalRow : INotifyPropertyChanged
{
    public ExternalEntry Entry { get; }

    public ExternalRow(ExternalEntry entry) => Entry = entry;

    public string Key => Entry.Key;
    public string Locator => Entry.Locator;
    public string Source => Entry.Source;

    public string Target
    {
        get => Entry.Target;
        set
        {
            if (Entry.Target == value) return;
            Entry.Target = value;
            Raise();
        }
    }

    public void Refresh() => Raise();

    private void Raise([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class MainViewModel
{
    private ExternalDocument? _externalDoc;

    public ObservableCollection<ExternalRow> ExternalRows { get; } = new();

    public AsyncRelayCommand PickExternalFileCommand { get; private set; } = null!;
    public AsyncRelayCommand ReloadExternalCommand { get; private set; } = null!;
    public AsyncRelayCommand TranslateExternalCommand { get; private set; } = null!;
    public AsyncRelayCommand SaveExternalCommand { get; private set; } = null!;
    public AsyncRelayCommand SaveExternalAsCommand { get; private set; } = null!;
    public RelayCommand OpenExternalFolderCommand { get; private set; } = null!;

    private string _externalPath = "";
    public string ExternalPath
    {
        get => _externalPath;
        private set { _externalPath = value; OnPropertyChanged(); }
    }

    private string _externalFileText = "还没有选择文件。支持 .csv / .tsv / .json / .jsonl / .po / .txt";
    public string ExternalFileText
    {
        get => _externalFileText;
        private set { _externalFileText = value; OnPropertyChanged(); }
    }

    private string _externalInfoText = "";
    public string ExternalInfoText
    {
        get => _externalInfoText;
        private set { _externalInfoText = value; OnPropertyChanged(); }
    }

    private string _externalStatus = "";
    public string ExternalStatus
    {
        get => _externalStatus;
        private set { _externalStatus = value; OnPropertyChanged(); }
    }

    private void InitExternalCommands()
    {
        PickExternalFileCommand = new AsyncRelayCommand(PickExternalAsync, () => !Busy);
        ReloadExternalCommand = new AsyncRelayCommand(ReloadExternalAsync, () => _externalDoc is not null && !Busy);
        TranslateExternalCommand = new AsyncRelayCommand(TranslateExternalAsync, () => _externalDoc?.Count > 0 && !Busy);
        SaveExternalCommand = new AsyncRelayCommand(() => SaveExternalAsync(null), () => _externalDoc is not null && !Busy);
        SaveExternalAsCommand = new AsyncRelayCommand(SaveExternalAsAsync, () => _externalDoc is not null && !Busy);
        OpenExternalFolderCommand = new RelayCommand(
            () => { if (!string.IsNullOrEmpty(ExternalPath)) Ui.OpenFolder(Path.GetDirectoryName(ExternalPath)!); },
            () => !string.IsNullOrEmpty(ExternalPath));
    }

    private async Task PickExternalAsync()
    {
        var filter = "外部文本|*.csv;*.tsv;*.json;*.jsonl;*.ndjson;*.po;*.pot;*.txt|所有文件|*.*";
        var path = Ui.PickFile(filter, "选择要翻译的文件");
        if (string.IsNullOrEmpty(path)) return;
        await LoadExternalAsync(path);
    }

    private async Task ReloadExternalAsync()
    {
        if (!string.IsNullOrEmpty(ExternalPath)) await LoadExternalAsync(ExternalPath);
    }

    /// <summary>载入外部文件（自测直接调用，绕过文件对话框）。</summary>
    public async Task LoadExternalAsync(string path)
    {
        using var loadExternalBusy = AcquireBusy("读取外部文件");
        BusyText = "读取外部文件…";
        try
        {
            var doc = await Task.Run(() => ExternalDocument.Load(path));
            _externalDoc = doc;
            ExternalPath = path;
            ExternalFileText = Path.GetFileName(path) + "    " + path;
            ExternalInfoText = $"格式 {doc.Format} · {doc.Count} 条 · 原文列「{doc.SourceHeader}」 · 译文列「{doc.TargetHeader}」"
                               + (string.IsNullOrEmpty(doc.Notes) ? "" : " · " + doc.Notes);
            ExternalRows.Clear();
            foreach (var e in doc.Entries) ExternalRows.Add(new ExternalRow(e));
            var done = doc.Entries.Count(e => !string.IsNullOrWhiteSpace(e.Target));
            ExternalStatus = done > 0 ? $"已有译文 {done} / {doc.Count}" : $"{doc.Count} 条待翻译";
            StatusText = "外部文件：" + ExternalInfoText;
        }
        catch (Exception ex)
        {
            _externalDoc = null;
            ExternalRows.Clear();
            ExternalInfoText = "";
            ExternalStatus = "读取失败";
            Ui.Error("读取失败：" + ex.Message);
        }
    }

    private async Task TranslateExternalAsync()
    {
        if (_externalDoc is null) return;
        var pending = _externalDoc.Entries
            .Where(e => string.IsNullOrWhiteSpace(e.Target) && !string.IsNullOrWhiteSpace(e.Source))
            .ToList();
        if (pending.Count == 0) { Ui.Info("所有条目都已有译文。"); return; }

        using var translateExternalBusy = AcquireBusy("翻译外部文件");
        BusyText = "翻译外部文件…";
        _cts = new CancellationTokenSource();
        try
        {
            var glossary = new GlossaryStore();
            glossary.Load();
            var cache = new TranslationCache();
            cache.Load();

            var project = new TranslationProject
            {
                GameId = "external:" + Path.GetFileNameWithoutExtension(ExternalPath),
                GameTitle = Path.GetFileName(ExternalPath),
                EngineId = "external",
                SourceLang = Settings.SourceLang,
                TargetLang = Settings.TargetLang,
                ProviderId = Settings.ProviderId
            };
            foreach (var e in pending)
            {
                project.Segments.Add(new Segment
                {
                    Id = e.Index.ToString(),
                    File = Path.GetFileName(ExternalPath),
                    Locator = e.Locator,
                    Original = e.Source,
                    Translated = "",
                    Kind = "external"
                });
            }

            var byId = pending.ToDictionary(e => e.Index.ToString(), e => e);
            var last = DateTime.Now;
            var progress = new Progress<TranslationProgress>(p =>
            {
                if ((DateTime.Now - last).TotalMilliseconds < 500 && p.Done < p.Total) return;
                last = DateTime.Now;
                ExternalStatus = $"{p.Done}/{p.Total}  失败 {p.Failed}";
                BusyText = $"翻译中 {p.Done}/{p.Total}";
            });

            var service = new TranslationService();
            await service.RunAsync(project, Settings, glossary, cache,
                s => !s.Excluded && !s.HasTranslation, progress, _cts.Token, checkpoint: (_, _, _) => { });

            foreach (var seg in project.Segments)
                if (seg.HasTranslation && byId.TryGetValue(seg.Id, out var entry))
                    entry.Target = seg.Translated;

            foreach (var row in ExternalRows) row.Refresh();
            var done = _externalDoc.Entries.Count(e => !string.IsNullOrWhiteSpace(e.Target));
            ExternalStatus = $"已翻译 {project.DoneCount}，失败 {project.FailedCount}，共 {_externalDoc.Count} 条（{done} 条有译文）";
            StatusText = ExternalStatus;
            RecordExternalHistory("外部文件 " + Path.GetFileName(ExternalPath), "manual",
                project.FailedCount > 0, project.DoneCount, project.Total, 0);
        }
        catch (OperationCanceledException)
        {
            ExternalStatus = "已停止";
        }
        catch (Exception ex)
        {
            ExternalStatus = "翻译失败";
            Ui.Error("翻译失败：" + ex.Message);
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
        }
    }

    private async Task SaveExternalAsync(string? target)
    {
        if (_externalDoc is null) return;
        var path = target ?? ExternalPath;
        try
        {
            var doc = _externalDoc;
            if (!string.IsNullOrEmpty(target))
            {
                await Task.Run(() => File.WriteAllBytes(target!, doc.BuildBytes()));
            }
            else
            {
                await Task.Run(() => doc.Save(path, backup: true));
            }
            ExternalStatus = "已保存：" + Path.GetFileName(path) + (string.IsNullOrEmpty(doc.EncodingNote) ? "" : "（" + doc.EncodingNote + "）");
            StatusText = ExternalStatus;
        }
        catch (Exception ex)
        {
            Ui.Error("保存失败：" + ex.Message);
            ExternalStatus = "保存失败";
        }
    }

    private async Task SaveExternalAsAsync()
    {
        if (_externalDoc is null) return;
        var ext = Path.GetExtension(ExternalPath);
        var path = Ui.SaveFile("外部文本|*" + (string.IsNullOrEmpty(ext) ? ".txt" : ext) + "|所有文件|*.*",
            Path.GetFileNameWithoutExtension(ExternalPath) + ".translated" + ext, "另存为");
        if (string.IsNullOrEmpty(path)) return;
        await SaveExternalAsync(path);
    }

    private void RecordExternalHistory(string label, string source, bool failed, int done, int total, long elapsedMs)
    {
        // 外部文件也进队列历史，便于回看
        try
        {
            QueueHistoryStore.Append(new QueueHistoryEntry
            {
                Time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                GameId = "external",
                GameName = label,
                Label = label,
                Mode = "external",
                Source = source,
                Result = failed ? "失败" : "完成",
                Done = done,
                Total = total,
                ElapsedMs = elapsedMs,
                MapIds = new List<int>()
            });
        }
        catch { }
    }
}
