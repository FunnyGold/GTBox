using System.IO;
using GTBox.Core.Models;
using GTBox.Core.Runtime;

namespace GTBox.App;

public enum GameRunMode { Embed, LaunchAttach, OpenOnly, AttachExisting }

public sealed record RunModeChoice(GameRunMode Mode, string Title, string Description, bool Enabled, string DisabledReason);

/// <summary>Round109：运行方式弹窗的纯能力解析（不伪造引擎能力；禁止项给出真实原因）。</summary>
public static class RunModeChoices
{
    public static IReadOnlyList<RunModeChoice> Build(RuntimeHostPlan plan, GameEntry game)
    {
        bool exeExists = !string.IsNullOrWhiteSpace(game?.ExePath) && File.Exists(game.ExePath);
        bool embedEnabled = plan.Supported && plan.Mode != RuntimeHostMode.CdPAttach;
        string embedReason = !plan.Supported ? plan.Reason
            : plan.Mode == RuntimeHostMode.CdPAttach ? "Electron 独立窗口引擎不支持嵌入 GTBox 窗口；请选择「启动游戏后附加运行」或「仅打开游戏」"
            : "";
        bool attachLaunchEnabled = plan.Mode == RuntimeHostMode.CdPAttach;
        string launchAttachReason = !plan.Supported ? plan.Reason
            : plan.Mode != RuntimeHostMode.CdPAttach ? "该引擎不支持由 GTBox 独立启动后通过 CDP/运行时附加注入；请选择嵌入模式或仅打开游戏"
            : "";
        bool openOnlyEnabled = exeExists;
        string openOnlyReason = exeExists ? "" : "找不到游戏可执行文件，无法普通启动；若引擎支持可改用嵌入模式";
        bool attachExistingEnabled = plan.Mode == RuntimeHostMode.CdPAttach || NativeEmbedSession.SupportsExplicitAttach(plan.Mode);
        string attachReason = attachExistingEnabled ? ""
            : !plan.Supported ? plan.Reason
            : $"该引擎（{game.EngineName}）不支持显式附加已打开的游戏窗口；请选择嵌入模式或仅打开游戏";
        return new[]
        {
            new RunModeChoice(GameRunMode.Embed, "嵌入模式", "在 GTBox 窗口内运行游戏并做运行时注入；不写回游戏文件。", embedEnabled, embedReason),
            new RunModeChoice(GameRunMode.LaunchAttach, "启动游戏后附加运行", "由 GTBox 启动独立游戏窗口，再通过 CDP/运行时附加注入；Electron 会显示始终置顶的 [GT] 工具栏。", attachLaunchEnabled, launchAttachReason),
            new RunModeChoice(GameRunMode.OpenOnly, "仅打开游戏（无注入）", "普通启动游戏，不带调试/注入参数，不建宿主、不显示工具栏、不改游戏文件。", openOnlyEnabled, openOnlyReason),
            new RunModeChoice(GameRunMode.AttachExisting, "附加到已打开的游戏…", "只接管已经运行的同款游戏（带调试端口的 Electron / 原生窗口），不重启、不结束原游戏；未检测到实例时明确提示，不自动启动。", attachExistingEnabled, attachReason)
        };
    }

    public static GameRunMode? FirstEnabled(IReadOnlyList<RunModeChoice> choices) =>
        choices.Where(c => c.Enabled).Select(c => (GameRunMode?)c.Mode).FirstOrDefault();
}
