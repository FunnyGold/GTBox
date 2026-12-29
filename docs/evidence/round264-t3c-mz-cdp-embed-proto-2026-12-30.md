# Round120 证据（注入主线，T3-C 原型）：CdpEmbedHostWindow——“MZ CDP 注入 + 原 exe 窗口嵌入”统一宿主真机通过（1.88.79）

日期：2026-12-30 06:3x–07:0x（Asia/Shanghai）
轮次：Round 120（goal round 123；承接 Round119；非推送节点，下次推送工作轮 Round125）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r264-t3c-mz-cdp-embed-proto`
版本：**1.88.79**（产品提交 `5f1d3d3c7b43f7470004a9be45894f33cef30e30`；H 安装 `1.88.79+5f1d3d3c7b43f7470004a9be45894f33cef30e30`）
性质：**注入主线（T3-C / G4.1 原型）**：把 Round118 验证的“原生窗口嵌入”与 Round113–117 的“CDP 注入 + 悬浮层”合并进同一宿主 `CdpEmbedHostWindow`；测试入口 `--cdpembedhosttest=<gameId>`（未接入主界面）。作弊验收口径不变：操作入口=GTBox 悬浮层“修改”页按钮，经 CDP 注入桥执行并回读真实状态。

## 1. 代码（`5f1d3d3c`，1.88.79）
- 新增 `src/GTBox.App/CdpEmbedHostWindow.xaml`（Window，Grid HostArea）与 `CdpEmbedHostWindow.xaml.cs`：
  - OnLoaded：`ElectronRuntimeSession.FreePort()` → `ElectronRuntimeSession.StartAsync(game, port, 90s)` → `InjectAsync(dict)`（如有译文）→ `InjectCheatAsync()`（MV/MZ）→ 轮询 `WindowCapture.FindGameWindow(pid)`/`MainWindowHandle` 找主窗口 → `NativeEmbedSession.AttachExistingAsync(game, 10s, default, pid, hwnd)` → `Dispatcher` 内 `embed.Embed(this.Handle)` + `embed.Resize(ActualWidth, ActualHeight)` → `EnsureOverlay()`。
  - 悬浮层 `ConstructivistHostOverlayWindow(this, HostArea, ...)`：动作 `运行时翻译：开（点击关闭）/关（点击开启）`、`运行时统计`、`结束游戏（关闭宿主）`；修改器回调 `ExecuteModifierAsync/ReadModifierStateAsync`（`MvMzModifier` 脚本/状态 → `session.EvaluateStringAsync`）+ 落盘日志 `MZ CDP 悬浮层修改器：…；悬浮层按钮→CdpEmbedHostWindow.ExecuteModifierAsync→CDP Runtime.evaluate；未写脚本/游戏文件`。
  - 阶段日志前缀 `MZ CDP 嵌入宿主：`；`Closed`：关悬浮层 → `_embed.Detach()/Dispose()` → `session.StopAsync(killGame:true)`（**关闭宿主=结束本次启动的游戏**）；`SizeChanged` → `_embed.Resize`。
- `Program.cs`：新增 `--cdpembedhosttest=<gameId>` 分支（library + `ProjectStore.Load(gameId)` → `CdpEmbedHostWindow` → `app.Run`）。
- 版本 1.88.79（六文件）；Debug 1783/1783、H 1782/1782。

## 2. 真机（`r264-t3c-mz-cdp-embed-proto`，run3；Kingdom of Collars，H 1.88.79；隔离 data/APPDATA/TEMP/USERPROFILE；译文项目 3 条菜单术语复制到隔离 data/projects；不写 plugins.js）
- 启动：`--cdpembedhosttest=6a38d4746262b5f7548dc70a771fae14`（hostPid 40568）；宿主窗口 `GTBox · Kingdom of Collars（CDP+嵌入）` hwnd 1643784 rect [320,110,1600,970]；`embedded=True`、`embedFailedEarly=False`。
- 文件日志（data/logs）：`[06:50:19] 启动原 exe 并等待本机回环调试端口…` → `[06:50:21] 已附加 CDP：chrome-extension://njgcanhfjdabfmnlmpmdedalocpafnhl/index.html（端口 49773，PID 26108）` → `[06:50:21] 译文注入完成（词典 3 条）` → `[06:50:24] 作弊面板已注入：作弊面板已注入（17168 字符）；F8 打开/关闭` → `[06:50:24] 找到游戏主窗口 hwnd=0x17154E` → `[06:50:24] 已嵌入游戏窗口（gameHwnd=0x17154E，已嵌入游戏窗口）`。
- **宿主内 OCR（嵌入后）**：
  - 初始（翻译开）：`GT80 ． {ngdom 〔 0 鼷 「 5 〔 CDP 入 .) K•ngdom of Collars Kingdom 0f COIIars 新 游 戏` → 中文命中 **新游戏**、英文无。
  - 关闭翻译后：`GT80x ． Ggdom of C 1 s (CDP+E••\) K•ngdom of Collars Kingdom of Collars New Game Continue Options` → 英文命中 **new/continue/options**、中文无。
  - 再开启后：`… K•ngdom of Collars Kingdom 0f COIIars 新 游 戏` → 中文命中 **新游戏**。
