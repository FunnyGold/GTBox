using System.Diagnostics;
using System.Text;
using System.Text.Json;
using GTBox.Core.Models;

namespace GTBox.Core.Engines;

/// <summary>
/// Godot「安全副本补丁」运行：**不改原游戏任何文件**。
///
/// 背景（2026-12-21 真实样本 pone.exe / Godot 4.6.0 / pck v3）：
///  - 很多正式导出的 Godot 构建带 <c>disable_path_overrides</c>，`--main-pack` 覆盖包路线被 Godot 拒绝；
///  - Godot 3 / 4.5+ 的 <c>.gdc/.scn/.res</c> 重新压缩或定长替换可能改坏资源（实测/历史：Could not load / p_buffer 错）；
///  - 但大量游戏的正文在明文 <c>json/*.json</c>（pone 6 个 JSON 共 381 条对话），只改这些纯文本条目、
///    原地重打包 pck 已被实测证明可被 Godot 正常加载。
///
/// 做法：
///  1) 在 GTBox 数据目录 <c>data\godot-run\&lt;gameId&gt;\</c> 下复制一份 exe + pck（独立运行副本；原目录一个字节不动）；
///  2) 只对副本做「安全文本写回」：只改 .json/.csv/.txt/.tsv/.po/.pot 等纯文本条目 + i18n 表；
///     **不改写** .tscn/.tres 场景/资源（文本格式，但需要 Godot 资源系统重建）与 .gdc/.scn/.res 二进制；
///  3) 启动时运行副本的 exe（不需要 --main-pack，不需要改原游戏、不需要管理员权限）。
///  4) 卸载 = 删除 data\godot-run\&lt;gameId&gt;\ 整个目录。
///
/// 边界：仅对「正文落在 JSON/CSV/TXT 等纯文本资源」的 Godot 游戏有效；正文在 .gdc/.scn/.res 或
/// .tscn/.tres 等非白名单资源里的条目保持原文（需要 native hook 或专用资源重建方案，暂不支持）。
/// 1.87.23 起会只读复制 exe 旁的其它运行文件（旁置 DLL、data_* 目录、资源目录等），原目录不改。
/// 告警如实：已填译文 N 条中实际写入 M 条、跳过/未匹配 K 条都会输出（按原因、按扩展名），
/// 不把 .tscn/.tres 文本场景/资源统称二进制，也不把「构建成功」当成「已证实可启动」。
/// </summary>
public static class GodotRunCopy
{
    public const string DirName = "godot-run";
    public const string MetaName = "gtbox-run-copy.json";

    /// <summary>运行副本目录：data\godot-run\&lt;gameId&gt;。</summary>
    public static string RunDir(GameEntry game) => Path.Combine(AppPaths.DataDir, DirName, game.Id);

    private static string RunRoot => Path.GetFullPath(Path.Combine(AppPaths.DataDir, DirName));

    /// <summary>运行副本的 exe 路径（还没生成时也返回预期路径）。</summary>
    public static string RunExePath(GameEntry game)
        => Path.Combine(RunDir(game), Path.GetFileName(game.ExePath ?? "game.exe"));

    /// <summary>是否已经生成过运行副本（副本 exe + 元数据存在）。</summary>
    public static bool IsInstalled(GameEntry game)
    {
        try
        {
            var dir = RunDir(game);
            return File.Exists(Path.Combine(dir, MetaName)) && File.Exists(RunExePath(game));
        }
        catch { return false; }
    }

    /// <summary>把原游戏条目换成指向运行副本的条目（ExePath/RootDir 指到 data\godot-run 下，其余不变）。</summary>
    public static GameEntry? GetRunEntry(GameEntry game)
    {
        try
        {
            var exe = RunExePath(game);
            if (!File.Exists(exe)) return null;
            return new GameEntry
            {
                Id = game.Id,
                RootDir = RunDir(game),
                ExePath = exe,
                EngineId = "godot",
                EngineName = string.IsNullOrWhiteSpace(game.EngineName) ? "Godot" : game.EngineName,
                Title = game.Title,
                TitleTranslated = game.TitleTranslated,
                CoverPath = game.CoverPath,
                RunInJapanese = game.RunInJapanese
            };
        }
        catch { return null; }
    }

