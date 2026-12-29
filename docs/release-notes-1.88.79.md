# GTBox 1.88.79 发布说明（Round120，本地，未推送/未 Release/未签名）

日期：2026-12-30
性质：**注入主线（T3-C 原型）**：新增 `CdpEmbedHostWindow`——“MZ/MV 原 exe CDP 注入 + 原窗口嵌入”统一宿主原型（`--cdpembedhosttest=<gameId>` 测试入口）；真机在 Kingdom of Collars 上验证：CDP 附加/译文注入/作弊面板注入 → `NativeEmbedSession` 嵌入原窗口 → 宿主内渲染游戏（OCR）→ 悬浮层“修改”页按钮经 CDP 执行并回读（2×/1×）→ 悬浮层“运行”页翻译关/开（宿主 OCR 英文/中文切换）→ 自动重连 → 关闭宿主结束本次游戏（0 残留）→ 清单一致。
产品提交：`5f1d3d3c7b43f7470004a9be45894f33cef30e30`（1.88.79）；H 安装 `1.88.79+5f1d3d3c7b43f7470004a9be45894f33cef30e30`。
上次 GitHub 推送：Round115（`0375ae3f`）；下次推送节点：工作轮 Round125。

## 变更（1.88.79）

- 新增 `src/GTBox.App/CdpEmbedHostWindow.xaml` / `CdpEmbedHostWindow.xaml.cs`（T3-C 原型宿主，WPF Window）：
  - `Loaded`：`ElectronRuntimeSession.FreePort()` → `ElectronRuntimeSession.StartAsync(game, port, 90s)`（原 exe 带 `--remote-debugging-port` + `data/nw-cdp/<gameId>` user-data-dir）→ 有译文则 `InjectAsync(dict)` → MV/MZ `InjectCheatAsync()`（作弊面板，不写 plugins.js）→ 轮询 `WindowCapture.FindGameWindow(pid)`/`MainWindowHandle` 找游戏主窗口 → `NativeEmbedSession.AttachExistingAsync(game, 10s, default, pid, hwnd)`（按 PID+HWND 附加，不重启）→ `Embed(this.Handle)`（`SetParent` 到宿主窗口）→ `EnsureOverlay()`。
  - 悬浮层：`ConstructivistHostOverlayWindow(this, HostArea, ...)`（`WpfHostAnchor`），提供“运行”页动作：`运行时翻译：开（点击关闭）/关（点击开启）`（`session.ToggleAsync`）、`运行时统计`（`session.StatsAsync` + toast）、`结束游戏（关闭宿主）`；修改器回调 `ExecuteModifierAsync`/`ReadModifierStateAsync`（`MvMzModifier.BuildActionScript/BuildStateScript` → `session.EvaluateStringAsync` → `ParseActionResult/ParseState`），落盘日志 `MZ CDP 悬浮层修改器：<游戏>：<action> → 已执行（<msg>；悬浮层按钮→CdpEmbedHostWindow.ExecuteModifierAsync→CDP Runtime.evaluate；未写脚本/游戏文件）`。
  - 阶段日志前缀 `MZ CDP 嵌入宿主：`（启动/已附加 CDP/译文注入/作弊面板/找到主窗口/已嵌入/修改器/翻译开关等）。
  - `Closed`：关闭悬浮层 → `_embed.Detach()/Dispose()` → `session.StopAsync(killGame:true)`（**关闭宿主即结束本次启动的游戏进程**，与 ElectronHostController “关工具栏=断 CDP 游戏继续”区分）；`SizeChanged` 时 `_embed.Resize`。
- `Program.cs`：新增 `--cdpembedhosttest=<gameId>`（加载 library 条目 + `ProjectStore.Load(gameId)` → `new CdpEmbedHostWindow(game, project)` → `app.Run(win)`）。
- 版本号 bump 到 1.88.79（六文件）；Debug selftest **1783/1783**、H selftest **1782/1782**（计数不变）。

## 真机验收（`r264-t3c-mz-cdp-embed-proto` run3；H 1.88.79；Kingdom of Collars；隔离 data/APPDATA/TEMP/USERPROFILE；译文项目 3 条菜单术语复制到隔离 data/projects；不写 plugins.js）

