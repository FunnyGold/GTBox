using System.Diagnostics;
using System.IO;
using System.Text;
using GTBox.Core.Models;
using GTBox.Core.Saves;

namespace GTBox.Core.Engines;

/// <summary>
/// Godot 的"注入式"翻译：**不改游戏文件**，而是生成一份 <c>gtbox_overlay.pck</c>，
/// 启动时加 <c>--main-pack gtbox_overlay.pck</c> 让 Godot 用我们的包当主数据包。
///
/// 依据（2026-12-13 实测）：
///  - 在内嵌 pck 的 exe 旁放同名 &lt;exe&gt;.pck **不会**被加载（--verbose 日志里没有任何记录）；
///  - 但 <c>--main-pack</c> **会**被采纳（给非法文件时 Godot 直接报 "Cannot open resource pack"）。
///
/// 代价：覆盖包是**完整一份游戏数据**（原 pck 全量复制 + 文本条目替换），
/// 所以 25 MB 的游戏约 25 MB、650 MB 的游戏约 650 MB；换来的是原文件一个字节都不动。
/// </summary>
public static class GodotOverlay
{
    public const string FileName = "gtbox_overlay.pck";

    /// <summary>
    /// 这个 Godot 构建是否允许 <c>--main-pack</c> 覆盖路径。
    ///
    /// 实测：导出时可以关掉 `disable_path_overrides`，此时运行会直接报
    /// "compiled without support for path overrides" 并退出。
    /// 该字符串就编在 exe 里，所以扫一遍 exe 即可静态判断，**不用启动游戏**。
    /// （验证：pone.exe 含该串 → 不支持；Project Hadal 不含 → 支持。）
    /// </summary>
    public static bool SupportsPathOverrides(GameEntry game)
    {
        var exe = game.ExePath;
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe)) return false;
        const string needle = "without support for path overrides";
        var pat = Encoding.ASCII.GetBytes(needle);
        try
        {
            using var fs = new FileStream(exe, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var buf = new byte[1 << 20];
            var carry = Array.Empty<byte>();
            int n;
            while ((n = fs.Read(buf, 0, buf.Length)) > 0)
            {
                var chunk = new byte[carry.Length + n];
                Buffer.BlockCopy(carry, 0, chunk, 0, carry.Length);
                Buffer.BlockCopy(buf, 0, chunk, carry.Length, n);
                if (IndexOf(chunk, pat) >= 0) return false;      // 含该串 → 禁用覆盖
                var keep = Math.Min(pat.Length + 8, chunk.Length);
                carry = new byte[keep];
                Buffer.BlockCopy(chunk, chunk.Length - keep, carry, 0, keep);
            }
            return true;
        }
        catch { return false; }
    }

    private static int IndexOf(byte[] hay, byte[] pat)
    {
        for (int i = 0; i + pat.Length <= hay.Length; i++)
        {
            int k = 0;
            while (k < pat.Length && hay[i + k] == pat[k]) k++;
            if (k == pat.Length) return i;
        }
        return -1;
    }

    public static string? OverlayPath(GameEntry game)
        => string.IsNullOrWhiteSpace(game.RootDir) ? null : Path.Combine(game.RootDir, FileName);

    /// <summary>P1-A：这个 pck 路径是不是 GTBox 自己生成的覆盖包（含其备份副本，不能作为源包）。</summary>
    public static bool IsGeneratedOverlayPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        var name = Path.GetFileName(path);
        return name.Equals(FileName, StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith("gtbox_overlay.", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsInstalled(GameEntry game)
    {
        var p = OverlayPath(game);
        return p is not null && File.Exists(p);
    }

    /// <summary>
    /// 构建前安全闸：把实测会"生成成功但启动崩溃"的构建提前拦住并说明原因。
    /// 实测：魅魔庄园（Godot 3.3.2 / pck v1）报 Cannot get class；
    /// Project Hadal（4.5.1 / v3）报 p_buffer[0] != 'G'；Going Flat（4.4.1 / v2）通过。
    /// </summary>
    public static (bool ok, string reason) CheckBuildable(GameEntry game, TranslationProject? project)
    {
        if (!SupportsPathOverrides(game))
            return (false, "这个游戏的导出构建禁用了路径覆盖（disable_path_overrides=yes），" +
                           "`--main-pack` 会被 Godot 直接拒绝。请改用常规「提取 → 翻译 → 回写」。");

        var found = GodotAdapter.FindPack(game, out var packError);
        if (found is null)
            return (false, "没找到可读的 pck：" + (packError ?? "未知原因"));

        var (pck, _) = found.Value;

        // Godot 3（pck v1）：.gdc 是另一套字节码，定长替换会把它改坏
        if (pck.FormatVersion == 1)
            return (false, $"这是 Godot {pck.GodotVersion}（pck v1）的构建：`.gdc` 是 Godot 3 的字节码格式，" +
                           "GTBox 的定长替换会把它改坏（实测启动报 `Cannot get class`）。" +
                           "建议改用常规回写，或等 Godot 3 专用方案。");

        // 4.5+ 的 .gdc 压缩/头格式与 4.4 不同
        if (pck.GodotMajor >= 4 && pck.GodotMinor >= 5 && PatchesBinary(project))
            return (false, $"这是 Godot {pck.GodotVersion}：`.gdc/.scn/.res` 的格式与 4.4 不同，" +
                           "覆盖包重新压缩后 Godot 会报 `p_buffer[0] != 'G'`（实测 4.5.1）。" +
                           "建议改用常规回写，或只翻译不含这些二进制的条目。");

        return (true, "");
    }

    /// <summary>项目里是否有"会被写进 .gdc/.scn/.res"的已译条目（这类条目触发二进制重压缩）。</summary>
    private static bool PatchesBinary(TranslationProject? project)
    {
        if (project is null) return false;
        foreach (var seg in project.Segments)
        {
            if (string.IsNullOrWhiteSpace(seg.Translated) || seg.Excluded) continue;
            var f = (seg.File ?? "").ToLowerInvariant();
            if (f.EndsWith(".gdc") || f.EndsWith(".scn") || f.EndsWith(".res")) return true;
        }
        return false;
    }


    /// <summary>
    /// 生成覆盖包：读原 pck（内嵌/外部都行）→ 套用现有译文回写逻辑 → 另存为覆盖包。
    /// 实现上复用 <see cref="GodotAdapter.Apply"/>：在临时目录里放一份 pck 副本，
    /// 对"临时游戏"跑回写，再把结果复制成覆盖包 —— 这样文本替换规则只有一份。
    /// </summary>
    public static (bool ok, string message) Build(GameEntry game, TranslationProject project,
        IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var overlay = OverlayPath(game);
        if (overlay is null) return (false, "游戏目录为空");

        // 构建前安全闸：Godot 3（v1）/ 4.5+ 改二进制 / 禁用路径覆盖，都会生成成功但启动崩溃
        var gate = CheckBuildable(game, project);
        if (!gate.ok) return (false, gate.reason);

        var found = GodotAdapter.FindPack(game, out var packError);
        if (found is null) return (false, "没找到可读的 pck：" + (packError ?? "未知原因"));
        var (pck, source) = found.Value;
        // P1-A：双保险——即便 FindPack 将来被改动，也绝不从覆盖包（或覆盖包备份）取源。
        if (IsGeneratedOverlayPath(source))
            return (false, "只找到了 GTBox 覆盖包本身，找不到原始游戏包：" + Path.GetFileName(source) +
                           "（请先移除/改名 gtbox_overlay.pck 后重试）");

        // 空间预检：覆盖包是整份数据副本，先估算再决定要不要动手（避免写到一半把盘写满）
        var estimate = EstimateSize(game) ?? 0;
        if (estimate > 0)
        {
            try
            {
                var targetDir = Path.GetDirectoryName(overlay)!;
                var drive = new DriveInfo(Path.GetPathRoot(targetDir) ?? targetDir);
                var need = (long)(estimate * 1.15);          // 15% 余量
                if (drive.AvailableFreeSpace < need)
                    return (false, $"磁盘空间不够：覆盖包约需 {need / 1048576.0:0} MB（原数据 {estimate / 1048576.0:0} MB + 15% 余量），" +
                                   $"目标盘只剩 {drive.AvailableFreeSpace / 1048576.0:0} MB。请清理空间或换到更大的盘。");
            }
            catch { /* 拿不到磁盘信息就不拦，继续 */ }
        }

        // 不用 Path.GetTempPath()：本机沙箱/权限会挡住 %TEMP%（实测 "Access to ... Temp is denied"），
        // 统一放 GTBox 的 data\tmp 下，可写且便于清理。
        var tmpRoot = Path.Combine(AppPaths.DataDir, "tmp");
        Directory.CreateDirectory(tmpRoot);
        var tmp = Path.Combine(tmpRoot, "godot-overlay-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(tmp);
            // 1) 把原 pck 落成一份普通 pck 文件（内嵌的也转成独立文件）
            pck.LoadAllData();
            var originalPck = pck.Build();
            var tmpPck = Path.Combine(tmp, "overlay.pck");
            File.WriteAllBytes(tmpPck, originalPck);

            // 2) 对"临时游戏"跑现有回写：它会把译文写进 tmpPck
            var tmpGame = new GameEntry
            {
                Id = game.Id + "-overlay", RootDir = tmp, ExePath = game.ExePath,
                EngineId = "godot", EngineName = game.EngineName, Title = game.Title
            };
            var patch = new GodotAdapter().ApplyCore(tmpGame, project, new PatchOptions { CreateBackup = false },
                                                progress, ct, mergeI18nInPlace: true);
            if (patch.ValuesChanged == 0)
                return (false, "没有可写入的译文（项目里没有已翻译的 Godot 文本）");

            // 3) 复制成覆盖包
            File.Copy(tmpPck, overlay, overwrite: true);
            var size = new FileInfo(overlay).Length;
            var message = $"已生成 {FileName}（{size / 1048576.0:0.#} MB，改了 {patch.ValuesChanged} 处文本；" +
                          $"启动时加 --main-pack 使用，删掉该文件即卸载）";
            // Round86：ApplyCore 的警告以前被丢弃（尤其“英文为内置需游戏内切语言”），成功消息必须把 warning 带给上层/CLI。
            var warnings = patch.Warnings.Where(w => !string.IsNullOrWhiteSpace(w)).ToList();
            if (warnings.Count > 0)
                message += "\n警告：" + string.Join("\n警告：", warnings);
            return (true, message);
        }
        catch (Exception ex)
        {
            return (false, "生成覆盖包失败：" + ex.Message);
        }
        finally
        {
            try { Directory.Delete(tmp, true); } catch { }
        }
    }

    /// <summary>
    /// 预估覆盖包体积：覆盖包 = 原 pck 全量副本（文本条目被替换，体积基本不变）。
    /// 找不到 pck 时返回 null。
    /// </summary>
    public static long? EstimateSize(GameEntry game)
    {
        var found = GodotAdapter.FindPack(game, out _);
        if (found is null) return null;
        var (pck, source) = found.Value;
        try
        {
            // 内嵌 pck 的体积 = exe 末尾记录的大小；外部 pck 就是文件大小
            if (pck.IsEmbedded)
            {
                // 内嵌 pck：文件末尾 12 字节 = [u64 pck大小][u32 "GDPC"]
                using var fs = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                var total = fs.Length;
                if (total > 16)
                {
                    fs.Seek(-12, SeekOrigin.End);
                    var buf = new byte[8];
                    fs.ReadExactly(buf, 0, 8);
                    var pckSize = BitConverter.ToUInt64(buf, 0);
                    if (pckSize > 0 && (long)pckSize < total) return (long)pckSize;
                }
            }
            return new FileInfo(source).Length;
        }
        catch { return null; }
    }

    /// <summary>用覆盖包启动游戏（不改原 pck/exe）。</summary>
    public static (bool ok, string message) Launch(GameEntry game)
    {
        var overlay = OverlayPath(game);
        if (overlay is null || !File.Exists(overlay)) return (false, "还没生成覆盖包");
        var exe = game.ExePath;
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe)) return (false, "找不到游戏 exe");

        try
        {
            var psi = new ProcessStartInfo(exe)
            {
                WorkingDirectory = Path.GetDirectoryName(exe)!,
                UseShellExecute = false
            };
            psi.ArgumentList.Add("--main-pack");
            psi.ArgumentList.Add(overlay);
            Process.Start(psi);
            return (true, "已用覆盖包启动：" + Path.GetFileName(overlay));
        }
        catch (Exception ex) { return (false, "启动失败：" + ex.Message); }
    }

    /// <summary>卸载：删掉覆盖包（原文件从未被改过）。</summary>
    public static (bool ok, string message) Remove(GameEntry game)
    {
        var overlay = OverlayPath(game);
        if (overlay is null) return (false, "游戏目录为空");
        try
        {
            if (!File.Exists(overlay)) return (true, "本来就没生成");
            File.Delete(overlay);
            return (true, "已删除 " + FileName);
        }
        catch (Exception ex) { return (false, "删除失败：" + ex.Message); }
    }
}

