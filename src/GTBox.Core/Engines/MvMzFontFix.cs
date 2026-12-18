using System.Text;
using System.Text.Json;
using GTBox.Core.Fonts;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.Core.Engines;

public sealed class FontFixOptions
{
    /// <summary>要替换成的字体文件（ttf / otf / woff / woff2）。为空表示只做字号调整。</summary>
    public string? FontFilePath { get; set; }
    public string FontFamily { get; set; } = "GTBoxFont";
    /// <summary>固定字号；为空表示沿用游戏原字号。</summary>
    public int? FontSize { get; set; }
    /// <summary>字号缩放（1.0 = 不变）。</summary>
    public double Scale { get; set; } = 1.0;
}

public sealed class FontFileInfo
{
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public long Size { get; set; }
    public string Kind { get; set; } = "";     // ttf / otf / woff / woff2
    public bool? HasCjk { get; set; }          // null = 无法判断
    public int MissingCount { get; set; }
    public List<char> MissingChars { get; set; } = new();
    public string Family { get; set; } = "";
    public string SizeText => Size < 1024 * 1024 ? $"{Size / 1024.0:F0} KB" : $"{Size / 1024.0 / 1024.0:F1} MB";
}

public sealed class FontCoverageResult
{
    public List<FontFileInfo> Fonts { get; } = new();
    public List<char> Missing { get; } = new();
    public bool Unknown { get; set; }
    public string Summary { get; set; } = "";
    public bool NeedsFix => Missing.Count > 0 || (Fonts.Count > 0 && Fonts.All(f => f.HasCjk == false));
}

/// <summary>
/// MV/MZ 字体修复：放一个只读插件改字体族与字号，不改 data、不改 gamefont.css，卸载即还原。
/// </summary>
public static class MvMzFontFix
{
    public const string PluginName = "GTBoxFontFix";
    public const string FontBaseName = "gtbox-font";

    private const string Sample = "爱丽丝勇者魔王装备金币经验值等级存档读取设置";

    private static bool IsMv(GameEntry g) => g.EngineId.Equals("mv", StringComparison.OrdinalIgnoreCase);

    public static string FontsDir(GameEntry g)
        => IsMv(g) ? Path.Combine(g.RootDir, "www", "fonts") : Path.Combine(g.RootDir, "fonts");

    private static string JsDir(GameEntry g)
        => IsMv(g) ? Path.Combine(g.RootDir, "www", "js") : Path.Combine(g.RootDir, "js");

    private static string RootDir(GameEntry g) => IsMv(g) ? Path.Combine(g.RootDir, "www") : g.RootDir;

    public static string PluginPath(GameEntry g) => Path.Combine(JsDir(g), "plugins", PluginName + ".js");

    public static string PluginsIndexPath(GameEntry g) => Path.Combine(JsDir(g), "plugins.js");

    public static bool IsInstalled(GameEntry g) => File.Exists(PluginPath(g));

    // ───────────────────────── 检测 ─────────────────────────

    public static List<FontFileInfo> ListFonts(GameEntry g)
    {
        var list = new List<FontFileInfo>();
        var dir = FontsDir(g);
        if (!Directory.Exists(dir)) return list;
        foreach (var file in Directory.EnumerateFiles(dir).OrderBy(f => f))
        {
            var ext = Path.GetExtension(file).ToLowerInvariant();
            if (ext is not (".ttf" or ".otf" or ".woff" or ".woff2")) continue;
            var info = new FontFileInfo
            {
                Name = Path.GetFileName(file),
                Path = file,
                Size = new FileInfo(file).Length,
                Kind = ext.TrimStart('.')
            };
            if (ext is ".ttf" or ".otf")
            {
                var font = TrueTypeFont.Load(file);
                if (font != null)
                {
                    info.Family = font.FamilyHint;
                    var sample = Sample.Where(c => c > 0x2E80).Distinct().Take(24).ToArray();
                    var missing = sample.Count(c => font.HasGlyph(c) == false);
                    info.HasCjk = missing == 0 ? true : null;
                    if (missing > 0) info.HasCjk = false;
                }
            }
            list.Add(info);
        }
        return list;
    }

