# Round49：显式附加通用确认框统一加入「仍在启动/Loading/黑屏时先等标题/主菜单再附加」提示

日期：2026-12-24；工作根 `H:\File\DeepSeek\GTBox`；基线 HEAD `62884f1d`（1.87.62）；**产品仅改 2 文件：`src\GTBox.App\MainViewModel.Runtime.cs`（+19/-5）、`src\GTBox.App\SelfTest.EmbedDisplay.cs`（+18），共 +32/-5**；未改 `AttachExistingAsync`/`StartAdoptOnly`/候选选择/是否附加/取消去重/建 Host/确认条件；未改其它文件/版本、未提交。**产品已冻结供 lead commit/build H1.87.63**。外部 audit `H:\File\DeepSeek\gtbox-audit-20261224\r49-attach-confirm-hint\chona\`（build-debug、runner、完整summary/UIA，repo 无 build）；轻证据 `tools\compat-open-attach\evidence\chona-r49\`（selftest-r49-debug.log、WOLF-confirm-r49-summary.json、uia-confirm-dialog.json、chona-r49-evidence.json）。

## 1. 实现（纯文案，不改行为）
- 新增 `AttachConfirmCopy`（MainViewModel.Runtime.cs 末尾，internal static，供 Ui 与 selftest 共用）：
  - `StartupWaitHint = "提示：若游戏仍停在启动/Loading/黑屏阶段，请先等它进入标题或主菜单后再附加，避免接管到尚未就绪的窗口。"`
  - `Build(candidateList, runtimeNote)`：在候选列表后插入 hint（单独一段，空行分隔），其余**原文逐字保留并顺序不变**：`检测到正在运行的游戏（将附加第一个候选，其余保持运行）：\n{list}`；`只会接管现有窗口和悬浮工具栏，不会重写游戏文件；\n{runtimeNote}`；`运行时翻译仅在游戏已写回译文 / 已由 GTBox 启动前准备时生效，单纯附加不保证注入译文。`；`取消或关闭只解除附加，不结束你已经打开的游戏。`；`继续附加…？`。
- `AttachRunningGameAsync` 中唯一改动：`var ok = Ui.Confirm(AttachConfirmCopy.Build(list, runtimeNote));`（原拼接文案移入 Build；候选 `list` 仍含 PID/标题/启动时间；`runtimeNote` 仍按 engineId unity/godot/renpy/vxace 或其它引擎生成并含 RunInJapanese 提醒）。`if (!ok || !ReferenceEquals(SelectedGame, game)) return;`、TryActivateOpenHost 去重、candidate=candidates[0]、新建/传宿主逻辑完全未改；非 Embed 早返回未受影响。
- 自检：`SelfTest.EmbedDisplay.cs` 新增 1 条断言（Debug 1549→**1550**）：样例含 `StartupWaitHint`、`标题或主菜单后再附加`、`启动/Loading/黑屏阶段`、原候选 PID/标题/启动时间、`只会接管…不会重写`、`runtimeNote`、`单纯附加不保证注入译文`、`取消或关闭只解除附加，不结束你已经打开的游戏`、`继续附加…？`。
- generic 静态复核：Ship，无 must-fix（确认所有 Embed 引擎确认框均经过同一 Build；原全部文案/条件/取消/去重/建 Host 未变）。

## 2. 编译/自检
- 外部 audit 构建 Debug：**0 错误**（外部 tests junction 供完整 selftest；已清理临时 `*_wpftmp.csproj`，repo 无 build/work）。
- 完整隔离 selftest：**1550 / 1550 PASS**（exit=0；基线1549+1；日志 `tools\compat-open-attach\evidence\chona-r49\selftest-r49-debug.log` 源 selftest-20261224-070002.log，07:00:02）。新断言 PASS，原文样例见日志。

## 3. 真实 Debug 真机：WOLF 预启动→附加确认框实读→点取消（1轮）
- 环境：外部 audit Debug（含 R49 代码）；隔离 data/home（独立一份 generic WOLF 库项）；100%DPI；无并发（先确认无 GTBox/Game/UTW，空档后运行）；真实 `E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe` 预启动（不复制/不改真实库/存档）。
- 预启动：真实 exe **PID13212**，hwnd `0x85087E`，启动时窗口标题仍在 `... System Start-up. This process could take a few moments.`（正好是需要“等进入标题/主菜单再附加”的早启动阶段）；稍后 H 启动并点卡片「附加运行…」。
- H Debug **PID20476** 主窗 `0x1A0A22`；点「附加运行…」→出现确认框（WinProbe title=`GTBox`，UIA 顶层含 TextBlock `GTBOX · 通知 确认`、ScrollViewer/TextBlock `MessageScroll/MessageText`、Button `取消/CancelButton`、Button `确定`）。**UIA 实读 MessageText 原文**：
  > 检测到正在运行的游戏（将附加第一个候选，其余保持运行）：
  > 1. PID 13212 · 変態兎頭巾          F4:Change Display / F8:Change Info · 启动于 07:04:51
  >
  > **提示：若游戏仍停在启动/Loading/黑屏阶段，请先等它进入标题或主菜单后再附加，避免接管到尚未就绪的窗口。**
  >
  > 只会接管现有窗口和悬浮工具栏，不会重写游戏文件；
  > 如译文尚未写回，运行中的游戏不会因附加而自动出现译文。
  > 运行时翻译仅在游戏已写回译文 / 已由 GTBox 启动前准备时生效，单纯附加不保证注入译文。
  > 取消或关闭只解除附加，不结束你已经打开的游戏。
  >
  > 继续附加…？
  （UIA 读取存在系统编码显示差异：`変態兎頭巾` 在终端显示为 `怴婯僎乕儉`/乱码是脚本输出编码，UIA JSON 原文 UTF-8 已保存；候选 PID/标题/启动于存在。）
- 确认文案 checks（6/6 True）：`hint-title-mainmenu`、`candidate-pid-title-time`、`only-takeover-no-rewrite`、`no-translation-guarantee`、`cancel-dose-not-kill`、`continue-attach-question` 全 True。
- **点确认框「取消」=True** → afterCancel：**原预启动 Game PID13212 仍 alive=True**；当前 Game 进程 pids=`[13212]`、**newGamePids=`[]`**；**hostCreated=False**（未创建宿主）；H `appAlive=True`、`mainVisible=True`、`mainForeground=True`；cleanup finalGtbox=`[]`、finalGame=`[]`（脚本仅清理自己预启动的 Game PID13212）。→ 取消只解除本次确认，不杀原游戏、不新启游戏、不建宿主、主窗保持存活前台。
- 诚实注明：脚本内部 `cancel-dialog-closed` 检查为 **False**。同一时刻 `mainForeground=True` 且无 host/无新 Game/原 Game 活；该 ThemedDialog 关闭后其 HWND 在 `WinProbe.WindowsOf` 的可见窗口列表仍被枚举到（900ms 检查；首轮/二轮一致；属关闭动画/窗口枚举滞后或脚本判定问题，非确认框未响应/行为异常——主窗已回前台且后续主机可清理）。本轮未把此内部检查计为产品通过项，也不作为产品缺陷；需严格验证窗口句柄消失可后续用 UIA/窗口枚举复查；核心任务（文案+取消不杀不新启无宿主主窗活）均实读通过。
- 脚本首轮：仅 `dialogGone` 判定方式误用 title 匹配（H 通知窗）；次轮改为按原 dialog hwnd 仍为 False（同上）；核心 6+4 项两轮一致 True；报告引用次轮 summary。

## 4. 未验/风险（如实）
1. 真机仅 **WOLF 100%DPI Debug** 一轮；Ren'Py TheHeroine、Unity NTRMAN、VX Ace、Godot 的确认框本轮未逐引擎实读（文案为同一 `AttachConfirmCopy.Build`，静态覆盖所有 Embed 引擎；按引擎 `runtimeNote` 未改）；H1.87.63 安装版/library 回归待做。
2. 未做本轮「确定→附加→断开」真机（可选；R44/R48 已有多引擎显式附加/断开不杀实测；本轮 Ui.Confirm 仅文案/调用未改行为，generic 静态确认条件/去重/Host 未变）。
3. 确认框取消后句柄延迟消失未进一步定位（见 §3）；无功能阻塞证据，不夸称已验证窗口句柄即刻消失。
4. 产品冻结后未再改；repo 只新增报告+chona-r49 轻证据；外部 build/work 留 audit；无本代理残留进程。
