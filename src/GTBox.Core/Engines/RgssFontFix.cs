using System.Text;
using System.Text.Json;
using GTBox.Core.Models;
using GTBox.Core.Saves;
using GTBox.Core.Storage;

namespace GTBox.Core.Engines;

/// <summary>
/// G7 RGSS（XP/VX/VX Ace）字体修复：不改原脚本/原加密包，生成 Data\Scripts.gtboxfont.*（在 Main 前插入 GTBoxFontFix），
/// 并让 Game.ini 的 Scripts 指向它；Ruby 脚本在启动时把系统 CJK/Emoji 字体追加到 Font.default_name（保留原默认字体在前）。
/// 仅支持散装 Data\Scripts.*；遇到 Game.rgss* 加密包或已装 RGSS作弊脚本时拒绝并说明，不写任何文件。
/// </summary>
public static class RgssFontFix
{
    public const string ScriptName = "GTBoxFontFix";

    public static bool Supports(GameEntry g) => g.EngineId is "vxace" or "xp" or "vx";

    private static bool Legacy(GameEntry g) => g.EngineId is "xp" or "vx";

    private static string ScriptsFileName(GameEntry g) => g.EngineId switch
    {
        "xp" => "Scripts.rxdata",
        "vx" => "Scripts.rvdata",
        _ => "Scripts.rvdata2"
    };

    public static string ScriptsOutNameFor(GameEntry g) => g.EngineId switch
    {
        "xp" => "Scripts.gtboxfont.rxdata",
        "vx" => "Scripts.gtboxfont.rvdata",
        _ => "Scripts.gtboxfont.rvdata2"
    };

    private static string ArchiveNameFor(GameEntry g) => g.EngineId switch
    {
        "xp" => "Game.rgssad",
        "vx" => "Game.rgss2a",
        _ => "Game.rgss3a"
    };

    private static string DataDir(GameEntry g) => Path.Combine(g.RootDir, "Data");
    private static string IniPath(GameEntry g) => Path.Combine(g.RootDir, "Game.ini");
    public static string ScriptsOut(GameEntry g) => Path.Combine(DataDir(g), ScriptsOutNameFor(g));
    private static string MarkerDir(GameEntry g) => Path.Combine(AppPaths.DataDir, "fonts", "rgss", g.Id);
    private static string MarkerPath(GameEntry g) => Path.Combine(MarkerDir(g), "install.json");

    public static string BuildRubyScript() =>
        "# GTBox RGSS font fallback (G7)\n" +
        "# 在 Main 之前运行；只追加 Font.default_name fallback，不覆盖原默认字体；异常时保持游戏原行为。\n" +
        "begin\n" +
        "  if defined?(Font) && Font.respond_to?(:default_name) && Font.respond_to?(:default_name=)\n" +
        "    _gtbox_orig = Font.default_name\n" +
        "    _gtbox_orig = [_gtbox_orig] unless _gtbox_orig.is_a?(Array)\n" +
        "    _gtbox_fb = [\"Microsoft YaHei\", \"Noto Sans SC\", \"SimHei\", \"SimSun\", \"Segoe UI Emoji\"]\n" +
        "    Font.default_name = (_gtbox_orig + _gtbox_fb).uniq\n" +
        "  end\n" +
        "rescue Exception\n" +
        "end\n";

    private sealed class RgssFontMarker
    {
        public string GameId { get; set; } = "";
        public string PreviousScripts { get; set; } = "";
        public string ScriptsOut { get; set; } = "";
        public long InstalledAt { get; set; }
    }

    private static RgssFontMarker? TryReadMarker(GameEntry g)
    {
        try
        {
            if (!File.Exists(MarkerPath(g))) return null;
            return JsonSerializer.Deserialize<RgssFontMarker>(File.ReadAllText(MarkerPath(g), Encoding.UTF8));
        }
        catch { return null; }
    }