    /// <summary>
    /// 判定口径：
    /// · 装了修复 → 只看 gtbox-font，它缺字才算有问题；
    /// · 没装 → 只要游戏自带字体里**有一个**能覆盖中文，就不算阻塞（游戏可能按语言切换字体），只提示"若出现方块可强制指定"。
    /// </summary>
    public static FontCoverageResult Check(GameEntry g, string? extraSample = null)
    {
        var result = new FontCoverageResult();
        result.Fonts.AddRange(ListFonts(g));
        if (result.Fonts.Count == 0)
        {
            result.Unknown = true;
            result.Summary = "没有在 fonts/ 里找到字体文件：游戏用的是系统字体，中文一般能正常显示；如果出现方块，用「字体修复」指定一个中文字体即可。";
            return result;
        }

        var sampleText = Sample + (extraSample ?? "");
        var chars = sampleText.Where(c => c > 0x2E80).Distinct().Take(64).ToList();
        var installed = IsInstalled(g);
        var candidates = installed
            ? result.Fonts.Where(x => x.Name.StartsWith(FontBaseName + ".", StringComparison.OrdinalIgnoreCase)).ToList()
            : result.Fonts.Where(x => !x.Name.StartsWith(FontBaseName + ".", StringComparison.OrdinalIgnoreCase)).ToList();
        if (candidates.Count == 0) candidates = result.Fonts;

        var checkedFonts = new List<FontFileInfo>();
        foreach (var f in candidates.Where(x => x.Kind is "ttf" or "otf"))
        {
            var font = TrueTypeFont.Load(f.Path);
            if (font is null) continue;
            var missing = chars.Where(c => font.HasGlyph(c) == false).ToList();
            f.MissingChars = missing;
            f.MissingCount = missing.Count;
            f.HasCjk = missing.Count == 0;
            checkedFonts.Add(f);
        }

        if (checkedFonts.Count == 0)
        {
            result.Unknown = true;
            result.Summary = "游戏字体是 woff/woff2（压缩格式），无法直接检查字形覆盖。若游戏里中文显示为方块，请用「字体修复」换字体。";
            return result;
        }

        var capable = checkedFonts.Where(f => f.MissingCount == 0).ToList();
        var worst = checkedFonts.OrderBy(f => f.MissingCount).First();

        if (installed)
        {
            if (capable.Count > 0)
            {
                result.Summary = $"修复字体可用：{capable[0].Name}（{capable[0].Family}）覆盖了常用汉字。";
                return result;
            }
            result.Missing.AddRange(worst.MissingChars);
            result.Summary = $"修复字体缺字：{new string(worst.MissingChars.Take(10).ToArray())} 等 {worst.MissingCount} 个字没有字形，游戏里会显示成方块。请换一个含中文的字体重新修复。";
            return result;
        }

        if (capable.Count > 0)
        {
            var names = string.Join("、", capable.Take(3).Select(f => f.Name));
            result.Summary = $"游戏自带字体里有中文字体（{names}），通常够用；如果游戏里仍出现方块，用「字体修复」强制指定它即可。";
            return result;
        }

        result.Missing.AddRange(worst.MissingChars);
        result.Summary = $"字体缺字：{new string(worst.MissingChars.Take(10).ToArray())} 等 {worst.MissingCount} 个字在游戏自带字体里没有字形，翻译后会显示成方块（豆腐块）。建议做字体修复。";
        return result;
    }

    // ───────────────────────── 安装 / 卸载 ─────────────────────────

    public static (bool ok, string message) Install(GameEntry g, FontFixOptions options)
    {
        try
        {
            var pluginsIndex = PluginsIndexPath(g);
            if (!File.Exists(pluginsIndex))
                return (false, "找不到 js/plugins.js，这个目录可能不是 MV/MZ 游戏。");

            string fontRel = "";
            string? fontTarget = null;
            var fontsDir = FontsDir(g);
            if (!string.IsNullOrWhiteSpace(options.FontFilePath))
            {
                if (!File.Exists(options.FontFilePath)) return (false, "字体文件不存在：" + options.FontFilePath);
                var ext = Path.GetExtension(options.FontFilePath).ToLowerInvariant();
                if (ext is not (".ttf" or ".otf" or ".woff" or ".woff2"))
                    return (false, "只支持 ttf / otf / woff / woff2：" + ext);

                fontTarget = Path.Combine(fontsDir, FontBaseName + ext);
                fontRel = "fonts/" + FontBaseName + ext;
            }

            // 先备份要动到的现有文件：备份失败就中止，不能先删旧字体、先写插件再发现备份不了
            var toBackup = new List<string> { Path.GetRelativePath(g.RootDir, pluginsIndex).Replace('\\', '/') };
            if (fontTarget is not null && Directory.Exists(fontsDir))
                foreach (var old in Directory.EnumerateFiles(fontsDir, FontBaseName + ".*"))
                    toBackup.Add(Path.GetRelativePath(g.RootDir, old).Replace('\\', '/'));
            var backup = new BackupService().Create(g, toBackup, "patch", "安装字体修复前备份");
            Log.Info($"安装字体修复前已备份 {backup.Id}（{backup.Files.Count} 个文件）");

            if (fontTarget is not null)
            {
                Directory.CreateDirectory(fontsDir);
                foreach (var old in Directory.EnumerateFiles(fontsDir, FontBaseName + ".*"))
                {
                    try { File.Delete(old); } catch { }
                }
                File.Copy(options.FontFilePath!, fontTarget, true);
            }

            var pluginDir = Path.Combine(JsDir(g), "plugins");
            Directory.CreateDirectory(pluginDir);
            EncodingHelper.WriteText(PluginPath(g), BuildPlugin(fontRel, options), new UTF8Encoding(false));

            var js = File.ReadAllText(pluginsIndex);
            if (!js.Contains(PluginName, StringComparison.Ordinal))
            {
                File.SetAttributes(pluginsIndex, File.GetAttributes(pluginsIndex) & ~FileAttributes.ReadOnly);
                js += Environment.NewLine +
                      "// GTBox font fix" + Environment.NewLine +
                      "if (typeof $plugins !== 'undefined') { $plugins.push({name:'" + PluginName + "',status:true,description:'GTBox 字体修复',parameters:{}}); }" +
                      Environment.NewLine;
                EncodingHelper.WriteText(pluginsIndex, js, new UTF8Encoding(false));
            }

            var parts = new List<string> { "已安装字体修复" };
            if (fontRel.Length > 0) parts.Add("字体：" + Path.GetFileName(fontRel));
            if (options.FontSize.HasValue && options.FontSize.Value > 0) parts.Add($"字号：{options.FontSize}");
            if (Math.Abs(options.Scale - 1.0) > 0.001) parts.Add($"缩放：{options.Scale:P0}");
            parts.Add("启动游戏生效；点「还原字体」可完全恢复");
            Log.Info(string.Join("，", parts));
            return (true, string.Join("，", parts));
        }
        catch (Exception ex)
        {
            Log.Error("安装字体修复失败：" + ex);
            return (false, "安装失败：" + ex.Message);
        }
    }

