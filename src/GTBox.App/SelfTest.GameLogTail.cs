using System.IO;
using GTBox.Core.Models;
using GTBox.Core.Runtime;

namespace GTBox.App;

/// <summary>
/// 启动失败时读"游戏自己的日志尾巴"：用来解释"秒退"的真正原因
/// （实测：Godot 写不了 user:// 时会先报 ERROR 再崩，光看 GTBox 的报错看不出来）。
/// </summary>
public static partial class SelfTest
{
    private static void TestGameLogTail(string root)
    {
        try
        {
            var dir = Path.Combine(root, "LogTailGame");
            Directory.CreateDirectory(dir);
            File.WriteAllLines(Path.Combine(dir, "log.txt"), new[]
            {
                "line1", "line2", "line3", "最后一行：Could not open user data directory"
            });

            // ① 能读到游戏目录里的 log.txt，并取到最后一行
            var game = new GameEntry
            {
                Id = "logtail", Title = "LogTail", EngineId = "renpy", EngineName = "Ren'Py",
                RootDir = dir, ExePath = Path.Combine(dir, "g.exe")
            };
            var tail = GameLogTail.Read(game, 3);
            Check("游戏日志：能读到游戏目录里的 log.txt，并带上文件名",
                tail is not null && tail.Contains("log.txt") && tail.Contains("最后一行"), tail?[..Math.Min(60, tail.Length)] ?? "null");

            var lines = (tail ?? "").Split('\n');
            Check("游戏日志：只取最后 N 行（不把整份日志倒出来）",
                lines.Length <= 5 && tail!.Contains("line3"), $"{lines.Length} 行");

            // ② 没有日志时返回 null（不能返回空串让界面显示一对空行）
            var emptyDir = Path.Combine(root, "LogTailEmpty");
            Directory.CreateDirectory(emptyDir);
            var noLog = GameLogTail.Read(new GameEntry
            {
                Id = "logtail2", Title = "NoLog", EngineId = "unity", EngineName = "Unity",
                RootDir = emptyDir, ExePath = Path.Combine(emptyDir, "g.exe")
            });
            Check("游戏日志：找不到日志时返回 null", noLog is null, noLog ?? "null");

            try { Directory.Delete(dir, true); } catch { }
            try { Directory.Delete(emptyDir, true); } catch { }
        }
        catch (Exception ex)
        {
            Check("游戏日志：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
