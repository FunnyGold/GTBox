using System.IO;
using System.Linq;
using GTBox.Core.Models;

namespace GTBox.Core.Runtime;

/// <summary>
/// 启动失败时，把游戏**自己的日志**尾巴找出来。
/// 实测价值：某些游戏秒退是因为写不了用户目录（Godot 会先 ERROR: Failed to open user://logs/...），
/// 光看 GTBox 的报错只能猜到"缺运行库"，看不到真正原因。
/// </summary>
public static class GameLogTail
{
    /// <summary>取最近几行游戏日志；找不到就返回 null。</summary>
    public static string? Read(GameEntry game, int lines = 8)
    {
        try
        {
            var engine = (game.EngineId ?? "").ToLowerInvariant();
            var gameDirLogs = new List<string>();
            var godotLogs = new List<string>();

            // 游戏目录里的日志：Ren'Py 的 log.txt / errors.txt / traceback.txt
            foreach (var root in new[] { game.RootDir, Path.GetDirectoryName(game.ExePath) })
            {
                if (string.IsNullOrWhiteSpace(root)) continue;
                foreach (var name in new[] { "log.txt", "errors.txt", "traceback.txt" })
                {
                    var f = Path.Combine(root, name);
                    if (File.Exists(f)) gameDirLogs.Add(f);
                }
            }

            // Godot：%APPDATA%\Godot\app_userdata\<项目名>\logs\*.log（多个项目时挑最新的）
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var godotRoot = Path.Combine(appData, "Godot", "app_userdata");
            if (Directory.Exists(godotRoot))
            {
                try
                {
                    godotLogs.AddRange(Directory.EnumerateFiles(godotRoot, "*.log", SearchOption.AllDirectories)
                        .OrderByDescending(File.GetLastWriteTimeUtc));
                }
                catch { }
            }

            // 只给 Godot 游戏看 Godot 日志：否则 Ren'Py/其它游戏会显示**别的 Godot 游戏**的日志，
            // 反而误导（实测就这么错过一次）。
            var candidates = engine == "godot"
                ? godotLogs.Concat(gameDirLogs).ToList()
                : gameDirLogs;

            if (candidates.Count == 0) return null;
            var pick = candidates[0];
            var all = File.ReadAllLines(pick);
            var tail = string.Join("\n", all.Skip(Math.Max(0, all.Length - lines)));
            return $"（游戏自己的日志 {Path.GetFileName(pick)} 末尾）\n{tail}";
        }
        catch { return null; }
    }
}