    public static (bool ok, string message) Uninstall(GameEntry g)
    {
        try
        {
            var plugin = PluginPath(g);
            if (File.Exists(plugin))
            {
                File.SetAttributes(plugin, File.GetAttributes(plugin) & ~FileAttributes.ReadOnly);
                File.Delete(plugin);
            }
            var fontsDir = FontsDir(g);
            foreach (var old in Directory.EnumerateFiles(fontsDir, FontBaseName + ".*"))
            {
                try { File.Delete(old); } catch { }
            }
            var index = PluginsIndexPath(g);
            if (File.Exists(index))
            {
                var lines = File.ReadAllLines(index)
                    .Where(l => !l.Contains(PluginName, StringComparison.Ordinal))
                    .ToArray();
                File.SetAttributes(index, File.GetAttributes(index) & ~FileAttributes.ReadOnly);
                File.WriteAllLines(index, lines, new UTF8Encoding(false));
            }
            return (true, "已还原字体设置（插件与字体文件已删除）");
        }
        catch (Exception ex)
        {
            return (false, "还原失败：" + ex.Message);
        }
    }

    private static string BuildPlugin(string fontRel, FontFixOptions o)
    {
        var hasFont = fontRel.Length > 0;
        var hasSize = o.FontSize.HasValue && o.FontSize.Value > 0;
        var sizeJs = hasSize
            ? $"return {o.FontSize};"
            : Math.Abs(o.Scale - 1.0) > 0.001
                ? $"return Math.max(8, Math.round(origSize.call(this) * {o.Scale.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}));"
                : "";

        var sb = new StringBuilder();
        sb.AppendLine("/*:");
        sb.AppendLine(" * @plugindesc GTBox 字体修复（字体族 / 字号）");
        sb.AppendLine(" * @author GTBox");
        sb.AppendLine(" */");
        sb.AppendLine("(function () {");
        sb.AppendLine("    'use strict';");
        if (hasFont)
        {
            sb.AppendLine($"    var fontFile = '{fontRel}';");
            sb.AppendLine($"    var family = '{o.FontFamily}';");
            sb.AppendLine("    try {");
            sb.AppendLine("        var style = document.createElement('style');");
            sb.AppendLine("        style.id = 'gtbox-font-fix';");
            sb.AppendLine("        style.textContent = '@font-face{font-family:\"' + family + '\";src:url(\"' + fontFile + '\");font-display:swap;}';");
            sb.AppendLine("        (document.head || document.documentElement).appendChild(style);");
            sb.AppendLine("    } catch (e) { console.warn('GTBox font css failed', e); }");
            sb.AppendLine("    if (typeof Window_Base !== 'undefined') {");
            sb.AppendLine("        Window_Base.prototype.standardFontFace = function () { return family; };");
            sb.AppendLine("    }");
        }
        if (sizeJs.Length > 0)
        {
            sb.AppendLine("    if (typeof Window_Base !== 'undefined') {");
            sb.AppendLine("        var origSize = Window_Base.prototype.standardFontSize;");
            sb.AppendLine("        Window_Base.prototype.standardFontSize = function () { " + sizeJs + " };");
            sb.AppendLine("    }");
        }
        sb.AppendLine("})();");
        return sb.ToString();
    }
}
