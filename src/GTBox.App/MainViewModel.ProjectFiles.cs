using System.IO;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.App;

/// <summary>Round106 Phase2A：游戏目录 .gtbproj 权威工程的选择/状态/旧工程首次确认迁移接线。</summary>
public partial class MainViewModel
{
    private string _translationFileStatusText = "未选择翻译文件";
    private string _translationFileStatusTooltip = "";
    private bool _legacyMigrationChecked;
    private bool _suppressAutoRestoreUntilMigration;
    private string? _deferredLastGameId;
    private readonly HashSet<string> _unmigratedLegacyGameIds = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _storageMigratedGameIds = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Round106 Phase2B：当前游戏真实缓存/TM/回写备份位置（只影响后续解析；off 显示已关闭）。</summary>
    public string StorageLocationHint
    {
        get
        {
            if (GameStorage.IsPatchBackupDisabled && GameStorage.CacheStorageMode == GameStorage.ModeOff && GameStorage.TmStorageMode == GameStorage.ModeOff)
                return "缓存/翻译记忆/回写备份：全部关闭（off，不写磁盘）";
            string cache = GameStorage.ResolveCacheFile() ?? "(off/不可写，未启用)";
            string tm = GameStorage.ResolveMemoryFile() ?? "(off/不可写，未启用)";
            string backups = GameStorage.IsPatchBackupDisabled ? "(off，不生成回写备份)" : (GameStorage.ResolveGameBackupsDir(SelectedGame?.Id ?? "") ?? "(未选择游戏，回退数据目录)");
            string projBackups = GameStorage.IsPatchBackupDisabled ? "(off，不生成项目历史备份)" : (GameStorage.ResolveProjectBackupsDir(SelectedGame?.Id ?? "") ?? "(未选择游戏，回退数据目录)");
            return "缓存：" + cache + "\n翻译记忆：" + tm + "\n项目历史备份：" + projBackups + "\n回写备份：" + backups;
        }
    }
    public IReadOnlyList<KeyValuePair<string, string>> StorageModeChoices { get; } = new[]
    {
        new KeyValuePair<string, string>(GameStorage.ModeGame, "game · 游戏目录 .gtbox（默认）"),
        new KeyValuePair<string, string>(GameStorage.ModeAppData, "appdata · 旧 GTBox 数据目录"),
        new KeyValuePair<string, string>(GameStorage.ModeOff, "off · 不写磁盘")
    };
    private void SetStorageMode(string which, string value)
    {
        var mode = GameStorage.NormalizeMode(value);
        switch (which)
        {
            case "cache": if (Settings.CacheStorageMode == mode) return; Settings.CacheStorageMode = mode; break;
            case "tm": if (Settings.TmStorageMode == mode) return; Settings.TmStorageMode = mode; break;
            default: if (Settings.BackupStorageMode == mode) return; Settings.BackupStorageMode = mode; break;
        }
        GameStorage.ApplySettings(Settings);
        SaveSettingsDebounced();
        OnPropertyChanged(which == "cache" ? nameof(CacheStorageMode) : which == "tm" ? nameof(TmStorageMode) : nameof(BackupStorageMode));
        OnPropertyChanged(nameof(StorageLocationHint));
        OnPropertyChanged(nameof(TmStatusText));
        OnPropertyChanged(nameof(CacheStats));
        RefreshBackupList();
    }
    public string CacheStorageMode { get => GameStorage.NormalizeMode(Settings.CacheStorageMode); set => SetStorageMode("cache", value); }
    public string TmStorageMode { get => GameStorage.NormalizeMode(Settings.TmStorageMode); set => SetStorageMode("tm", value); }
    public string BackupStorageMode { get => GameStorage.NormalizeMode(Settings.BackupStorageMode); set => SetStorageMode("backup", value); }

    /// <summary>仅当前选中确实来自游戏库的真实游戏才激活 GameStorage；fake/selftest 临时条目/无选中回退旧 AppData。</summary>
    private void SyncActiveGameStorageFor(GameEntry? game)
    {
        if (game is null || string.IsNullOrWhiteSpace(game.RootDir) || !Games.Any(g => string.Equals(g.Id, game.Id, StringComparison.OrdinalIgnoreCase)))
        {
            GameStorage.ClearActiveGame();
            OnPropertyChanged(nameof(StorageLocationHint));
            return;
        }
        GameStorage.SetActiveGame(game.Id, game.RootDir);
        if (_storageMigratedGameIds.Add(game.Id))
        {
            try
            {
                var mig = GameStorage.MigrateLegacyStorageForGame(game.Id, game.RootDir);
                if (!mig.Ok) GTBox.Core.Log.Warn("迁移旧缓存/TM 失败（不删除旧文件）：" + mig.Error);
                // 旧回写备份/旧项目历史备份现在由 GameStorage.MigrateLegacyStorageForGame 统一目录级原子复制（保留旧源、校验文件数/大小；失败只Warn不标成功）。
            }
            catch (Exception ex) { GTBox.Core.Log.Warn("迁移旧缓存/TM 异常（不删除旧文件）：" + ex.Message); }
        }
        OnPropertyChanged(nameof(StorageLocationHint));
    }