    /// <summary>
    /// 生成/重建运行副本：复制 exe + pck，然后只写安全文本译文（.json/.csv/.txt/.po 等 + i18n）。
    /// 原游戏目录只读、不写任何字节。重复调用会覆盖旧副本并重新打补丁（可反复更新译文）。
    /// </summary>
    public static (bool ok, string message) Build(GameEntry game, TranslationProject? project,
        IProgress<string>? progress = null, CancellationToken ct = default)
    {
        if (project is null || project.Segments.All(s => string.IsNullOrWhiteSpace(s.Translated)))
            return (false, "还没有译文：先 extract + translate（至少要有 JSON/CSV/TXT 等纯文本条目的译文）。");
        // 先看项目里是否真有安全文本译文：若译文全在 .gdc/.scn/.res 等二进制资源里，
        // 不复制大 exe/pck、也不创建残留目录，直接说明安全副本无法处理（需等原生桥）。
        var hasSafeText = project.Segments.Any(s => s.HasTranslation && s.Original != s.Translated &&
            ((s.File ?? "").StartsWith("pck|", StringComparison.OrdinalIgnoreCase) && GodotAdapter.IsSafeTextEntry(s.File ?? "")
             || (s.File ?? "").StartsWith("i18n/", StringComparison.OrdinalIgnoreCase)));
        if (!hasSafeText)
            return (false, "没有可写入的纯文本译文（白名单 .json/.csv/.txt/.tsv/.po/.pot 或 i18n 表）：这个游戏的已填译文都位于非安全写回集合（.tscn/.tres 等需重建的场景/资源，或 .gdc/.scn/.res 等二进制资源；.txt 等白名单内尚未翻译），安全运行副本无法写入（需原生桥/专用方案）；未创建副本。");
        if (string.IsNullOrWhiteSpace(game.ExePath) || !File.Exists(game.ExePath))
            return (false, "找不到 Godot 主程序 exe：" + game.ExePath);

        var found = GodotAdapter.FindPack(game, out var packError);
        if (found is null) return (false, "没找到可读的 pck：" + (packError ?? "未知原因"));
        var (pck, source) = found.Value;
        if (GodotOverlay.IsGeneratedOverlayPath(source))
            return (false, "源包是 GTBox 覆盖包，拒绝从覆盖包复制（请先移除 gtbox_overlay.pck 再重建）");

        // 2026-12-21 Going Flat 实证：标准 Godot 编译 i18n（.translation）不能靠纯文本 JSON 修改；
        // 英文内置的自读 JSON 游戏写 i18n/en.json 也无效。先只读探测，避免复制 600MB+ 后才发现写了个寂寞。
        var i18nRuntime = GodotAdapter.InspectI18nRuntime(pck);
        var targetLocale = (project.TargetLang ?? "zh_CN").Replace('-', '_');
        if (string.IsNullOrWhiteSpace(targetLocale)) targetLocale = "zh_CN";
        var targetLangName = targetLocale switch
        {
            "zh_CN" or "zh_cn" => "简体中文",
            "zh_TW" or "zh_tw" => "繁體中文",
            "ja" => "日本語",
            "ko" => "한국어",
            _ => targetLocale
        };
        if (i18nRuntime.CompiledOnly)
        {
            var hasNonI18nSafe = project.Segments.Any(s =>
            {
                if (!s.HasTranslation || s.Original == s.Translated) return false;
                var f = s.File ?? "";
                return f.StartsWith("pck|", StringComparison.OrdinalIgnoreCase) &&
                       GodotAdapter.IsSafeTextEntry(f["pck|".Length..]);
            });
            if (!hasNonI18nSafe)
                return (false, $"标准 Godot 编译 i18n（{i18nRuntime.CompiledTranslations.Count} 个 .translation/.remap）：" +
                               "纯文本安全副本不能修改编译翻译表，写入 i18n/*.json 源表不会在游戏生效；未创建副本（需原生桥/重新编译方案）。");
        }
        var redirectsEnToTarget = i18nRuntime.EnglishTableIneffective &&
            project.Segments.Any(s => s.HasTranslation && s.Original != s.Translated &&
                (s.File ?? "").StartsWith("i18n/", StringComparison.OrdinalIgnoreCase));

        // 只允许删除/重建 data\godot-run 下的目录
        var dir = Path.GetFullPath(RunDir(game));
        if (!dir.StartsWith(RunRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            return (false, "运行副本目录异常，已中止：" + dir);

        // 失败时清掉本次写到一半的目录，避免留下没有元数据/无法启动的半成品副本。
        void CleanupFailedDir()
        {
            try
            {
                var full = Path.GetFullPath(dir);
                if (full.StartsWith(RunRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) &&
                    Directory.Exists(full))
                    Directory.Delete(full, true);
            }
            catch { }
        }
        try
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);

            // 1) 复制 exe
            var runExe = Path.Combine(dir, Path.GetFileName(game.ExePath));
            File.Copy(game.ExePath, runExe, overwrite: true);
            var copied = new List<string> { Path.GetFileName(game.ExePath) };

            // 2) 外部 pck：复制源包 + exe 同目录的其它 .pck（多包游戏；绝不复制 gtbox_overlay.pck）
            if (!pck.IsEmbedded)
            {
                var srcDir = Path.GetDirectoryName(Path.GetFullPath(source))!;
                var copyNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.GetFileName(source) };
                try
                {
                    foreach (var other in Directory.EnumerateFiles(srcDir, "*.pck", SearchOption.TopDirectoryOnly))
                        if (!GodotOverlay.IsGeneratedOverlayPath(other)) copyNames.Add(Path.GetFileName(other));
                }
                catch { }
                foreach (var name in copyNames)
                {
                    if (name.Equals(Path.GetFileName(game.ExePath), StringComparison.OrdinalIgnoreCase)) continue;
                    File.Copy(Path.Combine(srcDir, name), Path.Combine(dir, name), overwrite: true);
                    copied.Add(name);
                }
            }

            // 2.5) 复制旁置运行文件：有些 Godot 导出把渲染/平台 DLL、data_* 目录、mods、资源目录放在 exe 旁，
            // 只复制 exe+pck 的运行副本会缺 DLL/数据而打不开（实测 Byte 4.7.1：geqo.windows...dll + data_DesktopPets...）。
            // 只读原目录；跳过 .pck（上面已处理）、覆盖层、快捷方式、GTBox 自身运行产物、日志/临时文件。
            // 保存/账户等用户数据也随副本隔离（不改原目录）；这样副本的存档不会污染原件。
            var srcGameDir = Path.GetDirectoryName(Path.GetFullPath(game.ExePath))!;
            var copiedSet = new HashSet<string>(copied, StringComparer.OrdinalIgnoreCase);
            void CopyCompanionDir(string from, string toRel)
            {
                var toDir = Path.Combine(dir, toRel);
                Directory.CreateDirectory(toDir);
                var info = new DirectoryInfo(from);
                foreach (var f in info.EnumerateFiles())
                {
                    if ((f.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    if (f.Name.Equals(MetaName, StringComparison.OrdinalIgnoreCase)) continue;
                    if (f.Name.EndsWith(".pck", StringComparison.OrdinalIgnoreCase) ||
                        f.Name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ||
                        f.Name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) ||
                        f.Name.StartsWith("gtbox_overlay", StringComparison.OrdinalIgnoreCase)) continue;
                    var rel = Path.Combine(toRel, f.Name);
                    if (toRel.Length == 0 && copiedSet.Contains(f.Name)) continue;
                    ct.ThrowIfCancellationRequested();
                    File.Copy(f.FullName, Path.Combine(toDir, f.Name), overwrite: true);
                    if (!copied.Contains(rel)) copied.Add(rel);
                }
                foreach (var d in info.EnumerateDirectories())
                {
                    if ((d.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    if (d.Name.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
                        d.Name.StartsWith("gtbox-run", StringComparison.OrdinalIgnoreCase)) continue;
                    var rel = Path.Combine(toRel, d.Name);
                    ct.ThrowIfCancellationRequested();
                    CopyCompanionDir(d.FullName, rel);
                }
            }
            try
            {
                if (!string.Equals(Path.GetFullPath(srcGameDir), dir, StringComparison.OrdinalIgnoreCase))
                {
                    // 顶层文件：exe 已复制、pck 已单独复制；其余非 pck/临时文件全部保留（如 DLL、json、txt、ini）。
                    foreach (var f in new DirectoryInfo(srcGameDir).EnumerateFiles())
                    {
                        if ((f.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        if (f.Name.Equals(Path.GetFileName(game.ExePath), StringComparison.OrdinalIgnoreCase)) continue;
                        if (f.Name.Equals(MetaName, StringComparison.OrdinalIgnoreCase)) continue;
                        if (f.Name.EndsWith(".pck", StringComparison.OrdinalIgnoreCase) ||
                            f.Name.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ||
                            f.Name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) ||
                            f.Name.StartsWith("gtbox_overlay", StringComparison.OrdinalIgnoreCase)) continue;
                        if (copiedSet.Contains(f.Name)) continue;
                        ct.ThrowIfCancellationRequested();
                        File.Copy(f.FullName, Path.Combine(dir, f.Name), overwrite: true);
                        copied.Add(f.Name);
                    }
                    foreach (var d in new DirectoryInfo(srcGameDir).EnumerateDirectories())
                    {
                        if ((d.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        if (d.Name.Equals(".git", StringComparison.OrdinalIgnoreCase) ||
                            d.Name.StartsWith("gtbox-run", StringComparison.OrdinalIgnoreCase)) continue;
                        ct.ThrowIfCancellationRequested();
                        CopyCompanionDir(d.FullName, d.Name);
                    }
                }
            }
            catch (OperationCanceledException) { CleanupFailedDir(); throw; }
            catch (Exception ex)
            {
                CleanupFailedDir();
                return (false, "复制 Godot 旁置运行文件失败：" + ex.Message);
            }

            // 3) 只写安全文本：safeTextOnly=true，非白名单扩展名（.tscn/.tres 场景/资源与 .gdc/.scn/.res 二进制）整组跳过、不动
            var runGame = new GameEntry
            {
                Id = game.Id + "-runcopy",
                RootDir = dir,
                ExePath = runExe,
                EngineId = "godot",
                EngineName = game.EngineName,
                Title = game.Title
            };
            var stats = new GodotPatchStats();
            var patch = new GodotAdapter().ApplyCore(runGame, project,
                new PatchOptions { CreateBackup = false }, progress, ct,
                mergeI18nInPlace: true, safeTextOnly: true, statsArg: stats);
            foreach (var w in patch.Warnings) progress?.Report("  ! " + w);

            if (!stats.Committed || patch.ValuesChanged == 0 || patch.ChangedPaths.Count == 0)
            {
                var why = patch.Warnings.LastOrDefault() ?? "没有匹配到可写入的纯文本译文";
                CleanupFailedDir();
                return (false, "安全文本写回没有落盘（只写白名单 .json/.csv/.txt/.tsv/.po/.pot 等纯文本 + i18n；.tscn/.tres 场景/资源与 .gdc/.scn/.res 二进制不参与）：" + why);
            }

            // 4) 元数据（方便诊断/回归；不含任何用户数据）
            var written = patch.ValuesChanged;
            var skippedOrUnmatched = Math.Max(0, stats.FilledTotal - written);
            var coverage = $"已填译文 {stats.FilledTotal} 条、实际写入 {written} 条、跳过/未匹配 {skippedOrUnmatched} 条";
            var meta = new RunCopyMeta
            {
                GameId = game.Id,
                SourceExe = game.ExePath,
                SourcePack = source,
                RunExe = runExe,
                Copied = copied,
                SafeTextOnly = true,
                ValuesChanged = patch.ValuesChanged,
                FilesChanged = patch.FilesChanged,
                ChangedPaths = patch.ChangedPaths.ToList(),
                FilledTranslations = stats.FilledTotal,
                WrittenTranslations = written,
                SkippedOrUnmatched = skippedOrUnmatched,
                ProjectEntriesTotal = stats.AllByExt.Values.Sum(),
                ProjectEntriesByExt = new Dictionary<string, int>(stats.AllByExt, StringComparer.OrdinalIgnoreCase),
                UnwrittenByReason = new Dictionary<string, int>(stats.UnwrittenByReason, StringComparer.Ordinal),
                BuiltAt = DateTimeOffset.Now.ToString("yyyy-MM-ddTHH:mm:ssK")
            };
            File.WriteAllText(Path.Combine(dir, MetaName),
                JsonSerializer.Serialize(meta, new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                }), new UTF8Encoding(false));

            if (redirectsEnToTarget)
                return (true, $"已生成安全运行副本（原游戏不改）：{dir}；改了 {patch.FilesChanged} 个白名单纯文本文件、{written} 处译文；{coverage}；" +
                              "未改动非白名单条目（.tscn/.tres 场景/资源需资源系统重建；.gdc/.scn/.res 二进制未改写未重压缩）。" +
                              $"注意：该游戏英文为内置文案（脚本含 English=built-in，不读取 i18n/en.json），i18n 译文已改写入目标语言表 " +
                              $"i18n/{targetLocale}.json（en.json 不会写入）；英文界面保持原文，不会自动变中文。" +
                              $"需在游戏内 Settings → Language 选择 {targetLangName} 后才会读取该语言表（不会自动切换；中文画面请切换后确认）。");
            return (true, $"已生成安全运行副本（原游戏不改）：{dir}；改了 {patch.FilesChanged} 个白名单纯文本文件、{written} 处译文；{coverage}；" +
                          "未改动非白名单条目（.tscn/.tres 场景/资源需资源系统重建；.gdc/.scn/.res 二进制未改写未重压缩）。" +
                          "启动运行副本 exe 即可生效（仅白名单纯文本与 i18n 文案；启动兼容性以真实启动验证为准）。");
        }
        catch (Exception ex)
        {
            CleanupFailedDir();
            return (false, "生成安全运行副本失败：" + ex.Message);
        }
    }

    /// <summary>用运行副本启动游戏（不带 --main-pack；WorkingDirectory 指向副本目录）。</summary>
    public static (bool ok, string message) Launch(GameEntry game, string extraArgs = "")
    {
        var run = GetRunEntry(game);
        if (run is null) return (false, "还没生成安全运行副本，先 --run-copy。");
        try
        {
            var psi = new ProcessStartInfo(run.ExePath)
            {
                WorkingDirectory = run.RootDir,
                UseShellExecute = false,
                Arguments = extraArgs ?? ""
            };
            var p = Process.Start(psi);
            return (true, $"已启动安全运行副本（原游戏未改）：{run.ExePath}" + (p is null ? "" : $"，PID={p.Id}"));
        }
        catch (Exception ex) { return (false, "启动运行副本失败：" + ex.Message); }
    }

    /// <summary>卸载：删除 data\godot-run\&lt;gameId&gt;\（原游戏从未被改过）。</summary>
    public static (bool ok, string message) Remove(GameEntry game)
    {
        try
        {
            var dir = Path.GetFullPath(RunDir(game));
            if (!dir.StartsWith(RunRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return (false, "运行副本目录异常，拒绝删除：" + dir);
            if (!Directory.Exists(dir)) return (true, "本来就没生成安全运行副本");
            Directory.Delete(dir, true);
            return (true, "已删除安全运行副本：" + dir);
        }
        catch (Exception ex) { return (false, "删除运行副本失败（游戏进程可能还在运行？）：" + ex.Message); }
    }

    private sealed class RunCopyMeta
    {
        public string GameId { get; set; } = "";
        public string SourceExe { get; set; } = "";
        public string SourcePack { get; set; } = "";
        public string RunExe { get; set; } = "";
        public List<string> Copied { get; set; } = new();
        public bool SafeTextOnly { get; set; } = true;
        public int ValuesChanged { get; set; }
        public int FilesChanged { get; set; }
        public List<string> ChangedPaths { get; set; } = new();
        public int FilledTranslations { get; set; }
        public int WrittenTranslations { get; set; }
        public int SkippedOrUnmatched { get; set; }
        public int ProjectEntriesTotal { get; set; }
        public Dictionary<string, int> ProjectEntriesByExt { get; set; } = new();
        public Dictionary<string, int> UnwrittenByReason { get; set; } = new();
        public string BuiltAt { get; set; } = "";
    }
}