- 启动：`GTBox.exe --cdpembedhosttest=6a38d4746262b5f7548dc70a771fae14`（hostPid 40568）；宿主窗口 `GTBox · Kingdom of Collars（CDP+嵌入）` hwnd 1643784 ram [320,110,1600,970]。
- 日志：`06:50:19 MZ CDP 嵌入宿主：启动原 exe 并等待本机回环调试端口…` → `06:50:21 已附加 CDP：chrome-extension://njgcanhfjdabfmnlmpmdedalocpafnhl/index.html（端口 49773，PID 26108）` → `06:50:21 译文注入完成（词典 3 条）` → `06:50:24 作弊面板已注入：作弊面板已注入（17168 字符）；F8 打开/关闭` → `06:50:24 找到游戏主窗口 hwnd=0x17154E` → `06:50:24 已嵌入游戏窗口（gameHwnd=0x17154E，已嵌入游戏窗口）`。
- **嵌入后宿主 OCR（翻译开启）**：`host OCR 初始` 文本含 `K•ngdom of Collars … 新 游 戏` → 中文命中 **新游戏**。
- **悬浮层“修改”页**（UIA 状态，宿主经 CDP 回读）初始 `Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`；真实点击 `2×` → `Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×2 · 非战斗 · 已修改 1 项`，日志 `[06:50:34] MZ CDP 悬浮层修改器：Kingdom of Collars：speed:2 → 已执行（游戏变速 ×2；悬浮层按钮→CdpEmbedHostWindow.ExecuteModifierAsync→CDP Runtime.evaluate；未写脚本/游戏文件）`；真实点击 `1×` → `… 游戏变速 ×1 · 非战斗 · 已修改 0 项`（`06:50:39` 日志）。
- **悬浮层“运行”页翻译开关**（先切回“运行”tab 再点击）：点击 `运行时翻译：开（点击关闭）` → `[06:50:46] 运行时翻译：关（恢复原文）` → 收起后宿主 OCR `K•ngdom of Collars Kingdom of Collars New Game Continue Options` → 英文命中 new/continue/options、中文无；`06:50:51` 远端异常断开 → `06:50:52 CDP 已自动重连（第 1 次）`（端口 49773）→ 点击 `运行时翻译：关（点击开启）` → `[06:50:56] 运行时翻译：开` → 收起后宿主 OCR `… 新 游 戏` → 中文命中 新游戏。
- **关闭宿主窗口（WM_CLOSE）**：`hostExit=0`；+2s tasklist `Game.exe` **0**、`GTBox.exe` **0**（`StopAsync(killGame:true)` 结束本次启动的游戏；与 Round119 的 `ElectronHostController` `killGame:false` 语义不同，原型独立明确）。
- **清单**：Kingdom 1753 文件 / 1,144,631,692B **same=true**（`manifest-compare-after-round120.json`）；三游戏清单一致（sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B）。
- 排查记录：run1/run2 中翻译开关点击返回 None（先点了“修改”tab 后“运行”页动作控件被隐藏，脚本未切回“运行”tab/按钮名精确匹配失败 → OCR 仍中文）；修正为“先点击运行 tab + 以 startswith/包含匹配切换按钮”后 run3 通过。属审计脚本问题，非产品缺陷。

## 门禁与状态

- Debug selftest **1783/1783**（`r264...\selftest-debug\logs\selftest-20261230-063641.log`）；H selftest **1782/1782**（`verify\h-selftest\logs\selftest-20261230-065336.log`）；H CLI bridge PID 23484 / `echo:h-r120` / exit 0 / 378ms（`verify\cli-bridge.out.txt`）。
- H 安装 `1.88.79+5f1d3d3c7b43f7470004a9be45894f33cef30e30`；E dist 保留 **1.88.75–1.88.79** 五版（移除 1.88.74）；G/E 同步 clean；未 push（远端 main `0375ae3f…`，下次 Round125）。
- 文档：`docs/evidence/round264-t3c-mz-cdp-embed-proto-2026-12-30.md`、本发布说明；README/交接/目标 §5.41/路线图/P0/计划 §35 已更新。

## 边界

- **原型**：仅通过测试入口 `--cdpembedhosttest=<gameId>` 运行，**未接入主界面运行方式选择/运行方式弹窗**；界面仅 WPF 宿主窗口 + 悬浮层（无侧栏/加载条/取消）。
- 仅测 Kingdom of Collars 标题画面（Yuuki Lv.1）与 `2×`/`1×`/翻译关开；未测进入游戏/战斗/地图、其余修改器按钮（底层与 Round114/116 同一 `ExecuteModifierAsync`+`MvMzModifier`）、嵌入后键盘/鼠标输入、缩放/重排/Alt+Enter/全屏、多轮冷/暖、漏译诊断/截图。
- 失败回退仅实现“嵌入失败→游戏仍在独立窗口 + 日志/状态提示”，未实现自动回退到 ElectronHostController 悬浮工具栏/仅打开/OCR；未实现加载期“取消只清本次”；嵌入/启动超时与取消路径未真机验证。
- 未 Release/未签名/未推送（Round125 节点）。