- **悬浮层“修改”页**（操作入口=悬浮层按钮，真实鼠标点击；真实状态=UIA 文本，宿主经 CDP 读回）：初始 `Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`；点 `2×` → `Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×2 · 非战斗 · 已修改 1 项`，日志 `[06:50:34] MZ CDP 嵌入宿主：修改器：speed:2 → 游戏变速 ×2` + `[06:50:34] MZ CDP 悬浮层修改器：Kingdom of Collars：speed:2 → 已执行（游戏变速 ×2；悬浮层按钮→CdpEmbedHostWindow.ExecuteModifierAsync→CDP Runtime.evaluate；未写脚本/游戏文件）`；点 `1×` → `… 游戏变速 ×1 · 非战斗 · 已修改 0 项`（`[06:50:39]` 日志）。
- **悬浮层“运行”页翻译开关**：切到“运行”tab → 点 `运行时翻译：开（点击关闭）` → `[06:50:46] 运行时翻译：关（恢复原文）` → 收起后宿主 OCR 英文（上）；`[06:50:51] WARN CDP 接收循环异常：WebSocketException：The remote party closed the WebSocket connection without completing the close handshake.` → `[06:50:52] CDP 已自动重连（第 1 次）：chrome-extension://…/index.html（端口 49773）` → 点 `运行时翻译：关（点击开启）` → `[06:50:56] 运行时翻译：开` → 宿主 OCR 中文（上）。
- **关闭宿主窗口（WM_CLOSE）**：`hostExit=0`；+2s tasklist `Game.exe`=0、`GTBox.exe`=0（`StopAsync(killGame:true)` 结束本次启动的游戏——与 Round119 `ElectronHostController` 关悬浮层 `killGame:false` 语义不同，原型已明确）。
- **清单**：Kingdom 1753 文件 / 1,144,631,692B same=true（`manifest-compare-after-round120.json`）；elapsed 64.2s。
- 排查：run1/run2 翻译开关未生效（先点了“修改”tab 导致“运行”页动作被隐藏 + 脚本按钮名精确匹配失败→clicked=False）；run3 改为先切换“运行”tab 并以 startswith/包含匹配 → 通过（审计脚本问题，非产品缺陷）。

## 3. 门禁与状态
- Debug selftest **1783/1783**（`selftest-debug\logs\selftest-20261230-063641.log`）；H selftest **1782/1782**（`verify\h-selftest\logs\selftest-20261230-065336.log`）；H CLI bridge PID 23484 / `echo:h-r120` / exit 0 / 378ms；三游戏清单一致（sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B）；H `1.88.79+5f1d3d3c…`；E dist 1.88.75–79 五版；G/E 同步 clean；未 push（main `0375ae3f`，下次 Round125）；共享任务无 in_progress。

## 4. 边界与下一步（Round121）
- 原型仅测试入口 `--cdpembedhosttest`，**未接入主界面运行方式/弹窗**；无加载条/取消。
- 仅测标题画面（Yuuki Lv.1）+ `2×`/`1×` + 翻译关开；未测进入游戏/战斗/地图、其余按钮、嵌入后键盘/鼠标输入、缩放重排、Alt+Enter/全屏、多轮冷暖、截图/漏译诊断。
- 失败回退仅“嵌入失败→游戏在独立窗口+状态/日志提示”；未实现自动回退 ElectronHostController 工具栏/仅打开/OCR；未验证启动/嵌入超时与取消清理路径。
- Round121：完善原型回退/取消/多轮与输入测试；接入产品运行方式（如“MZ 注入+嵌入（实验）”）与设置持久化；继续 T3-B/T3-C 收尾与 Round125 推送准备（本地/E 已领先多个文档提交，Round125 一并推送）。