    public string TranslationFileStatusText => _translationFileStatusText;
    public string TranslationFileStatusTooltip => _translationFileStatusTooltip;

    private void SetTranslationFileStatus(string text, string tooltip)
    {
        if (_translationFileStatusText == text && _translationFileStatusTooltip == tooltip) return;
        _translationFileStatusText = text;
        _translationFileStatusTooltip = tooltip;
        OnPropertyChanged(nameof(TranslationFileStatusText));
        OnPropertyChanged(nameof(TranslationFileStatusTooltip));
    }

    private static string LegacyPathFor(string gameId) => Path.Combine(AppPaths.ProjectsDir, gameId + ".project.json");

    private void SetFileStatusForPath(string label, string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) { SetTranslationFileStatus(label, ""); return; }
        var name = Path.GetFileName(path);
        var stats = "";
        if (ProjectFileService.TryReadCandidate(path, out var c) && c.Valid) stats = $" · {c.Done}/{c.Total}";
        SetTranslationFileStatus(label + "：" + name + stats, path);
    }

    /// <summary>Round106：窗口 Loaded 时调用一次；列出可迁移旧工程并让用户显式确认，不自动迁移/删除。暂不迁移时旧工程仍按 legacy 可读并提示。</summary>
    public void CheckLegacyMigrationOnFirstLoad()
    {
        if (_legacyMigrationChecked) return;
        _legacyMigrationChecked = true;
        // Round106：Loaded 模态期间禁止 RestoreLast 抢跑设置 SelectedGame/异步NotFound；记录延迟恢复 id，待迁移/通知结束后统一重载。
        _suppressAutoRestoreUntilMigration = true;
        var migratedGames = new List<(GameEntry Game, string Target)>();
        var migratedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var all = ProjectFileService.ListLegacyProjects(Games);
            var candidates = all.Where(i => i.Valid && !string.IsNullOrWhiteSpace(i.MatchedGameRoot) && !string.IsNullOrWhiteSpace(i.ProposedTarget)).ToList();
            if (candidates.Count == 0) return;
            var go = Ui.ChooseLegacyMigration(candidates);
            if (go == true)
            {
                var res = ProjectFileService.MigrateLegacyProjects(Games, candidates.Select(c => c.LegacyPath), confirm: true);
                foreach (var it in res.Items)
                {
                    var info = candidates.FirstOrDefault(c => string.Equals(c.LegacyPath, it.LegacyPath, StringComparison.OrdinalIgnoreCase));
                    if (it.Status == "Migrated" || it.Status == "MigratedLegacyRetained")
                    {
                        if (info is not null)
                        {
                            migratedIds.Add(info.GameId);
                            _unmigratedLegacyGameIds.Remove(info.GameId);
                            var mg = Games.FirstOrDefault(g => string.Equals(g.Id, info.GameId, StringComparison.OrdinalIgnoreCase));
                            // 迁移成功当次会话即刷新注册/active，避免用户再点游戏时仍走旧状态/未找到。
                            if (mg is not null && !string.IsNullOrWhiteSpace(it.TargetPath))
                            {
                                migratedGames.Add((mg, it.TargetPath!));
                                ProjectFileService.RegisterGame(mg);
                                ProjectStore.SetActiveProjectPath(mg.Id, it.TargetPath);
                            }
                        }
                    }
                    else
                    {
                        if (info is not null) _unmigratedLegacyGameIds.Add(info.GameId);
                    }
                }
                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"旧工程迁移完成：成功 {res.Migrated}，冲突 {res.Conflicts}，失败 {res.Failed}。");
                foreach (var it in res.Items) sb.AppendLine("· " + it.Status + "：" + Path.GetFileName(it.LegacyPath) + (string.IsNullOrWhiteSpace(it.TargetPath) ? "" : " → " + it.TargetPath));
                if (res.Conflicts > 0 || res.Failed > 0) sb.AppendLine("\n冲突/失败项旧文件均保留，可在确认后手动处理或继续使用旧工程。");
                Ui.Info("旧工程迁移结果\n\n" + sb);
            }
            else
            {
                foreach (var c in candidates) _unmigratedLegacyGameIds.Add(c.GameId);
            }
        }
        catch (Exception ex) { GTBox.Core.Log.Warn("旧工程迁移检查失败：" + ex.Message); }
        finally
        {
            _suppressAutoRestoreUntilMigration = false;
            // 迁移/通知（Ui.Info 模态）全部结束后，再刷新注册/active 并恢复 LastGameId 或强制重载已迁移的当前游戏；即使旧 IsProjectLoading=true 也会由 BeginBackgroundSelect 取消旧 task 重开。
            foreach (var (mg, target) in migratedGames)
            {
                try
                {
                    ProjectFileService.RegisterGame(mg);
                    ProjectStore.SetActiveProjectPath(mg.Id, target);
                    _unmigratedLegacyGameIds.Remove(mg.Id);
                }
                catch (Exception ex) { GTBox.Core.Log.Warn("刷新迁移后工程注册失败：" + ex.Message); }
                OnPropertyChanged(nameof(TranslationFileStatusText));
            }
            var deferred = _deferredLastGameId;
            _deferredLastGameId = null;
            var targetGame = SelectedGame
                ?? Games.FirstOrDefault(g => !string.IsNullOrWhiteSpace(deferred) && string.Equals(g.Id, deferred, StringComparison.OrdinalIgnoreCase))
                ?? Games.FirstOrDefault(g => string.Equals(g.Id, Settings.LastGameId, StringComparison.OrdinalIgnoreCase));
            if (targetGame is not null)
            {
                if (SelectedGame is null)
                {
                    SelectedGame = targetGame; // 正常路径：迁移后首次 RestoreLast，走 Prepare→ResolveActive→记住选择/自动读取
                }
                else if (migratedIds.Contains(targetGame.Id) || string.Equals(SelectedGame.Id, targetGame.Id, StringComparison.OrdinalIgnoreCase))
                {
                    // 已加载的旧状态/迁移前抢跑的 NotFound：强制重新装载（后台模式 BeginBackgroundSelect 自增 version+取消旧任务/释放旧Busy租约）。
                    if (_loadProjectsInBackground && _uiDispatcher is not null) BeginBackgroundSelect(targetGame);
                    else LoadProjectForSelected();
                }
            }
        }
    }

    /// <summary>加载当前所选游戏前解析/注册权威工程；返回 false 表示不加载（未找到/损坏/多份取消），Project 应为 null。</summary>
    private bool PrepareProjectFileForLoad(GameEntry? game)
    {
        if (game is null) { GameStorage.ClearActiveGame(); OnPropertyChanged(nameof(StorageLocationHint)); SetTranslationFileStatus("未选择翻译文件", ""); return false; }
        // Round106 must-fix：切换/改active前先落盘旧队列；旧快照已pin旧路径，不会写到新工程。
        try { ProjectSaveQueue.FlushAllAsync().GetAwaiter().GetResult(); } catch { }
        SyncActiveGameStorageFor(game);
        var legacyPath = LegacyPathFor(game.Id);
        // 用户本次启动选择“暂不迁移”（或未走 Shell 的测试路径）：旧工程继续按 legacy 读取，不注册 root，避免一半注册丢工程。
        if ((_unmigratedLegacyGameIds.Contains(game.Id) || !_legacyMigrationChecked) && File.Exists(legacyPath))
        {
            ProjectStore.UnregisterGameRoot(game.Id);
            SetFileStatusForPath("旧工程尚未迁移", legacyPath);
            return true;
        }
        ProjectStore.RegisterGame(game, Settings.TargetLang);
        var res = ProjectFileService.ResolveActive(game);
        switch (res.State)
        {
            case ProjectResolveState.AutoUse:
            case ProjectResolveState.UseRemembered:
            case ProjectResolveState.UseExternal:
                ProjectStore.SetActiveProjectPath(game.Id, res.Path);
                _unmigratedLegacyGameIds.Remove(game.Id);
                var label = res.State == ProjectResolveState.AutoUse ? "自动读取" : res.State == ProjectResolveState.UseRemembered ? "记住选择" : "手动外部";
                SetFileStatusForPath(label, res.Path);
                return true;
            case ProjectResolveState.NeedsChoice:
                try { ProjectSaveQueue.FlushAllAsync().GetAwaiter().GetResult(); } catch { }
                var picked = Ui.ChooseTranslationProjectFile(game, res.Candidates, res.RememberedPath);
                if (string.IsNullOrWhiteSpace(picked))
                {
                    ProjectStore.SetActiveProjectPath(game.Id, null);
                    SetTranslationFileStatus("未选择翻译文件", "游戏目录有多份有效 .gtbproj；可点「选择翻译文件…」再选");
                    return false;
                }
                if (!ProjectFileService.SaveSelection(game, picked, out var err))
                {
                    ProjectStore.SetActiveProjectPath(game.Id, null);
                    SetTranslationFileStatus("未选择翻译文件", err);
                    Ui.Error("记住所选翻译工程失败：" + err);
                    return false;
                }
                _unmigratedLegacyGameIds.Remove(game.Id);
                SetFileStatusForPath("记住选择", picked);
                return true;
            case ProjectResolveState.Corrupt:
                ProjectStore.SetActiveProjectPath(game.Id, null);
                var bad = res.AllCandidates.FirstOrDefault(c => !c.Valid);
                SetTranslationFileStatus("损坏：" + (bad?.FileName ?? ".gtbproj") + "（可点「选择翻译文件…」或重新提取）", (bad?.Path ?? game.RootDir) + "\n" + (bad?.Error ?? "格式无效"));
                return false;
            default:
                ProjectStore.SetActiveProjectPath(game.Id, null);
                SetTranslationFileStatus("未找到：可点「选择翻译文件…」或提取文本新建", game.RootDir);
                return false;
        }
    }

    /// <summary>提取新工程/保存前调用：确保真实游戏已注册、没有 active 时保存到根目录默认 .gtbproj；旧工程未迁移时保持 legacy。</summary>
    private void EnsureExtractionProjectTarget(GameEntry game)
    {
        if (_unmigratedLegacyGameIds.Contains(game.Id) && File.Exists(LegacyPathFor(game.Id))) return;
        ProjectStore.RegisterGame(game, Settings.TargetLang);
        if (string.IsNullOrWhiteSpace(ProjectStore.GetActiveProjectPath(game.Id)))
            ProjectStore.SetActiveProjectPath(game.Id, null); // 默认根目录 <Title>.<TargetLang>.gtbproj
    }

    private void RefreshTranslationFileStatusForGame(GameEntry? game)
    {
        if (game is null) { SetTranslationFileStatus("未选择翻译文件", ""); return; }
        var path = ProjectStore.PathFor(game.Id);
        if (!File.Exists(path)) { SetTranslationFileStatus("未找到：可点「选择翻译文件…」或提取文本新建", game.RootDir); return; }
        if (_unmigratedLegacyGameIds.Contains(game.Id)) { SetFileStatusForPath("旧工程尚未迁移", path); return; }
        SetFileStatusForPath("自动读取", path);
    }

    /// <summary>“选择翻译文件…”入口：手动选择外部/根内 .gtbproj；校验格式，游戏/语言不匹配需确认；记住路径指针并加载（不覆盖文件）。</summary>
    public async Task SwitchTranslationFileAsync()
    {
        if (Busy || IsProjectLoading)
        {
            Ui.Info("当前有翻译、保存或项目加载任务正在进行，请先停止或等待完成后再选择翻译文件。");
            return;
        }
        var game = SelectedGame;
        if (game is null) { Ui.Info("先选择一个游戏。"); return; }
        var picked = Ui.PickFile("GTBox 翻译工程 (*.gtbproj)|*.gtbproj|所有文件|*.*", "选择翻译工程文件（.gtbproj）");
        if (string.IsNullOrWhiteSpace(picked)) return;
        if (!ProjectFileFormat.IsGtbprojPath(picked)) { Ui.Error("不是有效的 .gtbproj 翻译工程（扩展名必须为 .gtbproj）"); return; }
        if (!ProjectFileService.TryReadCandidate(picked, out var cand) || !cand.Valid)
        {
            Ui.Error("不是有效的 .gtbproj 翻译工程：\n" + (cand.Error ?? "扩展名/格式无效"));
            return;
        }
        TranslationProject? incoming = null; var error = "";
        try { if (!ProjectFileFormat.TryReadValidProject(File.ReadAllText(picked), out incoming, out error) || incoming is null) { Ui.Error("读取翻译工程失败：" + error); return; } }
        catch (Exception ex) { Ui.Error("读取翻译工程失败：" + ex.Message); return; }
        if ((!string.IsNullOrWhiteSpace(incoming.GameId) && !string.Equals(incoming.GameId, game.Id, StringComparison.OrdinalIgnoreCase))
            || !string.Equals(incoming.TargetLang, Settings.TargetLang, StringComparison.OrdinalIgnoreCase))
        {
            if (!Ui.Confirm($"所选工程与当前游戏/目标语言不一致：\n\n工程游戏：{incoming.GameTitle}（{incoming.GameId}）\n当前游戏：{game.DisplayTitle}（{game.Id}）\n工程目标语言：{incoming.TargetLang} / 当前：{Settings.TargetLang}\n\n仍要使用并记住这个外部工程吗？", "翻译工程不匹配"))
                return;
        }
        try { await ProjectSaveQueue.FlushAllAsync(); } catch { }
        if (!ReferenceEquals(SelectedGame, game)) return;
        if (!ProjectFileService.SaveSelection(game, picked, out var saveErr)) { Ui.Error("记住翻译工程失败：" + saveErr); return; }
        _unmigratedLegacyGameIds.Remove(game.Id);
        ProjectStore.SetActiveProjectPath(game.Id, picked);
        if (_loadProjectsInBackground) BeginBackgroundSelect(game);
        else LoadProjectForSelected();
    }
}
