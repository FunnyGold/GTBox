# GTBox 1.88.80 发布说明（Round121，本地，未推送/未 Release/未签名）

日期：2026-12-30
性质：**注入主线（T3-C 产品化）**：把 Round120 的 `CdpEmbedHostWindow`（MZ CDP 注入 + 原 exe 窗口嵌入统一宿主）接入产品**运行方式**——新增 `GameRunMode.LaunchAttachEmbed`「启动游戏后注入并嵌入（MZ 实验）」：仅在 MZ 原 exe（StaticHttp 规划 + exe 存在）启用，MV 旧 NW.js / Electron / 其它引擎诚实禁用并给出原因；RunModeDialog 增加第 3 个单选项；选中后 `MainViewModel.LaunchAndAttachEmbedAsync` 打开 `CdpEmbedHostWindow`。H 1.88.80 暖轮再次真机通过同一宿主（CDP 附加/译文注入/作弊面板/嵌入/悬浮层修改器/翻译关开/自动重连/关闭宿主 0 残留/清单一致）。
产品提交：`b2b7ae804bb2932908b59076fa059907b8cb5673`（1.88.80）；H 安装 `1.88.80+b2b7ae804bb2932908b59076fa059907b8cb5673`。
上次 GitHub 推送：Round115（`0375ae3f`）；下次推送节点：工作轮 Round125。

## 变更（1.88.80）

- `RunModeChoices.cs`：`GameRunMode` 枚举新增 `LaunchAttachEmbed`（位于 `LaunchAttach` 与 `OpenOnly` 之间）；`Build()` 新增 RunModeChoice：
  - 标题 `启动游戏后注入并嵌入（MZ 实验）`；描述：GTBox 启动原 exe 带本机回环 CDP 端口 → 注入运行时翻译/作弊面板 → 把原 exe 窗口嵌入 GTBox 宿主窗口（CDP 注入 + 原窗口嵌入一体化；不写游戏文件）；关闭宿主窗口即结束本次启动的游戏；嵌入失败时游戏仍在独立窗口，可改用“启动游戏后附加运行”或“仅打开游戏”。
  - 启用条件：`isMz && plan.Mode == StaticHttp && exeExists`；禁用原因：非 MZ→“仅开放 MZ 原 exe…”；MZ 无 exe→“找不到游戏可执行文件…”；不支持→`plan.Reason`；其它→“当前运行规划不支持…”。
- `RunModeDialog.cs`：`ids` 增 `RunModeLaunchAttachEmbedButton`、`modes` 增 `GameRunMode.LaunchAttachEmbed`（顺序：Embed / LaunchAttach / LaunchAttachEmbed / OpenOnly / AttachExisting），沿用单选/禁用原因/默认首项逻辑。
- `MainViewModel.Runtime.cs`：新增 `LaunchAndAttachEmbedAsync(GameEntry game)`：仅 MZ+StaticHttp+exe 存在时继续，否则 `Ui.Info` 明确提示且不启动；若同游戏已有 ElectronHostController 附加宿主打开 → 激活并提示；否则加载/刷新项目后用 `Owner = Application.Current?.MainWindow` 打开 `CdpEmbedHostWindow(game, project)` 并更新 StatusText。
- `Views/ConstructivistShellWindow.xaml.cs`：运行方式弹窗结果分发新增 `case GameRunMode.LaunchAttachEmbed: await _vm.LaunchAndAttachEmbedAsync(game);`。
- `SelfTest.RunMode.cs`：扩展已有断言：MZ `LaunchAttachEmbed` 启用且描述含“嵌入”；Electron/MV/MV 缺 exe 禁用且原因含“仅开放 MZ”；检查名更新。计数不变。
- 版本号 bump 到 1.88.80（六文件）；Debug selftest **1783/1783**（首次 1782/1783 有一条与本次改动无关的偶发失败「进度：单调不减 — 0,0,24,1,24」，重跑通过）、H selftest **1782/1782**。

