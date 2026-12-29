# Round119 证据（注入主线，T3-C）：CDP 注入会话 + 外部 SetParent 嵌入 MZ 原窗口可行性实验（Kingdom of Collars；1.88.78，无产品改动）

日期：2026-12-30 06:2x–06:3x（Asia/Shanghai）
轮次：Round 119（goal round 122；承接 Round118；非推送节点，下次推送 Round125）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r263-t3c-g41-cdp-embed-harness`
版本：产品保持 **1.88.78**（无代码改动；H 安装 `1.88.78+c973c0fe675effb8990721171f297c3399150c15`）
性质：**注入主线（T3-C / G4.1 继续）**：在 `--cdphosttest`（ElectronHostController：CDP 注入 + 悬浮层）运行中，用独立 WinForms 宿主窗口对外部 `SetParent` 嵌入 Kingdom of Collars 的 `Chrome_WidgetWin_1` 游戏窗口，验证“嵌入 + CDP 注入/修改器”能否共存、解除嵌入能否恢复、关闭与清单行为。

## 1. 方法
- 审计脚本：`r263-t3c-g41-cdp-embed-harness\mz_cdp_embed_harness_audit.py`（基于 Round114/116 审计脚本助手）；独立宿主窗口 `host_form.ps1`（WinForms，无边框无关；位置 100,100，900×700，客户区 884×661；通过 `host-hwnd.txt`/`host-stop.txt` 与审计交互）。
- 环境：H 1.88.78，`--cdphosttest=6a38d4746262b5f7548dc70a771fae14`（产品 `ElectronHostController`，隔离 data/APPDATA/TEMP/USERPROFILE、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`、不写 plugins.js）；游戏 `E:\Other\Game\F95Zon\RPG\[RPG] Kingdom of Collars`。
- 嵌入动作（在审计进程内以 user32 P/Invoke 模拟 `NativeEmbedSession.Embed`）：`GetWindowLongPtrW` 取原样式 `0x16cf0000` → 清 `WS_CAPTION|WS_THICKFRAME|WS_MINIMIZEBOX|WS_MAXIMIZEBOX|WS_SYSMENU|WS_POPUP|WS_BORDER|WS_DLGFRAME`、加 `WS_CHILD|WS_CLIPCHILDREN|WS_CLIPSIBLINGS|WS_VISIBLE` → 新样式 `0x56000000` → `SetWindowPos(FRAMECHANGED…)` 同步样式 → `SetParent(game, host)` → `SetWindowPos(game, 0,0,884,661, FRAMECHANGED|NOZORDER|NOACTIVATE)`。
- 输出：`run1\cdp-embed-harness-result.json`、`run1\cdp-embed-harness1.out.txt`、`work\evidence\embed-host.png`、`work\evidence\ov-*.png`、`run1\ov-*-uia.json`、`work\data\logs\gtbox-20261230.log`、`manifest-compare-after-round119.json`。

## 2. 结果（`hostPid=40200`，`06:22:19` 作弊面板已注入 17168 字符；游戏窗口 `Chrome_WidgetWin_1`「Kingdom of Collars」hwnd=0x45099E rect [544,208,1376,871]）
- **嵌入前**（悬浮层“修改”页 UIA 状态，宿主经 CDP 读回）：`Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`。
- 宿主窗口就绪：`hwnd=0x271624`（WinForms 900×700，客户区 884×661）。
- **SetParent 嵌入**：`parentIsHost=True`（`GetParent(game)=0x271624 == host`）、`isWindowAfter=True`；`prevParent=0x10010`（桌面默认父）。
- **嵌入后宿主内真实渲染**：宿主截图 `work\evidence\embed-host.png`（区域 100,100–1000,800；meanLuma 79.9、stdLuma 102.56、2301 色）OCR 文本 `GTBox G4 ． 1 embed harness host K•ngdom of Collars Kingdom TL: BlueL…` → 宿主窗口内可见游戏标题画面内容。
- **嵌入后 CDP 修改器仍可用（操作入口=悬浮层“修改”页按钮）**：
  - 真点 `2×` → UIA 状态 `Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×2 · 非战斗 · 已修改 1 项`；文件日志 `[06:22:32] INFO MZ CDP 悬浮层修改器：Kingdom of Collars：speed:2 → 已执行（游戏变速 ×2；悬浮层按钮→ElectronHostController.ExecuteModifierAsync→CDP Runtime.evaluate；未写脚本/游戏文件）`。
  - 真点 `1×` → UIA 状态 `… 游戏变速 ×1 · 非战斗 · 已修改 0 项`。