/// <summary>Round86：Godot 覆盖包“英文内置需游戏内切语言”提示的纯识别/文案策略（CLI 成功消息→运行时准备→宿主可见提示共用）。</summary>
public static class GodotLanguageAdvisory
{
    public const string OriginalSummary = "Godot：已生成覆盖包（原文件不动），启动时带 --main-pack";
    public const string SettingsMarker = "Settings → Language";
    public const string AdvisorySummary = "Godot：已生成覆盖包（原文件不动），启动时带 --main-pack；注意：该游戏英文为内置，默认英文界面仍显示原文；请进入游戏 Settings → Language 选择简体中文后再显示译文；启动参数 --language 不会自动切换此游戏。";
    public const string AdvisoryHint = "进入游戏后请打开 Settings → Language 选择简体中文（默认英文仍显示原文，启动参数 --language 不会自动切换此游戏；切换后核对画面）。";
    public const string HostAdvisory = "注意：Godot 覆盖包已生成，但该游戏英文为内置，默认英文界面仍显示原文；请进入游戏 Settings → Language 选择简体中文后再显示译文；启动参数 --language 不会自动切换此游戏。";

    /// <summary>识别 GodotAdapter “英文为内置 / English=built-in / 需在游戏内切语言”的 warning（普通覆盖包成功消息返回 false）。</summary>
    public static bool HasManualLanguageSwitchWarning(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var builtin = text.Contains("英文为内置", StringComparison.Ordinal)
                      || text.Contains("英文内置", StringComparison.Ordinal)
                      || text.Contains("English=built-in", StringComparison.OrdinalIgnoreCase);
        var needsSwitch = text.Contains(SettingsMarker, StringComparison.Ordinal)
                          || (text.Contains("Settings", StringComparison.OrdinalIgnoreCase) && text.Contains("Language", StringComparison.OrdinalIgnoreCase))
                          || text.Contains("需在游戏内", StringComparison.Ordinal)
                          || text.Contains("选择目标语言", StringComparison.Ordinal)
                          || text.Contains("切换语言", StringComparison.Ordinal);
        return builtin && needsSwitch;
    }

    public static string SummaryFor(bool manualSwitchWarning) => manualSwitchWarning ? AdvisorySummary : OriginalSummary;
    public static string HintFor(bool manualSwitchWarning) => manualSwitchWarning ? AdvisoryHint : "";

    /// <summary>
    /// Round86 must-fix：只有真正的 --main-pack 覆盖包成功准备才追加宿主“覆盖包已生成”提示；
    /// GodotRunCopy 安全运行副本的 Summary 也可能含同一英文内置 warning，绝不能误当覆盖包来源（不谎称、不改 run-copy 流程）。
    /// </summary>
    public static bool ShouldShowHostAdvisory(bool failureIsNone, bool hasRunCopyGame, string? extraArgs, string? summary, string? hint)
    {
        if (!failureIsNone || hasRunCopyGame) return false;
        if (string.IsNullOrWhiteSpace(extraArgs) || !extraArgs.Contains("--main-pack", StringComparison.Ordinal)) return false;
        return HasManualLanguageSwitchWarning((summary ?? "") + "\n" + (hint ?? ""));
    }
}
