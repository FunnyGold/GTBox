using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GTBox.Core.Models;

namespace GTBox.Core.Storage;

/// <summary>Round106：.gtbproj 专用翻译工程格式（UTF-8 JSON，游戏根目录首层为权威源）。</summary>
public static class ProjectFileFormat
{
    public const string Name = "gtbox-translation";
    public const int Version = 1;
    public const string Extension = ".gtbproj";
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static bool IsGtbprojPath(string? path) =>
        !string.IsNullOrWhiteSpace(path) && path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);

    public static string SanitizeTitle(string? title)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var s = new string((title ?? "").Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray()).Trim().TrimEnd('.');
        return string.IsNullOrWhiteSpace(s) ? "Untitled" : s;
    }

    /// <summary>默认文件名：&lt;Sanitize(DisplayTitle)&gt;.&lt;TargetLang&gt;.gtbproj（仅文件名，不含目录）。</summary>
    public static string DefaultFileName(string? title, string? targetLang)
    {
        var lang = SanitizeTitle(string.IsNullOrWhiteSpace(targetLang) ? "zh-CN" : targetLang);
        return SanitizeTitle(title) + "." + lang + Extension;
    }

    /// <summary>解析并校验 .gtbproj 签名/版本/语言/Segments 必需段落；旧 .project.json 不走此强制校验。</summary>
    public static bool TryReadValidProject(string json, out TranslationProject? project, out string error)
    {
        project = null; error = "";
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) { error = "工程根不是 JSON 对象"; return false; }
            static bool TryProp(JsonElement obj, string name, out JsonElement value)
            {
                foreach (var p in obj.EnumerateObject()) { if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) { value = p.Value; return true; } }
                value = default; return false;
            }
            if (!TryProp(root, "Format", out var fmt) || fmt.ValueKind != JsonValueKind.String || fmt.GetString() != Name)
            { error = "缺少或错误的 format 签名（应为 " + Name + "）"; return false; }
            if (!TryProp(root, "FormatVersion", out var fv) || fv.ValueKind != JsonValueKind.Number || !fv.TryGetInt32(out var ver) || ver != Version)
            { error = "缺少或不支持的 formatVersion（仅支持 " + Version + "）"; return false; }
            if (!TryProp(root, "TargetLang", out var tl) || tl.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(tl.GetString()))
            { error = "缺少目标语言 TargetLang"; return false; }
            if (!TryProp(root, "SourceLang", out var sl) || sl.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(sl.GetString()))
            { error = "缺少源语言 SourceLang"; return false; }
            if (!TryProp(root, "Segments", out var seg) || seg.ValueKind != JsonValueKind.Array)
            { error = "缺少必要段落数组 Segments"; return false; }
            var p = JsonSerializer.Deserialize<TranslationProject>(json, Options);
            if (p is null || p.Segments is null) { error = "工程反序列化失败"; return false; }
            project = p; return true;
        }
        catch (Exception ex) { error = "JSON 解析失败：" + ex.Message; return false; }
    }

    /// <summary>迁移前后关键内容校验指纹（GameId/SourceLang/TargetLang/段Id/原文/译文）。</summary>
    public static string ContentFingerprint(TranslationProject p)
    {
        var sb = new StringBuilder();
        sb.Append(p.GameId).Append('\u0001').Append(p.SourceLang).Append('\u0001').Append(p.TargetLang).Append('\n');
        foreach (var s in p.Segments) sb.Append(s.Id).Append('\u0001').Append(s.Original).Append('\u0001').Append(s.Translated).Append('\n');
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }
}

public sealed record ProjectCandidate(
    string Path, string FileName, long Size, DateTime ModifiedAt, string Language,
    int Total, int Done, int Failed, bool Valid, string Error, bool IsRemembered = false);

public enum ProjectResolveState { NotFound, Corrupt, AutoUse, UseRemembered, UseExternal, NeedsChoice }

public sealed record ProjectResolveResult(
    ProjectResolveState State, string? Path, ProjectCandidate? Candidate,
    IReadOnlyList<ProjectCandidate> Candidates, IReadOnlyList<ProjectCandidate> AllCandidates,
    string? RememberedPath, string Message);