- **解除嵌入可恢复**：`SetParent(game, 0)` → `GetParent(game)=0x0`、`IsWindow=True`、rect 恢复 `[544,208,1376,871]`、样式恢复 `0x16cf0000`；随后悬浮层状态仍正常读取（`ov-05-after-detach`）。
- **关闭行为（设计澄清）**：审计发 `WM_CLOSE` 给悬浮层 → `OnOverlayClosed` 调 `StopAsync(killGame:false)`（注释明确“覆盖层关闭：若还有会话，只断开 CDP，不结束游戏进程”），GTBox `exit=0`，**游戏进程按设计继续运行**（`+1s` 时 tasklist 仍有 9 个 Game.exe 子进程）；这是产品“关闭工具栏=断开 CDP、游戏继续”的既有语义，非缺陷。审计脚本在 finally 按启动前快照清理本次 `Game.exe`（`taskkill /T`）后 **0 残留**。
  - 说明：Round114/116 等证据中的“无残留”同样是**审计收尾清理后的最终状态**；`ElectronHostController` 的“结束游戏”动作（`EndGameAsync`）才负责结束本次 owned 进程。本条在此明确，避免误读为“关悬浮层即杀游戏”。
- **清单**：Kingdom 1753 文件 / 1,144,631,692B **same=true**（`manifest-compare-after-round119.json`）。

## 3. 结论与边界
- **结论**：在 `SetParent` 把 MZ 原 exe 窗口嵌入宿主（改 `WS_CHILD` 样式）后，**CDP 会话仍可正常工作**（悬浮层修改器按钮 → `ElectronHostController.ExecuteModifierAsync` → CDP `Runtime.evaluate` → 状态回读/落盘日志）；宿主内真实渲染；解除嵌入可恢复原窗口样式/位置；证明 G4.1“CDP 注入 + 原 exe 窗口嵌入”在机制上兼容。
- **边界**：本次嵌入由**审计进程外部**执行（独立 WinForms 宿主），**不是产品功能**——GTBox 尚未实现“CDP 注入 + 嵌入”统一会话；只测试了标题画面（Yuuki Lv.1）与 `2×`/`1×` 两个按钮，未测输入/键盘/鼠标在嵌入后的行为、缩放重排、Alt+Enter、失败回退、取消、多轮冷暖；`OnOverlayClosed` 不改（设计上不杀游戏），原型需明确“结束游戏/关闭宿主”的清理语义与 owned 进程归属。
- 状态：产品保持 1.88.78（H `1.88.78+c973c0fe…`）；Debug1783/H1782 复用 Round114；E dist 1.88.74–78；G/E 同步 clean；未 push（非节点，下次 Round125）。
- 下一步 Round120（T3-C 产品化最小原型）：在 GTBox 内新增“MZ CDP+嵌入”会话（或扩展现有宿主）：`NativeEmbedSession.StartAsync(extraArgs=--remote-debugging-port/--user-data-dir)` 或 `ElectronRuntimeSession` 启动后按端口连接 → 注入译文/作弊 → `Embed(host)` 嵌入游戏窗口 → 宿主显示 + 悬浮层（运行/修改/状态）；失败回退（端口不通/页面未就绪/Embed 失败/全屏 → 回退独立窗口或仅打开）；取消/关闭清理 owned 进程；随后真机验证输入/缩放/冷暖/清单。
