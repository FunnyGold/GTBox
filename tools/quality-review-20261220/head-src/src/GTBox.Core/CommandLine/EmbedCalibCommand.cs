using System.IO;
using GTBox.Core.Engines;
using GTBox.Core.Storage;

namespace GTBox.Core.CommandLine;

/// <summary>
/// 内嵌窗口的「按游戏校准」：给某个游戏单独钉一份偏移/缩放，不影响别的游戏。
///
/// 为什么需要：设置页那三个是**全局**默认；实际调的时候往往只有某个游戏偏，
/// 调完忘了归零就会把别的游戏弄歪。所以支持按 gameId 存一份覆盖全局默认。
/// </summary>
public static class EmbedCalibCommand
{
    public static int Run(string[] args)
    {
        var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--")) continue;
            var key = args[i].TrimStart('-');
            o[key] = i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[++i] : "true";
        }

        if (!o.TryGetValue("game", out var path) || string.IsNullOrWhiteSpace(path))
        {
            Console.WriteLine("用法：embedcalib --game <游戏目录> [--show] [--offset-x N] [--offset-y N] [--scale 50-200] [--clear]");
            Console.WriteLine();
            Console.WriteLine("  只对这个游戏生效的内嵌校准（覆盖设置页的全局默认）。");
            return 1;
        }

        if (Directory.Exists(path))
        {
            var exes = EngineDetector.FindCandidateExes(path);
            if (exes.Count == 0) { Console.WriteLine("目录里没有找到 exe：" + path); return 1; }
            path = EngineDetector.Detect(exes[0]).RootDir;
        }
        if (!Directory.Exists(path)) { Console.WriteLine("找不到游戏目录：" + path); return 1; }

        var det = EngineDetector.Detect(Path.Combine(path, EngineDetector.FindCandidateExes(path).First()));
        var gameId = LibraryStore.ComputeId(det.ExePath);
        var st = SettingsStore.Load();

        if (o.ContainsKey("clear"))
        {
            st.SetEmbedCalibration(gameId, null);
            SettingsStore.Save(st);
            Console.WriteLine($"已清除「{det.Title}」的按游戏校准（回落到全局默认）。");
            return 0;
        }

        var hasSet = o.ContainsKey("offset-x") || o.ContainsKey("offset-y") || o.ContainsKey("scale");
        if (hasSet)
        {
            var cur = st.GetEmbedCalibration(gameId);
            var cal = new EmbedCalibration
            {
                OffsetX = int.TryParse(o.GetValueOrDefault("offset-x"), out var ox) ? Math.Clamp(ox, -400, 400) : cur.OffsetX,
                OffsetY = int.TryParse(o.GetValueOrDefault("offset-y"), out var oy) ? Math.Clamp(oy, -400, 400) : cur.OffsetY,
                ScalePercent = int.TryParse(o.GetValueOrDefault("scale"), out var sc) ? Math.Clamp(sc, 50, 200) : cur.ScalePercent
            };
            st.SetEmbedCalibration(gameId, cal);
            SettingsStore.Save(st);
            Console.WriteLine($"已给「{det.Title}」存校准：偏移 {cal.OffsetX},{cal.OffsetY}  缩放 {cal.ScalePercent}%");
            return 0;
        }

        var effective = st.GetEmbedCalibration(gameId);
        var perGame = st.EmbedCalibrationPerGame.TryGetValue(gameId, out var own) ? own : null;
        Console.WriteLine($"游戏：{det.Title}（{gameId[..8]}）");
        Console.WriteLine($"  当前生效：偏移 {effective.OffsetX},{effective.OffsetY}  缩放 {effective.ScalePercent}%");
        Console.WriteLine($"  来源：{(perGame is null ? "全局默认（设置页）" : "本游戏专用")}");
        Console.WriteLine($"  全局默认：偏移 {st.EmbedCalibrationOffsetX},{st.EmbedCalibrationOffsetY}  缩放 {st.EmbedCalibrationScalePercent}%");
        return 0;
    }
}
