using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using GTBox.Core.Models;

namespace GTBox.Core.Engines;

/// <summary>
/// G2.3/G7 Godot 4 外部脚本启动桥（审计验证 Round177）：不改游戏 PCK/EXE，用
/// <c>exe --script &lt;绝对路径.gd&gt;</c> 注入一个 SceneTree 脚本。Godot 仍先加载游戏 autoload，
/// 脚本在 _process 中手动 <c>change_scene_to_file</c> 加载 <c>application/run/main_scene</c>，
/// 并在最上层 CanvasLayer 叠加带 CJK/ExtB/emoji fallback 链的标签（G7 运行时字体验证/后续桥底座）。
/// 仅 Godot 4 语法（实测 4.4.1）；脚本只写 GTBox data\godot-script\&lt;id&gt;\，不写游戏目录。
/// </summary>
public static class GodotScriptBridge
{
    public const string DirName = "godot-script";
    public const string LogFileName = "gtbox_runtime.log";
    public const string DefaultOverlayText = "GTBox运行中：中文𠮷𠀀𪚥😀🎮✔★";

    public static string ScriptPath(GameEntry game) => Path.Combine(AppPaths.DataDir, DirName, game.Id, "gtbox_boot.gd");

    public static string LaunchArguments(string scriptPath) => "--script \"" + scriptPath.Replace("\"", "\\\"") + "\"";

    public static string BuildBootScript(string overlayText, bool overlay = true, string? mainSceneOverride = null)
    {
        var template = """
extends SceneTree
var _log
var _frames = 0
var _scene_loaded = false
var _reported = false
var _overlay_added = false

func _log_line(text):
    if _log != null:
        _log.store_line(text)
        _log.flush()

func _build_font():
    var cjk = SystemFont.new()
    cjk.font_names = PackedStringArray(["Microsoft YaHei", "SimHei", "Noto Sans CJK SC", "Source Han Sans CN"])
    cjk.allow_system_fallback = false
    var fbs: Array[Font] = []
    var emoji = FontFile.new()
    if emoji.load_dynamic_font("C:/Windows/Fonts/seguiemj.ttf") == OK:
        emoji.allow_system_fallback = false
        fbs.append(emoji)
    var extb = FontFile.new()
    if extb.load_dynamic_font("C:/Windows/Fonts/simsunb.ttf") == OK:
        extb.allow_system_fallback = false
        fbs.append(extb)
    cjk.fallbacks = fbs
    _log_line("font built fallbacks=" + str(fbs.size()))
    return cjk

func _add_overlay():
    var cjk = _build_font()
    var layer = CanvasLayer.new()
    layer.layer = 200
    var panel = ColorRect.new()
    panel.color = Color(0.02, 0.02, 0.06, 0.92)
    panel.position = Vector2(0, 0)
    panel.size = Vector2(1600, 74)
    layer.add_child(panel)
    var label = Label.new()
    label.text = "__OVERLAY_TEXT__"
    label.add_theme_font_override("font", cjk)
    label.add_theme_font_size_override("font_size", 20)
    label.add_theme_color_override("font_color", Color(1, 1, 0, 1))
    label.position = Vector2(16, 20)
    label.size = Vector2(1560, 40)
    label.clip_text = true
    layer.add_child(label)
    root.add_child(layer)
    _overlay_added = true
    _log_line("overlay_added text_len=" + str(label.text.length()))

func _initialize():
    _log = FileAccess.open("user://gtbox_runtime.log", FileAccess.WRITE)
    _log_line("initialize")
    __OVERLAY_CALL__

func _process(_delta):
    _frames += 1
    if not _scene_loaded and _frames >= 2:
        _scene_loaded = true
        var main_scene = "__MAIN_SCENE_OVERRIDE__"
        if main_scene == "":
            main_scene = str(ProjectSettings.get_setting("application/run/main_scene"))
        if main_scene != "":
            var e = change_scene_to_file(main_scene)
            _log_line("change_scene_to_file " + main_scene + " => " + str(e))
        else:
            _log_line("main_scene_empty")
    if not _reported and _frames >= 90:
        _reported = true
        _log_line("frames=" + str(_frames) + " current_scene=" + str(current_scene))
    return false
""";
        return template
            .Replace("__OVERLAY_TEXT__", EscapeGd(overlayText))
            .Replace("__MAIN_SCENE_OVERRIDE__", EscapeGd(mainSceneOverride ?? ""))
            .Replace("__OVERLAY_CALL__", overlay ? "_add_overlay()" : "pass");
    }

    public static (bool ok, string message) Generate(GameEntry game, string overlayText, bool overlay = true, string? mainSceneOverride = null)
    {
        try
        {
            var path = ScriptPath(game);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, BuildBootScript(overlayText, overlay, mainSceneOverride), new UTF8Encoding(false));
            return (true, "已生成外部启动脚本（不写游戏目录、不改 PCK/EXE）：" + path);
        }
        catch (Exception ex) { return (false, "生成外部脚本失败：" + ex.Message); }
    }

    public static (bool ok, string message) Launch(GameEntry game)
    {
        var path = ScriptPath(game);
        if (!File.Exists(path)) return (false, "还没生成外部脚本，先 --generate。");
        try
        {
            // 必须 bInheritHandles=false：Process.Start 即使重定向也会继承调用方 stdout 管道写端，
            // 导致捕获 CLI 输出的脚本/API 一直等 EOF；UseShellExecute=true 又会触发带 MOTW exe 的
            // Windows 安全警告。所以用 CreateProcessW 不继承句柄启动 GUI 游戏。
            var cmd = new StringBuilder($"\"{game.ExePath}\" --script \"{path}\"");
            var si = new STARTUPINFOW { cb = Marshal.SizeOf<STARTUPINFOW>() };
            var created = CreateProcessW(game.ExePath, cmd, IntPtr.Zero, IntPtr.Zero, false,
                CreateNewProcessGroup, IntPtr.Zero, game.RootDir, ref si, out var pi);
            if (!created)
            {
                var err = Marshal.GetLastWin32Error();
                return (false, $"启动失败：CreateProcessW Win32={err}（{new Win32Exception(err).Message}）");
            }
            try
            {
                return (true, $"已用外部 --script 启动 Godot 游戏（不改 PCK/EXE）：{game.ExePath}，PID={pi.dwProcessId}" +
                          $"；脚本日志在游戏 user:// 目录的 {LogFileName}（autoload 正常，脚本加载主场景并叠加 fallback 标签）");
            }
            finally
            {
                if (pi.hThread != IntPtr.Zero) CloseHandle(pi.hThread);
                if (pi.hProcess != IntPtr.Zero) CloseHandle(pi.hProcess);
            }
        }
        catch (Exception ex) { return (false, "启动失败：" + ex.Message); }
    }

    private const uint CreateNewProcessGroup = 0x00000200;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFOW
    {
        public int cb;
        public IntPtr lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION
    {
        public IntPtr hProcess, hThread;
        public int dwProcessId, dwThreadId;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessW(string? lpApplicationName, StringBuilder lpCommandLine,
        IntPtr lpProcessAttributes, IntPtr lpThreadAttributes, bool bInheritHandles, uint dwCreationFlags,
        IntPtr lpEnvironment, string? lpCurrentDirectory, ref STARTUPINFOW lpStartupInfo, out PROCESS_INFORMATION lpProcessInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr hObject);

    private static string EscapeGd(string text)
    {
        var sb = new StringBuilder(text.Length + 8);
        foreach (var ch in text)
        {
            switch (ch)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default: sb.Append(ch); break;
            }
        }
        return sb.ToString();
    }
}
