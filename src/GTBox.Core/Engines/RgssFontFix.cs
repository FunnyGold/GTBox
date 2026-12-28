using System.Text;
using System.Text.Json;
using GTBox.Core.Models;
using GTBox.Core.Saves;
using GTBox.Core.Storage;

namespace GTBox.Core.Engines;

/// <summary>
/// G7 RGSS（XP/VX/VX Ace）字体修复：不改原脚本/原脚本条目，生成 Data\Scripts.gtboxfont.*（在 Main 前插入 GTBoxFontFix），
/// 并让 Game.ini 的 Scripts 指向它；散装脚本直接写新文件，Game.rgss* 加密包则新增条目（原条目字节不变）。
/// Ruby 脚本在启动时把系统 CJK/Emoji 字体追加到 Font.default_name（保留原默认字体在前）。
/// 已安装 RgssCheats 时拒绝并说明（二者都改 Scripts 指向）。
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
    private static string ArchivePath(GameEntry g) => Path.Combine(g.RootDir, ArchiveNameFor(g));
    public static string ScriptsOut(GameEntry g) => Path.Combine(DataDir(g), ScriptsOutNameFor(g));
    private static string MarkerDir(GameEntry g) => Path.Combine(AppPaths.DataDir, "fonts", "rgss", g.Id);
    private static string MarkerPath(GameEntry g) => Path.Combine(MarkerDir(g), "install.json");
    public static string DiagnosticLogPath(GameEntry g) => Path.Combine(AppPaths.DataDir, "logs", "rgss-font-fix-" + g.Id + ".log");

    /// <summary>
    /// 生成插入 Main 前的 Ruby 脚本；diagnosticLogPath 非空时把实际 Font.default_name 追加到该日志（失败被吞，不影响游戏）。
    /// </summary>
    public static string BuildRubyScript(string? diagnosticLogPath = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# GTBox RGSS font fallback (G7)");
        sb.AppendLine("# 在 Main 之前运行；只追加 Font.default_name fallback，不覆盖原默认字体；异常时保持游戏原行为。");
        sb.AppendLine("begin");
        sb.AppendLine("  if defined?(Font) && Font.respond_to?(:default_name) && Font.respond_to?(:default_name=)");
        sb.AppendLine("    _gtbox_orig = Font.default_name");
        sb.AppendLine("    _gtbox_orig = [_gtbox_orig] unless _gtbox_orig.is_a?(Array)");
        sb.AppendLine("    _gtbox_fb = [\"Microsoft YaHei\", \"Noto Sans SC\", \"SimHei\", \"SimSun\", \"Segoe UI Emoji\"]");
        sb.AppendLine("    Font.default_name = (_gtbox_orig + _gtbox_fb).uniq");
        if (!string.IsNullOrWhiteSpace(diagnosticLogPath))
        {
            var p = diagnosticLogPath!.Replace('\\', '/').Replace("\"", "\\\"");
            sb.AppendLine("    begin");
            sb.AppendLine("      _gtbox_cur = Font.default_name");
            sb.AppendLine("      _gtbox_cur = _gtbox_cur.join(\",\") if _gtbox_cur.respond_to?(:join)");
            sb.AppendLine("      File.open(\"" + p + "\", \"a\") { |f| f.puts(\"font_default_name=\" + _gtbox_cur.to_s) }");
            sb.AppendLine("    rescue Exception");
            sb.AppendLine("    end");
        }
        sb.AppendLine("  end");
        sb.AppendLine("rescue Exception");
        sb.AppendLine("end");
        return sb.ToString();
    }

    private sealed class RgssFontMarker
    {
        public string GameId { get; set; } = "";
        public string PreviousScripts { get; set; } = "";
        public string ScriptsOut { get; set; } = "";
        public string ArchivePath { get; set; } = "";
        public string ArchiveEntry { get; set; } = "";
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
            if (!File.Exists(MarkerPath(g)) || !File.Exists(IniPath(g))) return false;
            var current = ReadScriptsValue(File.ReadAllBytes(IniPath(g)));
            if (current is null || !current.Contains(ScriptsOutNameFor(g), StringComparison.OrdinalIgnoreCase)) return false;
            var marker = TryReadMarker(g);
            if (marker is null) return false;
            if (!string.IsNullOrEmpty(marker.ArchiveEntry))
            {
                if (string.IsNullOrEmpty(marker.ArchivePath) || !File.Exists(marker.ArchivePath)) return false;
                return RgssArchive.Read(marker.ArchivePath).Find(marker.ArchiveEntry) is not null;
            }
            return File.Exists(ScriptsOut(g));
        }
        catch { return false; }
    }

    /// <summary>当前指向的作弊脚本（松散/加密包）是否已内置 GTBoxFontFix（新版 RgssCheats 自带）。</summary>
    private static bool CheatScriptHasFontFallback(GameEntry g)
    {
        try
        {
            var current = ReadScriptsValue(File.ReadAllBytes(IniPath(g)));
            if (string.IsNullOrWhiteSpace(current)) return false;
            byte[] raw;
            if (File.Exists(ArchivePath(g)))
            {
                var ar = RgssArchive.Read(ArchivePath(g));
                var entry = ar.Find(current) ?? ar.Find("Data\\" + Path.GetFileName(current));
                if (entry is null) return false;
                raw = entry.Data;
            }
            else
            {
                var p = Path.Combine(g.RootDir, current.Replace('/', '\\'));
                if (!File.Exists(p)) return false;
                raw = File.ReadAllBytes(p);
            }
            foreach (var (_, _, code) in RgssScripts.ReadAll(raw))
            {
                var text = Encoding.UTF8.GetString(code);
                if (text.Contains("Font.default_name", StringComparison.Ordinal) &&
                    text.Contains("_gtbox_fb", StringComparison.Ordinal) &&
                    text.Contains("Microsoft YaHei", StringComparison.Ordinal)) return true;
            }
            return false;
        }
        catch { return false; }
    }

    /// <summary>只读状态：Scripts 指向、是否加密包、有效脚本段数、当前是否已安装字体修复。</summary>
    public static (bool installed, string scriptsValue, int sections, bool archive, string message) Status(GameEntry g)
    {
        if (!Supports(g)) return (false, "", 0, false, "只支持 RPG Maker XP/VX/VX Ace。");
        if (!File.Exists(IniPath(g))) return (false, "", 0, false, "找不到 Game.ini。");
        var scripts = ReadScriptsValue(File.ReadAllBytes(IniPath(g))) ?? ("Data\\" + ScriptsFileName(g));
        var archive = File.Exists(ArchivePath(g));
        var installed = IsInstalled(g);
        var sections = 0;
        try
        {
            if (archive)
            {
                var ar = RgssArchive.Read(ArchivePath(g));
                var marker = TryReadMarker(g);
                var entry = !string.IsNullOrEmpty(marker?.ArchiveEntry) ? ar.Find(marker!.ArchiveEntry) : null;
                entry ??= ar.Entries.FirstOrDefault(e => e.Name.EndsWith(ScriptsFileName(g), StringComparison.OrdinalIgnoreCase));
                if (entry is not null) sections = RgssScripts.Parse(entry.Data).Count;
            }
            else
            {
                var p = Path.Combine(g.RootDir, scripts.Replace('/', '\\'));
                if (File.Exists(p)) sections = RgssScripts.Parse(File.ReadAllBytes(p)).Count;
            }
        }
        catch { }
        var cheatsWithFallback = !installed && RgssCheats.IsInstalled(g) && CheatScriptHasFontFallback(g);
        var msg = cheatsWithFallback
            ? "当前：RGSS 作弊脚本已内置 Font.default_name fallback（无需单独安装字体修复）"
            : archive
            ? (installed ? "当前：已安装 RGSS 字体修复（加密包内新增条目，原脚本条目未改）" : "检测到 " + ArchiveNameFor(g) + " 加密包：可新增 Scripts.gtboxfont 条目（原条目不变）")
            : (installed ? "当前：已安装 RGSS 字体修复" : "当前：未安装 RGSS 字体修复");
        return (installed, scripts, sections, archive, msg);
    }

    public static (bool ok, string message) Install(GameEntry g)
    {
        try
        {
            if (!Supports(g)) return (false, "只支持 RPG Maker XP/VX/VX Ace。");
            if (!File.Exists(IniPath(g))) return (false, "找不到 Game.ini。");
            if (IsInstalled(g)) return (true, "RGSS 字体修复已安装（如需更新请先卸载）。");
            if (RgssCheats.IsInstalled(g))
            {
                if (CheatScriptHasFontFallback(g))
                    return (true, "RGSS 作弊脚本已内置 Font.default_name fallback，无需单独安装字体修复。");
                return (false, "检测到旧版 RGSS 作弊脚本未内置字体 fallback：请先卸载/重装 RGSS 作弊脚本（新版已内置），或卸载后安装独立字体修复。");
            }

            var iniBytes = File.ReadAllBytes(IniPath(g));
            var current = ReadScriptsValue(iniBytes);
            if (current is not null && current.EndsWith(ScriptsOutNameFor(g), StringComparison.OrdinalIgnoreCase))
                return (false, "Game.ini 已指向 " + ScriptsOutNameFor(g) + " 但缺少安装标记；请先 --uninstall 或恢复备份后再安装。");
            if (File.Exists(ArchivePath(g)))
                return InstallArchive(g, iniBytes, current);
            return InstallLoose(g, iniBytes, current);
        }
        catch (Exception ex)
        {
            Log.Error("RGSS 字体修复安装失败：" + ex);
            return (false, "安装失败：" + ex.Message);
        }
    }

    private static (bool ok, string message) InstallLoose(GameEntry g, byte[] iniBytes, string? current)
    {
        var originalPath = current is null
            ? Path.Combine(DataDir(g), ScriptsFileName(g))
            : Path.Combine(g.RootDir, current.Replace('/', '\\'));
        if (!File.Exists(originalPath))
            return (false, "找不到 " + originalPath + "（Data 可能被加密或改名）。");

        var raw = File.ReadAllBytes(originalPath);
        var sections = RgssScripts.Parse(raw);
        var maxId = sections.Count == 0 ? 0 : sections.Max(s => s.Id);
        var appended = RgssScripts.InsertBeforeMain(raw, maxId + 1, ScriptName, BuildRubyScript(DiagnosticLogPath(g)), Legacy(g));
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
            EncodingHelper.WriteBytes(IniPath(g), SetScriptsValue(iniBytes, "Data\\" + ScriptsOutNameFor(g)));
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

    private static (bool ok, string message) InstallArchive(GameEntry g, byte[] iniBytes, string? current)
    {
        var archivePath = ArchivePath(g);
        var originalArchive = File.ReadAllBytes(archivePath);
        var archive = RgssArchive.Read(archivePath);
        var scriptsEntry = archive.Entries.FirstOrDefault(e =>
            e.Name.EndsWith(ScriptsFileName(g), StringComparison.OrdinalIgnoreCase));
        if (scriptsEntry is null) return (false, "加密包里找不到 " + ScriptsFileName(g) + "。");
        var sections = RgssScripts.Parse(scriptsEntry.Data);
        var maxId = sections.Count == 0 ? 0 : sections.Max(s => s.Id);
        var modified = RgssScripts.InsertBeforeMain(scriptsEntry.Data, maxId + 1, ScriptName, BuildRubyScript(DiagnosticLogPath(g)), Legacy(g));
        var checkModified = RgssScripts.Parse(modified);
        if (checkModified.Count != sections.Count + 1 || !checkModified.Any(s => s.Name == ScriptName))
            return (false, "生成的脚本条目校验失败，已中止（游戏文件未改动）。");

        var dir = Path.GetDirectoryName(scriptsEntry.Name) ?? "Data";
        var entryName = Path.Combine(dir, ScriptsOutNameFor(g)).Replace('/', '\\');
        var originalScripts = (byte[])scriptsEntry.Data.Clone();
        archive.Entries.RemoveAll(e => e.Name.Equals(entryName, StringComparison.OrdinalIgnoreCase));
        archive.Entries.Add(new RgssArchiveEntry { Name = entryName, Data = modified, DataKey = RgssArchive.DefaultDataKey });
        var built = archive.Build();
        var check = RgssArchive.ReadBytes(built);
        var recheck = check.Find(scriptsEntry.Name);
        if (check.Find(entryName) is null || recheck is null || !recheck.Data.AsSpan().SequenceEqual(originalScripts))
            return (false, "生成的加密包校验失败，已中止（游戏文件未改动）。");

        Directory.CreateDirectory(MarkerDir(g));
        var marker = new RgssFontMarker
        {
            GameId = g.Id,
            PreviousScripts = current ?? ("Data\\" + ScriptsFileName(g)),
            ArchivePath = archivePath,
            ArchiveEntry = entryName,
            InstalledAt = DateTimeOffset.Now.ToUnixTimeMilliseconds()
        };
        try
        {
            EncodingHelper.WriteText(MarkerPath(g), JsonSerializer.Serialize(marker, new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            EncodingHelper.WriteBytes(archivePath, built);
            EncodingHelper.WriteBytes(IniPath(g), SetScriptsValue(iniBytes, entryName));
        }
        catch
        {
            try { File.WriteAllBytes(archivePath, originalArchive); } catch { }
            try { if (File.Exists(MarkerPath(g))) File.Delete(MarkerPath(g)); } catch { }
            throw;
        }
        var msg = $"已安装 RGSS 字体修复（加密包 v{archive.Version}）：{entryName}（原脚本条目未改；需重启游戏）";
        Log.Info(msg + " → " + archivePath);
        return (true, msg);
    }

    public static (bool ok, string message) Uninstall(GameEntry g)
    {
        try
        {
            if (!Supports(g)) return (false, "只支持 RPG Maker XP/VX/VX Ace。");
            var marker = TryReadMarker(g);
            var notes = new List<string>();
            var failed = false;
            if (!string.IsNullOrEmpty(marker?.ArchiveEntry) && !string.IsNullOrEmpty(marker!.ArchivePath) && File.Exists(marker.ArchivePath))
            {
                try
                {
                    var archive = RgssArchive.Read(marker.ArchivePath);
                    var removed = archive.Entries.RemoveAll(e => e.Name.Equals(marker.ArchiveEntry, StringComparison.OrdinalIgnoreCase));
                    if (removed > 0)
                    {
                        EncodingHelper.WriteBytes(marker.ArchivePath, archive.Build());
                        notes.Add("已从加密包移除 " + marker.ArchiveEntry);
                    }
                }
                catch (Exception ex) { failed = true; notes.Add("加密包处理失败：" + ex.Message); }
            }
            if (File.Exists(IniPath(g)))
            {
                var iniBytes = File.ReadAllBytes(IniPath(g));
                var currentScripts = ReadScriptsValue(iniBytes);
                if (currentScripts is not null && currentScripts.Contains(ScriptsOutNameFor(g), StringComparison.OrdinalIgnoreCase))
                {
                    var target = marker?.PreviousScripts;
                    if (string.IsNullOrWhiteSpace(target) || target.Contains(ScriptsOutNameFor(g), StringComparison.OrdinalIgnoreCase))
                        target = "Data\\" + ScriptsFileName(g);
                    EncodingHelper.WriteBytes(IniPath(g), SetScriptsValue(iniBytes, target));
                    notes.Add("Game.ini Scripts 已还原为 " + target);
                }
            }
            if (File.Exists(ScriptsOut(g))) { File.Delete(ScriptsOut(g)); notes.Add("已删除 " + ScriptsOutNameFor(g)); }
            if (!failed && Directory.Exists(MarkerDir(g))) { try { Directory.Delete(MarkerDir(g), true); } catch { } }
            if (failed)
            {
                notes.Add("有失败项，安装标记保留，可再执行一次 --uninstall 重试");
                return (false, string.Join("；", notes));
            }
            if (notes.Count == 0) return (true, "未安装 RGSS 字体修复，没有可还原的文件");
            return (true, string.Join("；", notes));
        }
        catch (Exception ex)
        {
            Log.Error("RGSS 字体修复卸载失败：" + ex);
            return (false, "卸载失败：" + ex.Message);
        }
    }

    private static bool AsciiEquals(byte[] raw, int offset, string ascii)
    {
        if (offset < 0 || offset + ascii.Length > raw.Length) return false;
        for (var i = 0; i < ascii.Length; i++)
        {
            var b = raw[offset + i];
            var a = (byte)ascii[i];
            if (b >= 'A' && b <= 'Z') b = (byte)(b + 32);
            if (a >= 'A' && a <= 'Z') a = (byte)(a + 32);
            if (b != a) return false;
        }
        return true;
    }

    private static bool HasUtf8Bom(byte[] raw) =>
        raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF;

    /// <summary>按字节查找 Scripts= 行（只认行首空白后的 ASCII Scripts=；不解码/不改其它字节）。</summary>
    private static string? ReadScriptsValue(byte[] raw)
    {
        var start = 0;
        while (start < raw.Length)
        {
            var lineEnd = Array.IndexOf(raw, (byte)'\n', start);
            if (lineEnd < 0) lineEnd = raw.Length;
            var contentEnd = lineEnd > start && raw[lineEnd - 1] == (byte)'\r' ? lineEnd - 1 : lineEnd;
            var scanStart = (start == 0 && HasUtf8Bom(raw)) ? 3 : start;
            var p = scanStart;
            while (p < contentEnd && (raw[p] == (byte)' ' || raw[p] == (byte)'\t')) p++;
            if (p + 8 <= contentEnd && AsciiEquals(raw, p, "Scripts="))
            {
                var valueStart = p + 8;
                while (valueStart < contentEnd && (raw[valueStart] == (byte)' ' || raw[valueStart] == (byte)'\t')) valueStart++;
                var valueEnd = contentEnd;
                while (valueEnd > valueStart && (raw[valueEnd - 1] == (byte)' ' || raw[valueEnd - 1] == (byte)'\t')) valueEnd--;
                return Encoding.UTF8.GetString(raw, valueStart, valueEnd - valueStart);
            }
            if (lineEnd == raw.Length) break;
            start = lineEnd + 1;
        }
        return null;
    }

    /// <summary>只替换 Scripts= 行的值字节：保留 BOM、编码字节、其它行与换行风格；缺失时在 BOM 后插入一行。</summary>
    private static byte[] SetScriptsValue(byte[] raw, string value)
    {
        var valueBytes = Encoding.ASCII.GetBytes(value);
        var hasCrLf = false;
        for (var i = 0; i + 1 < raw.Length; i++)
            if (raw[i] == (byte)'\r' && raw[i + 1] == (byte)'\n') { hasCrLf = true; break; }
        var eol = hasCrLf ? new byte[] { 13, 10 } : new byte[] { 10 };
        var start = 0;
        while (start < raw.Length)
        {
            var lineEnd = Array.IndexOf(raw, (byte)'\n', start);
            if (lineEnd < 0) lineEnd = raw.Length;
            var contentEnd = lineEnd > start && raw[lineEnd - 1] == (byte)'\r' ? lineEnd - 1 : lineEnd;
            var scanStart = (start == 0 && HasUtf8Bom(raw)) ? 3 : start;
            var p = scanStart;
            while (p < contentEnd && (raw[p] == (byte)' ' || raw[p] == (byte)'\t')) p++;
            if (p + 8 <= contentEnd && AsciiEquals(raw, p, "Scripts="))
            {
                using var ms = new MemoryStream(raw.Length + valueBytes.Length + 16);
                ms.Write(raw, 0, start);
                ms.Write(raw, start, p - start); // 保留缩进/BOM
                ms.Write(Encoding.ASCII.GetBytes("Scripts="));
                ms.Write(valueBytes);
                ms.Write(raw, contentEnd, raw.Length - contentEnd);
                return ms.ToArray();
            }
            if (lineEnd == raw.Length) break;
            start = lineEnd + 1;
        }
        var insertAt = HasUtf8Bom(raw) ? 3 : 0;
        using (var ms = new MemoryStream(raw.Length + valueBytes.Length + 16))
        {
            ms.Write(raw, 0, insertAt);
            ms.Write(Encoding.ASCII.GetBytes("Scripts="));
            ms.Write(valueBytes);
            ms.Write(eol);
            ms.Write(raw, insertAt, raw.Length - insertAt);
            return ms.ToArray();
        }
    }
}