## 真机验收（H 1.88.80；暖轮 `r265-t3c-mz-runmode-embed\run-warm1`；`--cdpembedhosttest=<kingdomId>` 打开新运行方式同一 `CdpEmbedHostWindow`；Kingdom of Collars；隔离 data/APPDATA；译文项目 3 条菜单术语复制到隔离 data/projects；不写 plugins.js）
- 宿主窗口 `GTBox · Kingdom of Collars（CDP+嵌入）` hwnd 7738282 rect [320,110,1600,970]；`embedded=True`、`embedFailedEarly=False`。
- 文件日志：`[07:32:18] 启动原 exe 并等待本机回环调试端口…` → `[07:32:19] 已附加 CDP：chrome-extension://njgcanhfjdabfmnlmpmdedalocpafnhl/index.html（端口 51343，PID 39144）` → `译文注入完成（词典 3 条）` → `[07:32:23] 作弊面板已注入：作弊面板已注入（17168 字符）；F8 打开/关闭` → `[07:32:23] 找到游戏主窗口 hwnd=0x1A1526` → `[07:32:23] 已嵌入游戏窗口（gameHwnd=0x1A1526，已嵌入游戏窗口）`。
- 宿主 OCR：初始 `… 新 游 戏`（中文命中 新游戏）；关闭翻译后 `New Game Continue Options`（英文命中 new/continue/options）；再开启后 `… 新 游 戏`（中文命中 新游戏）。
- 悬浮层“修改”页（操作入口=悬浮层按钮真点；状态=UIA 文本，宿主经 CDP 回读）：初始 `Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`；点击 `2×` → `… 游戏变速 ×2 · 非战斗 · 已修改 1 项`，日志 `[07:32:32] MZ CDP 悬浮层修改器：Kingdom of Collars：speed:2 → 已执行（游戏变速 ×2；悬浮层按钮→CdpEmbedHostWindow.ExecuteModifierAsync→CDP Runtime.evaluate；未写脚本/游戏文件）`；点击 `1×` → `… ×1 · 已修改 0 项`（`[07:32:37]`）。
- 悬浮层“运行”页翻译开关：点 `运行时翻译：开（点击关闭）` → `[07:32:44] 运行时翻译：关（恢复原文）` → 宿主 OCR 英文；`[07:32:49]` 远端异常断开 → `[07:32:50] CDP 已自动重连（第 1 次）`（端口 51343）→ 点 `运行时翻译：关（点击开启）` → `[07:32:54] 运行时翻译：开` → 宿主 OCR 中文。
- 关闭宿主窗口：`hostExit=0`；+2s tasklist `Game.exe` 0、`GTBox.exe` 0；Kingdom 清单 **1753/1,144,631,692B same=true**；elapsed 67.3s。
- 与 Round120（H 1.88.79 冷轮 run3）结果一致：冷/暖两轮均通过。

## 门禁与状态
- Debug selftest **1783/1783**（`r265-t3c-mz-runmode-embed\selftest-debug2\logs\selftest-20261230-072630.log`；首跑 `selftest-debug\logs\selftest-20261230-072323.log` 为 1782/1783 仅「进度：单调不减」偶发失败，重跑通过；运行方式能力解析自测通过：MZ LaunchAttachEmbed 启用、Electron/MV/MV缺exe 禁用有原因）；H selftest **1782/1782**（`verify\h-selftest\logs\selftest-20261230-073534.log`）。
- H CLI bridge：PID 11552 / `echo:h-r121` / exit 0 / 396ms。
- 三游戏清单一致：sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B；Kingdom 1753/1,144,631,692B same=true。
- H 安装 `1.88.80+b2b7ae804bb2932908b59076fa059907b8cb5673`；E dist 保留 **1.88.76–1.88.80** 五版（移除 1.88.75）；G/E 同步 clean；未 push（远端 main `0375ae3f…`，下次 Round125）。

## 边界
- 运行方式能力（RunModeChoices）由 selftest 覆盖（MZ 启用/其它禁用有原因）；**主界面卡片→运行方式弹窗→选择该项→`LaunchAndAttachEmbedAsync` 的完整 GUI 点击链路本轮未端到端驱动**；暖轮真机用的是 `--cdpembedhosttest`（打开同一 `CdpEmbedHostWindow` 类；`LaunchAndAttachEmbedAsync` 主要做入口/项目加载/Owner 设置后 `win.Show()`）。
- `CdpEmbedHostWindow` 仍为实验原型：无加载条/取消；失败回退仅“嵌入失败→游戏在独立窗口+日志/状态”；未测输入/缩放/Alt+Enter/多轮冷启/其余按钮。
- 未 Release/未签名/未推送（Round125 节点）。
