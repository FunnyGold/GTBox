# Round121 证据（注入主线，T3-C 产品化）：运行方式接入“启动游戏后注入并嵌入（MZ 实验）” + H 1.88.80 暖轮回归（1.88.80）

日期：2026-12-30 07:1x–07:4x（Asia/Shanghai）
轮次：Round 121（goal round 124；承接 Round120；非推送节点，下次推送工作轮 Round125）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r265-t3c-mz-runmode-embed`
版本：**1.88.80**（产品提交 `b2b7ae804bb2932908b59076fa059907b8cb5673`；H 安装 `1.88.80+b2b7ae804bb2932908b59076fa059907b8cb5673`）
性质：**注入主线（T3-C / G4.1 产品化）**：将 `CdpEmbedHostWindow` 接入产品运行方式（`GameRunMode.LaunchAttachEmbed`），并做 H 1.88.80 暖轮真机回归。

## 1. 实现（`b2b7ae80`，1.88.80）
- `RunModeChoices.cs`：`GameRunMode` 新增 `LaunchAttachEmbed`；`Build()` 新增：
  - 标题 `启动游戏后注入并嵌入（MZ 实验）`；描述：GTBox 启动原 exe 带本机回环 CDP 端口 → 注入运行时翻译/作弊面板 → 把原 exe 窗口嵌入 GTBox 宿主窗口（CDP 注入 + 原窗口嵌入一体化；不写游戏文件）；关闭宿主窗口即结束本次启动的游戏；嵌入失败时游戏仍在独立窗口，可改用“启动游戏后附加运行”或“仅打开游戏”。
  - 启用条件 `isMz && plan.Mode == RuntimeHostMode.StaticHttp && exeExists`；禁用原因：非 MZ→“仅开放 MZ 原 exe…”；MZ 无 exe→“找不到游戏可执行文件…”；不支持→`plan.Reason`；其它→“当前运行规划不支持…”。
- `RunModeDialog.cs`：`ids` 增 `RunModeLaunchAttachEmbedButton`、`modes` 增 `GameRunMode.LaunchAttachEmbed`（顺序 Embed / LaunchAttach / LaunchAttachEmbed / OpenOnly / AttachExisting）。
- `MainViewModel.Runtime.cs`：新增 `LaunchAndAttachEmbedAsync(GameEntry game)`：仅 MZ+StaticHttp+exe 存在继续，否则 `Ui.Info` 明确提示且不启动；同游戏已有 `ElectronHostController` 宿主打开→激活并提示；加载/刷新项目 → `new CdpEmbedHostWindow(game, project) { Owner = Application.Current?.MainWindow }.Show()`；StatusText 更新。
- `Views/ConstructivistShellWindow.xaml.cs`：运行方式弹窗分发新增 `case GameRunMode.LaunchAttachEmbed: await _vm.LaunchAndAttachEmbedAsync(game);`。
- `SelfTest.RunMode.cs`：扩展断言（MZ `LaunchAttachEmbed` 启用且描述含“嵌入”；Electron/MV/MV 缺 exe 禁用且原因含“仅开放 MZ”；检查名更新）；计数不变。
- 版本 1.88.80（六文件）。

## 2. 门禁（H 1.88.80 / Debug 1.88.80）
- Debug selftest：首跑 `r265...\selftest-debug\logs\selftest-20261230-072323.log` **1782/1783**——唯一失败 `[FAIL] 进度：单调不减 — 0,0,24,1,24`（扫描进度测试，与本次改动无关的偶发时序失败）；重跑 `selftest-debug2\logs\selftest-20261230-072630.log` **1783/1783 全部通过**（exit 0）。运行方式断言输出：`[PASS] 运行方式能力解析：…MZ→嵌入启用默认/启动后附加实验+注入并嵌入实验(MZ)启用… — electron=True mv=True mz=True mvNoExe=True renpy=True missing=True`。
- H selftest **1782/1782**（`verify\h-selftest\logs\selftest-20261230-073534.log`）；CLI bridge PID 11552 / `echo:h-r121` / exit 0 / 396ms（`verify\cli-bridge.out.txt`）。
- 三游戏清单一致：sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B（`*-manifest-compare-after-round121.json`）。

## 3. H 1.88.80 暖轮真机回归（`r265-t3c-mz-runmode-embed\run-warm1`，`--cdpembedhosttest=6a38…` 打开新运行方式同一 `CdpEmbedHostWindow`；Kingdom of Collars；隔离 data/APPDATA；译文项目 3 条菜单术语复制到隔离 data/projects；不写 plugins.js）
- 宿主窗口 `GTBox · Kingdom of Collars（CDP+嵌入）` hwnd 7738282 rect [320,110,1600,970]；`embedded=True`、`embedFailedEarly=False`；hostPid 49144。
- 文件日志：`[07:32:18] 启动原 exe 并等待本机回环调试端口…` → `[07:32:19] 已附加 CDP：chrome-extension://njgcanhfjdabfmnlmpmdedalocpafnhl/index.html（端口 51343，PID 39144）` → `译文注入完成（词典 3 条）` → `[07:32:23] 作弊面板已注入：作弊面板已注入（17168 字符）；F8 打开/关闭` → `[07:32:23] 找到游戏主窗口 hwnd=0x1A1526` → `[07:32:23] 已嵌入游戏窗口（gameHwnd=0x1A1526，已嵌入游戏窗口）`。
- 宿主 OCR：初始 `… K•ngdom of Collars … 新 游 戏` → 中文命中 **新游戏**、英文无；翻译关后 `… New Game Continue Options` → 英文命中 **new/continue/options**、中文无；再开后 `… 新 游 戏` → 中文命中 **新游戏**。
- 悬浮层“修改”页（操作入口=悬浮层按钮真实鼠标点击；真实状态=UIA 文本，宿主经 CDP 读回）：初始 `Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`；真点 `2×` → `Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×2 · 非战斗 · 已修改 1 项`，日志 `[07:32:32] MZ CDP 悬浮层修改器：Kingdom of Collars：speed:2 → 已执行（游戏变速 ×2；悬浮层按钮→CdpEmbedHostWindow.ExecuteModifierAsync→CDP Runtime.evaluate；未写脚本/游戏文件）`；真点 `1×` → `… 游戏变速 ×1 · 非战斗 · 已修改 0 项`（`[07:32:37]`）。
- 悬浮层“运行”页：真点 `运行时翻译：开（点击关闭）` → `[07:32:44] 运行时翻译：关（恢复原文）` → 宿主 OCR 英文；`[07:32:49] WARN CDP 接收循环异常：WebSocketException：The remote party closed the WebSocket connection without completing the close handshake.` → `[07:32:50] CDP 已自动重连（第 1 次）：chrome-extension://…/index.html（端口 51343）` → 真点 `运行时翻译：关（点击开启）` → `[07:32:54] 运行时翻译：开` → 宿主 OCR 中文。
- 关闭宿主窗口（WM_CLOSE）：`hostExit=0`；+2s tasklist `Game.exe`=0、`GTBox.exe`=0（`StopAsync(killGame:true)` 生效）；Kingdom 清单 **1753/1,144,631,692B same=true**；elapsed 67.3s。
- 与 Round120 冷轮（H 1.88.79 run3）一致：冷/暖两轮均通过。

## 4. 状态与下一步
- H `1.88.80+b2b7ae80…`；E dist 1.88.76–80 五版（移除 1.88.75）；G/E 同步 clean；未 push（远端 main `0375ae3f…`，下次 Round125）；无残留进程；共享任务无 in_progress。
- 边界：主界面卡片→运行方式弹窗→选择“启动游戏后注入并嵌入（MZ 实验）”→`LaunchAndAttachEmbedAsync` 的完整 GUI 点击链路本轮**未端到端驱动**（RunModeChoices 由 selftest 覆盖；真机暖轮用 `--cdpembedhosttest` 打开同一 `CdpEmbedHostWindow` 类）；原型仍无加载条/取消、失败回退仅“嵌入失败→游戏在独立窗口+日志/状态”；未测输入/缩放/Alt+Enter/多轮冷启/其余修改器按钮。
- 下一步 Round122：RUNMODE 完整 GUI 链路真机验证（主窗口选游戏→运行方式弹窗选第 3 项→Host 显示/悬浮层），或完善原型失败回退/取消/多轮冷启；T3-B/T3-C 收尾与 Round125 推送准备。