    public static bool IsInstalled(GameEntry g)
    {
        try
        {
            if (!File.Exists(MarkerPath(g)) || !File.Exists(ScriptsOut(g)) || !File.Exists(IniPath(g))) return false;
            var ini = File.ReadAllText(IniPath(g), Encoding.UTF8);
            return ini.Contains(ScriptsOutNameFor(g), StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    /// <summary>只读状态：Scripts 指向、是否加密包、脚本段数、当前是否已安装字体修复。</summary>
    public static (bool installed, string scriptsValue, int sections, bool archive, string message) Status(GameEntry g)
    {
        if (!Supports(g)) return (false, "", 0, false, "只支持 RPG Maker XP/VX/VX Ace。");
        if (!File.Exists(IniPath(g))) return (false, "", 0, false, "找不到 Game.ini。");
        var ini = File.ReadAllText(IniPath(g), Encoding.UTF8);
        var scripts = ReadScriptsValue(ini) ?? ("Data\\" + ScriptsFileName(g));
        var archive = File.Exists(Path.Combine(g.RootDir, ArchiveNameFor(g)));
        var sections = 0;
        if (!archive)
        {
            try
            {
                var p = Path.Combine(g.RootDir, scripts.Replace('/', '\\'));
                if (File.Exists(p)) sections = RgssScripts.Parse(File.ReadAllBytes(p)).Count;
            }
            catch { }
        }
        var installed = IsInstalled(g);
        var msg = archive
            ? "检测到 " + ArchiveNameFor(g) + " 加密脚本包：rgssfont 仅支持散装 Data/Scripts.*，不会改写加密包。"
            : installed ? "当前：已安装 RGSS 字体修复" : "当前：未安装 RGSS 字体修复";
        return (installed, scripts, sections, archive, msg);
    }

    public static (bool ok, string message) Install(GameEntry g)
    {
        try
        {
            if (!Supports(g)) return (false, "只支持 RPG Maker XP/VX/VX Ace。");
            if (!File.Exists(IniPath(g))) return (false, "找不到 Game.ini。");
            var archivePath = Path.Combine(g.RootDir, ArchiveNameFor(g));
            if (File.Exists(archivePath))
                return (false, "检测到加密脚本包 " + ArchiveNameFor(g) + "：rgssfont 仅支持散装 Data/Scripts.*，未改动任何文件。");
            if (IsInstalled(g)) return (true, "RGSS 字体修复已安装（如需更新请先卸载）。");
            if (RgssCheats.IsInstalled(g))
                return (false, "检测到 RGSS 作弊脚本已安装：请先卸载 RGSS 作弊脚本再安装字体修复（二者都会改写 Game.ini 的 Scripts 指向）。");

            var iniText = Encoding.UTF8.GetString(File.ReadAllBytes(IniPath(g)));
            var current = ReadScriptsValue(iniText);
            if (current is not null && current.EndsWith(ScriptsOutNameFor(g), StringComparison.OrdinalIgnoreCase))
                return (false, "Game.ini 已指向 " + ScriptsOutNameFor(g) + " 但缺少安装标记；请先 --uninstall 或恢复备份后再安装。");
            var originalPath = current is null
                ? Path.Combine(DataDir(g), ScriptsFileName(g))
                : Path.Combine(g.RootDir, current.Replace('/', '\\'));
            if (!File.Exists(originalPath))
                return (false, "找不到 " + originalPath + "（Data 可能被加密或改名）。");

            var raw = File.ReadAllBytes(originalPath);
            var sections = RgssScripts.Parse(raw);
            var maxId = sections.Count == 0 ? 0 : sections.Max(s => s.Id);
            var appended = RgssScripts.InsertBeforeMain(raw, maxId + 1, ScriptName, BuildRubyScript(), Legacy(g));
            var check = RgssScripts.Parse(appended);
            if (check.Count != sections.Count + 1 || !check.Any(s => s.Name == ScriptName))
                return (false, "生成的脚本文件校验失败，已中止（游戏文件未改动）。");

            Directory.CreateDirectory(MarkerDir(g));
            var outPath = ScriptsOut(g);
            var marker = new RgssFontMarker
            {
                GameId = g.Id,
                PreviousScripts = current ?? ("Data\\" + ScriptsFileName(g)),
                ScriptsOut = outPath,
                InstalledAt = DateTimeOffset.Now.ToUnixTimeMilliseconds()
            };
            try
            {
                EncodingHelper.WriteBytes(outPath, appended);
                EncodingHelper.WriteText(MarkerPath(g), JsonSerializer.Serialize(marker, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
                EncodingHelper.WriteBytes(IniPath(g), Encoding.UTF8.GetBytes(SetScriptsValue(iniText, "Data\\" + ScriptsOutNameFor(g))));
            }
            catch
            {
                try { if (File.Exists(outPath)) File.Delete(outPath); } catch { }
                try { if (File.Exists(MarkerPath(g))) File.Delete(MarkerPath(g)); } catch { }
                throw;
            }
            var msg = $"已安装 RGSS 字体修复：{ScriptName}（Font.default_name 追加 CJK/Emoji fallback；需重启游戏）";
            Log.Info(msg + " → " + outPath);
            return (true, msg);
        }
        catch (Exception ex)
        {
            Log.Error("RGSS 字体修复安装失败：" + ex);
            return (false, "安装失败：" + ex.Message);
        }
    }

    public static (bool ok, string message) Uninstall(GameEntry g)
    {
        try
        {
            if (!Supports(g)) return (false, "只支持 RPG Maker XP/VX/VX Ace。");
            var marker = TryReadMarker(g);
            var notes = new List<string>();
            if (File.Exists(IniPath(g)))
            {
                var ini = File.ReadAllText(IniPath(g), Encoding.UTF8);
                if (ini.Contains(ScriptsOutNameFor(g), StringComparison.OrdinalIgnoreCase))
                {
                    var target = marker?.PreviousScripts;
                    if (string.IsNullOrWhiteSpace(target) || target.Contains(ScriptsOutNameFor(g), StringComparison.OrdinalIgnoreCase))
                        target = "Data\\" + ScriptsFileName(g);
                    EncodingHelper.WriteText(IniPath(g), SetScriptsValue(ini, target), Encoding.UTF8);
                    notes.Add("Game.ini Scripts 已还原为 " + target);
                }
            }
            if (File.Exists(ScriptsOut(g))) { File.Delete(ScriptsOut(g)); notes.Add("已删除 " + ScriptsOutNameFor(g)); }
            if (Directory.Exists(MarkerDir(g))) { try { Directory.Delete(MarkerDir(g), true); } catch { } }
            if (notes.Count == 0) return (true, "未安装 RGSS 字体修复，没有可还原的文件");
            return (true, string.Join("；", notes));
        }
        catch (Exception ex)
        {
            Log.Error("RGSS 字体修复卸载失败：" + ex);
            return (false, "卸载失败：" + ex.Message);
        }
    }

    private static string? ReadScriptsValue(string ini)
    {
        foreach (var line in ini.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var t = line.Trim();
            if (t.StartsWith("Scripts=", StringComparison.OrdinalIgnoreCase)) return t["Scripts=".Length..].Trim();
        }
        return null;
    }

    private static string SetScriptsValue(string ini, string value)
    {
        var eol = ini.Contains("\r\n") ? "\r\n" : "\n";
        var lines = ini.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').ToList();
        for (int i = 0; i < lines.Count; i++)
        {
            var trimmed = lines[i].TrimStart();
            if (!trimmed.StartsWith("Scripts=", StringComparison.OrdinalIgnoreCase)) continue;
            var indent = lines[i][..(lines[i].Length - trimmed.Length)];
            lines[i] = indent + "Scripts=" + value;
            return string.Join(eol, lines);
        }
        lines.Insert(0, "Scripts=" + value);
        return string.Join(eol, lines);
    }
}
