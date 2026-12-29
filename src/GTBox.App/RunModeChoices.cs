using System.IO;
using GTBox.Core.Models;
using GTBox.Core.Runtime;

namespace GTBox.App;

public enum GameRunMode { Embed, LaunchAttach, LaunchAttachEmbed, OpenOnly, AttachExisting }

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
        // G2.2 实验路径：先只开放 MZ 原 exe（NW.js）由 GTBox 带本机回环调试端口启动后走 CDP 附加；默认仍是嵌入模式。
        // MV 实测（播种狂魔副本，2026-12-27）：StorageManager.isLocalMode()=Utils.isNwjs() 为文件存档，
        // 存档落在 www/save，不依赖浏览器配置目录；但该旧版 NW.js 不开放 --remote-debugging-port（无 /json/list），
        // 产品会话等待超时且自行清理了本次进程。待版本化 loader/native 后备前不开放 MV。
        bool isMvMz = ElectronRuntimeSession.IsMvMzEngine(game);
        bool isMz = string.Equals(game?.EngineId, "mz", StringComparison.OrdinalIgnoreCase);
        bool mzExperimentalAttach = isMz && plan.Mode == RuntimeHostMode.StaticHttp && exeExists;
        bool attachLaunchEnabled = plan.Mode == RuntimeHostMode.CdPAttach || mzExperimentalAttach;
        string launchAttachReason = attachLaunchEnabled ? ""
            : isMvMz && plan.Mode == RuntimeHostMode.StaticHttp && !exeExists
                ? "找不到游戏可执行文件，无法由 GTBox 启动原 exe 后附加；可改用嵌入模式或仅打开游戏"
            : isMvMz && !isMz && plan.Mode == RuntimeHostMode.StaticHttp
                ? "MV 原 exe 的 CDP 附加暂未开放（已核验播种狂魔 MV 为文件存档 www/save；但该旧版 NW.js 未开放 --remote-debugging-port；待版本化 loader/native 后备）；请选择嵌入模式或仅打开游戏"
            : !plan.Supported ? plan.Reason
            : plan.Mode != RuntimeHostMode.CdPAttach ? "该引擎不支持由 GTBox 独立启动后通过 CDP/运行时附加注入；请选择嵌入模式或仅打开游戏"
            : "";
        string launchAttachDescription = isMz
            ? "实验路径（MZ）：由 GTBox 启动原 exe 并附带本机回环 CDP 端口，再注入运行时翻译（不改游戏文件）；使用 GTBox 数据目录下的独立浏览器配置，不写游戏备份。仅适用于支持 Chromium 调试端口的 NW.js；若旧版 NW.js 不支持这些端口参数会明确失败，可改用嵌入模式或仅打开游戏。"
            : "由 GTBox 启动独立游戏窗口，再通过 CDP/运行时附加注入；Electron 会显示始终置顶的 [GT] 工具栏。";
        bool openOnlyEnabled = exeExists;
        string openOnlyReason = exeExists ? "" : "找不到游戏可执行文件，无法普通启动；若引擎支持可改用嵌入模式";
        bool attachExistingEnabled = plan.Mode == RuntimeHostMode.CdPAttach || NativeEmbedSession.SupportsExplicitAttach(plan.Mode);
        string attachReason = attachExistingEnabled ? ""
            : !plan.Supported ? plan.Reason
            : $"该引擎（{game.EngineName}）不支持显式附加已打开的游戏窗口；请选择嵌入模式或仅打开游戏";
        // Round121（T3-C 产品化）：MZ 原 exe 实验路径「启动游戏后注入并嵌入」——GTBox 启动原 exe（带调试端口）→ CDP 注入翻译/作弊 →
        // NativeEmbedSession 嵌入原窗口（CdpEmbedHostWindow）；仅 MZ 开放，MV 旧 NW.js / Electron / 其它引擎诚实禁用。
        bool embedLaunchEnabled = isMz && plan.Mode == RuntimeHostMode.StaticHttp && exeExists;
        string embedLaunchReason = embedLaunchEnabled ? ""
            : !isMz ? "“启动游戏后注入并嵌入”实验路径仅开放 MZ 原 exe（MV 旧 NW.js/Electron 等请用嵌入模式、启动游戏后附加运行或仅打开游戏）"
            : !plan.Supported ? plan.Reason
            : !exeExists ? "找不到游戏可执行文件，无法由 GTBox 启动原 exe 后注入并嵌入"
            : "当前运行规划不支持“启动游戏后注入并嵌入”";
        string embedLaunchDescription = "实验路径（MZ）：由 GTBox 启动原 exe 并附带本机回环 CDP 端口，注入运行时翻译/作弊面板后把原 exe 窗口嵌入 GTBox 宿主窗口（CDP 注入 + 原窗口嵌入一体化；不写游戏文件）。关闭宿主窗口即结束本次启动的游戏。嵌入失败时游戏仍在独立窗口，可改用“启动游戏后附加运行”或“仅打开游戏”。";
        return new[]
        {
            new RunModeChoice(GameRunMode.Embed, "嵌入模式", "在 GTBox 窗口内运行游戏并做运行时注入；不写回游戏文件。", embedEnabled, embedReason),
            new RunModeChoice(GameRunMode.LaunchAttach, "启动游戏后附加运行", launchAttachDescription, attachLaunchEnabled, launchAttachReason),
            new RunModeChoice(GameRunMode.LaunchAttachEmbed, "启动游戏后注入并嵌入（MZ 实验）", embedLaunchDescription, embedLaunchEnabled, embedLaunchReason),
            new RunModeChoice(GameRunMode.OpenOnly, "仅打开游戏（无注入）", "普通启动游戏，不带调试/注入参数，不建宿主、不显示工具栏、不改游戏文件。", openOnlyEnabled, openOnlyReason),
            new RunModeChoice(GameRunMode.AttachExisting, "附加到已打开的游戏…", "只接管已经运行的同款游戏（带调试端口的 Electron / 原生窗口），不重启、不结束原游戏；未检测到实例时明确提示，不自动启动。", attachExistingEnabled, attachReason)
        };
    }

    public static GameRunMode? FirstEnabled(IReadOnlyList<RunModeChoice> choices) =>
        choices.Where(c => c.Enabled).Select(c => (GameRunMode?)c.Mode).FirstOrDefault();
}