public sealed class ProjectLocationEntry
{
    public string GameId { get; set; } = "";
    public string RootDir { get; set; } = "";
    public string RememberedPath { get; set; } = "";
    public bool IsExternal { get; set; }
    public string Fingerprint { get; set; } = "";
    public string? MigratedFromLegacy { get; set; }
    public long MigratedAt { get; set; }
}

public sealed record LegacyProjectInfo(
    string LegacyPath, string GameId, string GameTitle, string SourceLang, string TargetLang,
    int Total, int Done, int Failed, bool Valid, string Error,
    string? MatchedGameRoot, string? ProposedTarget);

public sealed record LegacyMigrationItem(string LegacyPath, string? TargetPath, string Status, string Message);
public sealed record LegacyMigrationResult(IReadOnlyList<LegacyMigrationItem> Items, int Migrated, int Conflicts, int Failed, int Skipped);

/// <summary>Round106：.gtbproj 根目录权威源扫描/路径指针解析/外部工程选择/旧工程显式迁移（只存路径指针，不存译文）。</summary>
public static class ProjectFileService
{
    private static readonly object LocationGate = new();
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true, WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };
    private sealed class LocationFile { public int Version { get; set; } = 1; public List<ProjectLocationEntry> Entries { get; set; } = new(); }
    public static string LocationsPath => Path.Combine(AppPaths.DataDir, "project-locations.json");

    public static string RegisterGame(GameEntry game, string? targetLang = null)
    {
        ProjectStore.RegisterGame(game, targetLang);
        return ProjectStore.PathFor(game.Id);
    }

    public static string ComputeFingerprint(IEnumerable<string> paths)
    {
        var joined = string.Join("\n", paths.Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(NormalizePath).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p, StringComparer.OrdinalIgnoreCase));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(joined)));
    }

    private static string NormalizePath(string path)
    {
        try { return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar); }
        catch { return path.TrimEnd('\\', '/'); }
    }

    private static bool IsUnderRoot(string root, string path)
    {
        var r = NormalizePath(root); var p = NormalizePath(path);
        return p.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            || p.StartsWith(r + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>验证单个 .gtbproj 候选并读取元数据；无效候选仍返回带 Error 的对象。</summary>
    public static bool TryReadCandidate(string path, out ProjectCandidate candidate)
    {
        var full = NormalizePath(path);
        var name = Path.GetFileName(full);
        if (!ProjectFileFormat.IsGtbprojPath(full))
        {
            candidate = new ProjectCandidate(full, name, 0, DateTime.MinValue, "", 0, 0, 0, false, "不是 .gtbproj 工程文件");
            return false;
        }
        long size = 0; var mtime = DateTime.MinValue;
        try { var fi = new FileInfo(full); if (fi.Exists) { size = fi.Length; mtime = fi.LastWriteTimeUtc; } }
        catch { }
        try
        {
            if (!File.Exists(full)) { candidate = new ProjectCandidate(full, name, 0, DateTime.MinValue, "", 0, 0, 0, false, "文件不存在"); return false; }
            var raw = ReadShared(full);
            if (!ProjectFileFormat.TryReadValidProject(raw, out var p, out var err) || p is null)
            {
                candidate = new ProjectCandidate(full, name, size, mtime, "", 0, 0, 0, false, err);
                return false;
            }
            candidate = new ProjectCandidate(full, name, size, mtime, p.TargetLang, p.Total, p.DoneCount, p.FailedCount, true, "");
            return true;
        }
        catch (Exception ex)
        {
            candidate = new ProjectCandidate(full, name, size, mtime, "", 0, 0, 0, false, "读取失败：" + ex.Message);
            return false;
        }
    }

    private static string ReadShared(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var sr = new StreamReader(fs, Encoding.UTF8, true);
        return sr.ReadToEnd();
    }

    /// <summary>只扫描 RootDir 第一层 *.gtbproj；不含 .gtboxpatch/.gtbpack/.tmp/.bak/其它游戏 JSON；无效文件列出但不作为有效候选。</summary>
    public static IReadOnlyList<ProjectCandidate> ScanCandidates(GameEntry game)
    {
        var result = new List<ProjectCandidate>();
        if (game is null || string.IsNullOrWhiteSpace(game.RootDir)) return result;
        string root;
        try { root = Path.GetFullPath(game.RootDir); } catch { return result; }
        if (!Directory.Exists(root)) return result;
        IEnumerable<string> files;
        try { files = Directory.EnumerateFiles(root, "*" + ProjectFileFormat.Extension, SearchOption.TopDirectoryOnly); }
        catch { return result; }
        var paths = files.Where(p => ProjectFileFormat.IsGtbprojPath(p))
            .Select(NormalizePath).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();
        foreach (var p in paths) { TryReadCandidate(p, out var c); result.Add(c); }
        return result;
    }

    private static LocationFile LoadLocations()
    {
        try
        {
            if (!File.Exists(LocationsPath)) return new LocationFile();
            var f = JsonSerializer.Deserialize<LocationFile>(File.ReadAllText(LocationsPath, Encoding.UTF8), Options);
            return f ?? new LocationFile();
        }
        catch { return new LocationFile(); }
    }

    private static bool SaveLocations(LocationFile file, out string error)
    {
        error = "";
        try
        {
            Directory.CreateDirectory(AppPaths.DataDir);
            var tmp = LocationsPath + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(file, Options), new UTF8Encoding(false));
            File.Move(tmp, LocationsPath, overwrite: true);
            return true;
        }
        catch (Exception ex) { error = "保存路径指针失败：" + ex.Message; return false; }
    }

    private static ProjectLocationEntry? FindEntry(LocationFile f, string gameId) =>
        f.Entries.FirstOrDefault(e => string.Equals(e.GameId, gameId, StringComparison.OrdinalIgnoreCase));

    /// <summary>解析当前游戏的权威工程。不自动挑最新；多份有效→NeedsChoice；仅损坏→Corrupt。</summary>
    public static ProjectResolveResult ResolveActive(GameEntry game)
    {
        if (game is null) return new ProjectResolveResult(ProjectResolveState.NotFound, null, null, Array.Empty<ProjectCandidate>(), Array.Empty<ProjectCandidate>(), null, "没有选中游戏");
        ProjectStore.RegisterGame(game);
        var root = string.IsNullOrWhiteSpace(game.RootDir) ? "" : NormalizePath(game.RootDir);
        var all = ScanCandidates(game);
        var valid = all.Where(c => c.Valid).ToList();
        var entry = LoadLocationsLocked().Entries.FirstOrDefault(e => string.Equals(e.GameId, game.Id, StringComparison.OrdinalIgnoreCase));
        var remembered = entry?.RememberedPath;
        if (entry is not null && !string.IsNullOrWhiteSpace(remembered))
        {
            var remFull = NormalizePath(remembered);
            if (entry.IsExternal)
            {
                if (TryReadCandidate(remFull, out var ext) && ext.Valid)
                {
                    ProjectStore.SetActiveProjectPath(game.Id, ext.Path);
                    return new ProjectResolveResult(ProjectResolveState.UseExternal, ext.Path, ext, valid, all, remFull, "使用已记住的外部工程");
                }
            }
            else if (string.Equals(NormalizePath(entry.RootDir), root, StringComparison.OrdinalIgnoreCase))
            {
                var fp = ComputeFingerprint(all.Select(c => c.Path));
                var cand = valid.FirstOrDefault(c => string.Equals(c.Path, remFull, StringComparison.OrdinalIgnoreCase));
                if (cand is not null && string.Equals(fp, entry.Fingerprint, StringComparison.OrdinalIgnoreCase))
                {
                    var marked = valid.Select(c => c with { IsRemembered = string.Equals(c.Path, remFull, StringComparison.OrdinalIgnoreCase) }).ToList();
                    ProjectStore.SetActiveProjectPath(game.Id, remFull);
                    return new ProjectResolveResult(ProjectResolveState.UseRemembered, remFull, cand with { IsRemembered = true }, marked, all, remFull, "使用已记住的游戏目录工程");
                }
            }
        }
        if (valid.Count == 1)
        {
            var c = valid[0]; ProjectStore.SetActiveProjectPath(game.Id, c.Path);
            return new ProjectResolveResult(ProjectResolveState.AutoUse, c.Path, c, valid, all, remembered, "自动使用游戏目录唯一有效工程");
        }
        if (valid.Count > 1)
        {
            ProjectStore.SetActiveProjectPath(game.Id, null);
            var marked = valid.Select(c => c with { IsRemembered = remembered is not null && string.Equals(NormalizePath(remembered), c.Path, StringComparison.OrdinalIgnoreCase) }).ToList();
            return new ProjectResolveResult(ProjectResolveState.NeedsChoice, null, null, marked, all, remembered, "游戏目录有多份有效翻译工程，请选择要使用的一份");
        }
        ProjectStore.SetActiveProjectPath(game.Id, null);
        if (all.Count > 0)
            return new ProjectResolveResult(ProjectResolveState.Corrupt, null, null, valid, all, remembered, "游戏目录里的 .gtbproj 均无效/损坏");
        return new ProjectResolveResult(ProjectResolveState.NotFound, null, null, valid, all, remembered, "游戏目录未找到 .gtbproj 翻译工程");
    }

    private static LocationFile LoadLocationsLocked() { lock (LocationGate) return LoadLocations(); }

    private static bool SaveSelectionInternal(GameEntry game, string path, bool external, string? migratedFrom, out string error)
    {
        error = "";
        ProjectStore.RegisterGame(game);
        var full = NormalizePath(path);
        if (!TryReadCandidate(full, out var cand) || !cand.Valid) { error = "不是有效的 .gtbproj 工程：" + (cand.Error ?? ""); return false; }
        var root = string.IsNullOrWhiteSpace(game.RootDir) ? "" : NormalizePath(game.RootDir);
        var isExternal = external || string.IsNullOrWhiteSpace(root) || !IsUnderRoot(root, full);
        lock (LocationGate)
        {
            var f = LoadLocations();
            var entry = FindEntry(f, game.Id);
            if (entry is null) { entry = new ProjectLocationEntry { GameId = game.Id }; f.Entries.Add(entry); }
            entry.RootDir = root; entry.RememberedPath = full; entry.IsExternal = isExternal;
            entry.Fingerprint = isExternal ? "" : ComputeFingerprint(ScanCandidates(game).Select(c => c.Path));
            if (migratedFrom is not null)
            {
                entry.MigratedFromLegacy = migratedFrom;
                entry.MigratedAt = DateTimeOffset.Now.ToUnixTimeMilliseconds();
            }
            if (!SaveLocations(f, out error)) return false;
        }
        ProjectStore.SetActiveProjectPath(game.Id, full);
        return true;
    }

    /// <summary>记住所选工程路径（仅路径+候选集合指纹，不存译文）；外部路径标记为手动。写失败返回 false+error。</summary>
    public static bool SaveSelection(GameEntry game, string path, out string error) => SaveSelectionInternal(game, path, false, null, out error);
    public static bool SaveSelection(GameEntry game, string path) => SaveSelection(game, path, out _);

    public static bool UseExternal(GameEntry game, string path, out string error) => SaveSelectionInternal(game, path, true, null, out error);
    public static bool UseExternal(GameEntry game, string path) => UseExternal(game, path, out _);

    public static bool RecordMigrated(GameEntry game, string newPath, string? legacyPath, out string error) =>
        SaveSelectionInternal(game, newPath, false, legacyPath ?? "", out error);
    public static bool RecordMigrated(GameEntry game, string newPath, out string error) => RecordMigrated(game, newPath, null, out error);
    public static bool RecordMigrated(GameEntry game, string newPath, string? legacyPath = null) => RecordMigrated(game, newPath, legacyPath, out _);

    public static bool ClearSelection(GameEntry game, out string error)
    {
        error = "";
        lock (LocationGate)
        {
            var f = LoadLocations();
            var removed = f.Entries.RemoveAll(e => string.Equals(e.GameId, game.Id, StringComparison.OrdinalIgnoreCase));
            if (removed > 0 && !SaveLocations(f, out error)) return false;
        }
        ProjectStore.SetActiveProjectPath(game.Id, null);
        return true;
    }
    public static bool ClearSelection(GameEntry game) => ClearSelection(game, out _);

    /// <summary>列出 data/projects/*.project.json 旧工程并按 library 匹配，不写/不迁/不删除。</summary>
    public static IReadOnlyList<LegacyProjectInfo> ListLegacyProjects(IEnumerable<GameEntry>? library = null, string? targetLang = null)
    {
        var games = (library ?? Array.Empty<GameEntry>()).Where(g => g is not null).ToList();
        var result = new List<LegacyProjectInfo>();
        if (!Directory.Exists(AppPaths.ProjectsDir)) return result;
        IEnumerable<string> files;
        try { files = Directory.EnumerateFiles(AppPaths.ProjectsDir, "*.project.json", SearchOption.TopDirectoryOnly); }
        catch { return result; }
        foreach (var legacy in files.Select(NormalizePath).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
        {
            var name = Path.GetFileName(legacy);
            var gameId = name.EndsWith(".project.json", StringComparison.OrdinalIgnoreCase) ? name[..^".project.json".Length] : name;
            TranslationProject? p = null; var valid = false; var error = "";
            try
            {
                var raw = ReadShared(legacy);
                using var doc = JsonDocument.Parse(raw, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                if (doc.RootElement.ValueKind != JsonValueKind.Object) error = "旧工程根不是 JSON 对象";
                else
                {
                    p = JsonSerializer.Deserialize<TranslationProject>(raw, Options);
                    if (p is null || p.Segments is null) error = "旧工程无法解析";
                    else if (string.IsNullOrWhiteSpace(p.TargetLang)) error = "旧工程缺少目标语言";
                    else { valid = true; if (!string.IsNullOrWhiteSpace(p.GameId)) gameId = p.GameId; }
                }
            }
            catch (Exception ex) { error = "旧工程 JSON 解析失败：" + ex.Message; }
            var matched = games.FirstOrDefault(g => string.Equals(g.Id, gameId, StringComparison.OrdinalIgnoreCase));
            string? root = matched is null || string.IsNullOrWhiteSpace(matched.RootDir) ? null : NormalizePath(matched.RootDir);
            string? target = null;
            if (valid && matched is not null && root is not null)
            {
                // Round106 must-fix：与 ProjectStore.RegisterGame/DefaultFileName 统一 DisplayTitle 规则。
                var title = matched.DisplayTitle;
                var lang = !string.IsNullOrWhiteSpace(targetLang) ? targetLang : (p!.TargetLang ?? "zh-CN");
                target = Path.Combine(root, ProjectFileFormat.DefaultFileName(title, lang));
            }
            result.Add(new LegacyProjectInfo(legacy, gameId, p?.GameTitle ?? "", p?.SourceLang ?? "", p?.TargetLang ?? "",
                p?.Total ?? 0, p?.DoneCount ?? 0, p?.FailedCount ?? 0, valid, error, root, target));
        }
        return result;
    }

    /// <summary>仅对用户确认的旧工程执行迁移：confirm=false 只返回计划不写；目标存在列为 Conflict 不覆盖；失败保留旧文件。</summary>
    public static LegacyMigrationResult MigrateLegacyProjects(IEnumerable<GameEntry>? library, IEnumerable<string>? selectedLegacyPaths, bool confirm = false, string? targetLang = null)
    {
        var games = (library ?? Array.Empty<GameEntry>()).Where(g => g is not null).ToList();
        var all = ListLegacyProjects(games, targetLang);
        var selected = selectedLegacyPaths is null ? all : all.Where(i => selectedLegacyPaths.Any(s => string.Equals(NormalizePath(s), i.LegacyPath, StringComparison.OrdinalIgnoreCase))).ToList();
        var items = new List<LegacyMigrationItem>();
        if (!confirm)
        {
            foreach (var i in selected)
                items.Add(new LegacyMigrationItem(i.LegacyPath, i.ProposedTarget, "NeedsConfirmation", "仅计划；需显式 confirm=true 才迁移"));
            return new LegacyMigrationResult(items, 0, 0, 0, selected.Count);
        }
        int migrated = 0, conflicts = 0, failed = 0, skipped = 0;
        foreach (var i in selected)
        {
            if (!i.Valid || string.IsNullOrWhiteSpace(i.ProposedTarget))
            {
                failed++; items.Add(new LegacyMigrationItem(i.LegacyPath, i.ProposedTarget, "Failed", string.IsNullOrWhiteSpace(i.Error) ? "未找到匹配的真实游戏/根目录，旧文件保留" : i.Error + "；旧文件保留")); continue;
            }
            var game = games.FirstOrDefault(g => string.Equals(g.Id, i.GameId, StringComparison.OrdinalIgnoreCase));
            if (game is null || string.IsNullOrWhiteSpace(game.RootDir)) { failed++; items.Add(new LegacyMigrationItem(i.LegacyPath, i.ProposedTarget, "Failed", "未找到匹配游戏，旧文件保留")); continue; }
            var target = i.ProposedTarget;
            if (File.Exists(target))
            {
                conflicts++; items.Add(new LegacyMigrationItem(i.LegacyPath, target, "ConflictTargetExists", "目标工程已存在，不静默覆盖；旧文件保留，请用户决定")); continue;
            }
            var tmp = target + ".tmp-" + Guid.NewGuid().ToString("N")[..8];
            try
            {
                var raw = ReadShared(i.LegacyPath);
                var p = JsonSerializer.Deserialize<TranslationProject>(raw, Options);
                if (p is null || p.Segments is null) throw new InvalidOperationException("旧工程解析失败");
                var oldCount = p.Segments.Count; var oldLang = p.TargetLang; var oldSource = p.SourceLang;
                var oldGameId = p.GameId; var oldFingerprint = ProjectFileFormat.ContentFingerprint(p);
                p.Format = ProjectFileFormat.Name; p.FormatVersion = ProjectFileFormat.Version;
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                var json = JsonSerializer.Serialize(p, Options);
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                File.Move(tmp, target, overwrite: false);
                if (!ProjectFileFormat.TryReadValidProject(ReadShared(target), out var verify, out var err) || verify is null)
                { try { File.Delete(target); } catch { } throw new InvalidOperationException("迁移后重读校验失败：" + err); }
                if (verify.Segments.Count != oldCount || !string.Equals(verify.TargetLang, oldLang, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(verify.SourceLang, oldSource, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(verify.GameId, oldGameId, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(ProjectFileFormat.ContentFingerprint(verify), oldFingerprint, StringComparison.Ordinal))
                { try { File.Delete(target); } catch { } throw new InvalidOperationException("迁移后段数/语言/GameId/内容校验不一致"); }
                var legacyRemoved = true;
                try { File.Delete(i.LegacyPath); } catch { legacyRemoved = false; }
                ProjectStore.RegisterGame(game, targetLang ?? oldLang);
                RecordMigrated(game, target, i.LegacyPath, out _);
                migrated++;
                items.Add(new LegacyMigrationItem(i.LegacyPath, target, legacyRemoved ? "Migrated" : "MigratedLegacyRetained",
                    legacyRemoved ? $"已迁移并校验（{verify.Total} 条，{verify.TargetLang}）；旧工程已删除" : "新工程已迁移校验，但旧工程删除失败，旧文件保留"));
                if (!legacyRemoved) { /* new valid project exists; legacy retained for manual cleanup */ }
            }
            catch (Exception ex)
            {
                failed++;
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                // 失败不删除旧文件；若目标未成功校验则上方已清理
                items.Add(new LegacyMigrationItem(i.LegacyPath, target, "Failed", "迁移失败：" + ex.Message + "；旧文件保留"));
            }
        }
        return new LegacyMigrationResult(items, migrated, conflicts, failed, skipped);
    }
}
