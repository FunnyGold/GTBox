# Electron 新样本 Sunmeadow Ranch 真机收口（2026-12-21）

任务：task-101（owner `electron-sunmeadow-dev`）。基线 H 1.87.24（commit `6de8e2e`，安装于 `H:\Game\Other\GTBox`，本次只读复制，不动 H 数据/原件）。
结论：**H1.87.24 能注入运行并显示真实游戏标题画面；发现并修复 P0「关闭 Electron 游戏后 GTBox 主窗不回前台」（+3 行，复用现有 `NativeHostWindow.ReturnShellToFront`）；修复版 Debug 真机三路关闭复验通过。** 未提交/未推送/未覆盖安装版 H/未改版本。

## 1. 样本与隔离

| 项 | 值 |
|---|---|
| 原件（只读） | `E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64\Sunmeadow Ranch.exe`（188,784,640 B） |
| 隔离游戏副本 | `E:\Downloads\DeepSeek\gtbox-compat-20261221\new-electron\games\electron-sunmeadow\`（robocopy exit=1，`resources\app.asar` SHA-256 与原件一致 `99CBEAB3…0074BF5`） |
| 基线应用 | `new-electron\app\GTBox.exe`（H 1.87.24 Release 只读复制，72,086,731 B） |
| 修复验证应用 | `new-electron\app-fix\GTBox.exe`（共享工作树 Debug 构建，22:44:32，`GTBox.dll` 2,327,552 B；dotnet build 0 error） |
| 隔离数据/环境 | 每轮重建 `new-electron\data\electron-sunmeadow-<Tag>`（`GTBOX_DATA_DIR`，从零 `settings.json`/`library.json`，无 H 数据、无翻译项目）；`APPDATA/LOCALAPPDATA/TEMP/TMP` 指向 `new-electron\runtime\home\<Tag>` |
| 网络 | 不联网；仅 `127.0.0.1:<remote-debugging-port>` 的只读 `GET /json/version`、`GET /json/list`、`Runtime.evaluate`（纯读取表达式） |

> 隔离缺口（旧 triage 已记录，本轮再次实证）：Electron 子进程命令行自带 `--user-data-dir="C:\Users\Administrator\AppData\Roaming\Sunmeadow Ranch"`，**不认隔离 APPDATA**。本轮未触碰原件与 H `data`，但 Electron 自身仍使用该用户 Roaming 目录（非 H 真实数据）。

## 2. 工具

- 主脚本：`tools\compat-electron-sunmeadow\run-electron-sunmeadow.ps1`（Windows PowerShell 5.1；`-Mode wmclose|overlay-wmclose|overlay-toolbar|endgame -Tag <tag> -WaitSec <n> [-AppDirOverride <dir>] [-RealClickInject]`）
  - 复用 `tools\compat-triage\WinProbe.cs` 的窗口枚举/CopyFromScreen/WM_CLOSE/Stats；OCR 用 `tools\compat-other-engine\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe`（en-US / zh-Hans-CN）。
  - PrintWindow 直抓指定 Electron hwnd（`PW_RENDERFULLCONTENT=2`）另存 `*-printwindow.png`；CopyFromScreen 存 `*-screen.png`；两者分别做像素统计与 OCR。
  - 每轮日志 `tools\compat-electron-sunmeadow\last-*.log`（修复版）与证据目录内 `timeline.txt`/`result.json`。
- 证据目录：`docs\evidence\electron-sunmeadow\<tag>\`：`result.json`、`timeline.txt`、`00-main*.png/json`、`03-game-t02/06/12/19-*.png`+`.ocr.txt`、`04-before.*`、`05-overlay-panel*.png/uia.json`、`05-confirm-dialog.*`、`06-cdp*.json`、`07-after-*`。

复现命令（示例）：
```powershell
& tools\compat-electron-sunmeadow\run-electron-sunmeadow.ps1 -Mode wmclose -Tag wmclose-fix -WaitSec 21 `
  -AppDirOverride E:\Downloads\DeepSeek\gtbox-compat-20261221\new-electron\app-fix
```

## 3. ① 注入运行 / 独立窗口画面 / CDP（基线 H1.87.24 与修复版均验证）

- 真实主窗 `GTBox — 游戏翻译工作台`（1280×860），UIA 找到并调用「注入运行」按钮成功（`clickedInjectRun=true`，每轮均在 `00-main-buttons.json`/`result.json`）。
- 过程（修复版 `wmclose-fix`，其余轮同量级）：
  - t+0.0s 覆盖层 `GTBox 覆盖层` 出现：64×44，初始 rect `1842,54`（工作区右上兜底）；游戏窗口出现后跟随其客户区到 rect `1674,175`（宽 64×44，client 64×44）。
  - t+1.5s Electron 主进程出现：`"…\new-electron\games\electron-sunmeadow\Sunmeadow Ranch.exe" --remote-debugging-port=49995`（parent=GTBox PID）。
  - t+1.5s GPU `--type=gpu-process`；utility `--type=utility --utility-sub-type=network.mojom.NetworkService`；renderer `--type=renderer`（同一 exe，共 4 进程：main+GPU+utility+renderer）。
  - t+1.5s 独立顶层窗口：hwnd `0x400D3C`、PID=47604、class `Chrome_WidgetWin_1`、title `Sunmeadow Ranch`、`vis=True icon=False`、rect `160,90,1600,900`、client `1584×861`。没有 `GTBox ·` 原生宿主窗（Electron 设计为独立窗口）。
- **画面（独立游戏窗口，1600×900）**：`wmclose-fix\03-game-t*-printwindow.png` / `*-screen.png` 与 OCR `*.ocr.txt`：

| 时刻 | 抓法 | meanLuma | stdLuma | darkRatio(<8) | nearWhite(>245) | colors | OCR/内容 |
|---|---|---:|---:|---:|---:|---:|---|
| t+2s | PrintWindow | 14.67 | 9.76 | 0 | 0 | 47 | `Sunmeadow Ranch`（加载页，深色底但非纯黑：std/colors/OCR 均非零） |
| t+6s | PrintWindow | 14.69 | 9.83 | 0 | 0 | 44 | 同上（加载页） |
| t+6s | CopyFromScreen | 15.11 | 11.82 | 0.004 | 0 | 66 | 同上；截图时 fg=`Sunmeadow Ranch` |
| t+12s | PrintWindow | 26.71 | 25.97 | 0 | 0.0002 | 89 | 标题/欢迎页，OCR 407 字符：`A GAME BY CHUNCHUNMARU DEV · v0.38.2 / SUNMEADOW RANCH / Thank you for playing! / Sunmeadow Ranch is made by a solo developer… / Support on Patreon / Continue`（OCR 有拼读噪声，与 DOM 文本一致） |
| t+19s | PrintWindow | 26.71 | 25.97 | 0 | 0.0002 | 89 | 同一标题页（画面稳定） |
| t+19s | CopyFromScreen | 27.12 | 26.65 | 0 | 0.0002 | 111 | 同一标题页，OCR 406 字符；截图时 fg=`Sunmeadow Ranch` |

  - 结论：**不是黑屏/白屏**；是深色加载页（带 Sunmeadow Ranch 标识）→ 深色标题欢迎页（带开发者署名/Patron/Continue，无露骨内容）。**未观察到成人警告页**。未点击 `Continue` 进入实际游玩/成人内容，未验证标题页之后的画面。
- **CDP（只读本地）**：从主进程命令行取 `--remote-debugging-port`（本轮 49995；各轮不同 51184/51639/50324/49443/49835/61386/63509/60614 等均开放）：
  - `GET /json/version`（410 B 同级响应）：`Browser: Chrome/130.0.6723.191`，`User-Agent: … SunmeadowRanch/0.38.2 Chrome/130.0.6723.191 Electron/33.4.11 Safari/537.36`。
  - `GET /json/list`：1 个 `page` target，`url=app://game/game.html?campaign=sunmeadow-ranch`，`title=Sunmeadow Ranch`，有 `webSocketDebuggerUrl`。
  - WebSocket `Runtime.evaluate`（只读 `JSON.stringify` DOM 信息）：`title=Sunmeadow Ranch`、`url=app://game/game.html?campaign=sunmeadow-ranch`、`readyState=complete`、`htmlLen≈443,280–443,613`、`images=1`、`canvases=33`、`videos=1`、`links=0`、12 个空文本 `<button>`（游戏 UI 为 canvas/自定义绘制）。
  - 首轮早期（t+8.7s）`bodyText` 为加载态：`正在预热灯笼` + 操作说明（WASD 移动/Shift 奔跑/Space 交谈/F Enter 选择回答/Q E 旋转镜头/Z X 缩放/N Tab 地图/B 日志/I 背包/O 存档读档/C 日历/K 狩猎图鉴/P 拍照/M 音乐…）；约 t+19s 后 `bodyText` 变为标题页：`准备就绪 / Sunmeadow Ranch / Your farm / 08:00 / 清晨 / A GAME BY CHUNCHUNMARU DEV · v0.38.2 / SUNMEADOW RANCH / Thank you for playing! … / Support on Patreon / Continue / www.patreon.com/c/ChunchunmaruDev`。热缓存后 t+7.5s 即已是该标题页。**DOM 文本、OCR、像素统计三方互相印证。**
  - 附加读值 `window.__gtboxStats ? window.__gtboxStats() : 'NO_GTBOX_STATS'` 返回 `NO_GTBOX_STATS`：本轮隔离库无翻译项目（`_dict.Count=0`，只附加不注入），覆盖层也显示 `运行时翻译：无可用译文`；因此**运行时翻译脚本注入/开合、统计、截图按钮均未验**。

## 4. ②/③ 关闭测试与 P0 修复

### 4.1 基线 H1.87.24 缺陷（修前）
`docs\evidence\electron-sunmeadow\wmclose\`（22:25:49–22:27:14，H1.87.24 Release 隔离副本）：
- 注入前显式调用 `SetForegroundWindow` 后断言 `fg='GTBox — 游戏翻译工作台' hwnd=0x12509C8` 且 `是我方主窗=True`；动作前再次把我方 Electron 窗口置前并断言 `是我方游戏窗口=True`。
- 向 Electron 游戏窗口 `PostMessage WM_CLOSE`（`dispatched=True`）后：
  - 游戏 4 进程全退 `gameGoneMs=1711`，覆盖层同刻消失 `overlayGoneMs=1711`，2s 后 residual=[]；**但 `mainForegroundMs=-1`**：15s 观察内主窗 `visible=True icon=False enabled=True`，前台却是 `DeepSeek Harness`（0x18081A），随后仅因脚本为截图主动 Activate 主窗才变前台。`mainAfter.isForeground=False`，`result.status=OBSERVED`。
- 另两轮（22:17、22:22）同样复现 `mainForegroundMs=-1`（中间有并发其他 GTBox 实例抢前台干扰，最终以带前景断言的 22:25 轮为准）。
- 根因：`ElectronHostController.OnOverlayClosed` 只做状态清理与断开 CDP，没有像 `RuntimeHostWindow`/`NativeHostWindow` 那样在关闭后调用主窗还原；`ElectronHostController.Closed` 全仓无订阅者，Electron 关闭路径也没有 `MainWindow.Activate()`。Electron 窗口退出后系统把前台交给其他程序，主窗留在后台，用户观感是“游戏关了但 GTBox 没回来”。

### 4.2 修复（最小，1 文件 +3 行）
`src\GTBox.App\ElectronHostController.cs` → `OnOverlayClosed`（所有关闭路径都汇入此：游戏自行退出/WM_CLOSE、结束游戏、关闭工具栏、覆盖层 WM_CLOSE）：
```csharp
try { Closed?.Invoke(this, EventArgs.Empty); } catch { }
// 覆盖层关闭（游戏自行退出/结束游戏/关闭工具栏/标题栏关闭）后把 GTBox 主界面还原并带回前台；
// Electron 窗口退出后系统会把焦点交给其他程序，若不主动还原，主窗会留在后台像“关不掉”。
try { NativeHostWindow.ReturnShellToFront(_overlay); } catch { }
```
复用已有 `NativeHostWindow.ReturnShellToFront`（覆盖层 Owner 即主窗；内部含 Show/还原最小化/AttachThreadInput/BringWindowToTop/SetForegroundWindow/临时 TOPMOST→NOTOPMOST，并立即 + ApplicationIdle + 300ms 重试）。未改 `MainViewModel.Runtime.cs`/`RuntimeHostView`/`NativeHostWindow`/版本号。其余修改文件均为其他并行 agent 的工作树改动，与本任务无关（`git diff --stat` 可区分）。

### 4.3 修复版真机复验（Debug `new-electron\app-fix`，均先 UIA 点「注入运行」，动作前断言我方游戏窗为前景）

| 轮次 / 证据 | 操作 | 结果 |
|---|---|---|
| `wmclose-fix`（22:49–22:50） | 向独立游戏窗 `0x400D3C` 发 WM_CLOSE | **PASS**：`gameGoneMs=1655`、`overlayGoneMs=1655`、**`mainForegroundMs=1655`**（同一时刻回到我方主窗 `0x300CE6`）；t+1655ms `fg='GTBox — 游戏翻译工作台'(GTBox)`；aliveGame=[]；再等 2s residual=[]、overlayVisible=False、main.vis=True enabled=True isForeground=True。动作后主窗截图 meanLuma=188.36 std=81.96 colors=270，OCR 含 `GTBox / 游戏工作台 / 游戏库 / 运行中… Electron`。 |
| `endgame-fix`（22:51–22:52） | 真实鼠标点开悬浮按钮（面板 430×560，UIA 文本见 `05-overlay-panel.uia.json`）→ 真实鼠标点「结束游戏」→ 确认框 `#32770 "GTBox" rect=842,482,251,179` 文本 `结束游戏进程？`，按钮 UIA 文本 `是(Y)`/`否(N)`（UIA 类型为 Pane，InvokePattern 未命中 → 用该按钮实际命令 `WM_COMMAND IDYES(6)` 回退，`sent=True`；dialogDismissedMs=772） | **PASS**：确认后 t+0ms `overlayVisible=False`、主窗已前台、alive=[48076 GPU 一瞬]；`gameGoneMs=855`、`overlayGoneMs=0`、`mainForegroundMs=0`；15.5s 观察末 aliveGame=[]、foreground=我方主窗 `0x7C0856`；再等 2s residual=[]、overlayVisible=False、main.vis=True enabled=True isForeground=True。主窗回前与游戏全退均满足。 |
| `overlay-toolbar-fix`（22:53–22:55） | 真实鼠标点开悬浮按钮 → 真实鼠标点「关闭工具栏」→ 确认框 `#32770 "GTBox" rect=740,474,455,195` 文本：`关闭后将仅断开 CDP 连接，游戏会继续运行，运行时翻译也会停止。\n\n确定关闭悬浮工具栏吗？`，按钮 `是(Y)`/`否(N)` → WM_COMMAND IDYES 回退（sent=True；dialogDismissedMs=811） | **主窗回前通过、按设计游戏继续运行**：`overlayGoneMs=0`、`mainForegroundMs=0`（fg=我方主窗 `0x310CFA`，overlayVisible=False）；15.4s 后 aliveGame 仍为 4 进程 [48004,34200,50072,50528]、CDP 仍可读、2s 后仍为这 4 个；`gameGoneMs=-1`，`result.status=OBSERVED`。这是「关闭工具栏」确认框明确写的设计（只断开 CDP，游戏继续运行，不是残留泄漏）；脚本在取证结束后清理了这 4 个进程（`leftGamePids=[]`）。**若产品要求“关闭工具栏=结束全部进程”，属于交互设计变更，不在本次最小修复范围。** |
| `overlay-wmclose-fix`（22:57–22:58，补充） | 向覆盖层窗口 `0x120E10` 发 WM_CLOSE（等价标题栏/系统关闭） | 同上设计：`overlayGoneMs=3`、`mainForegroundMs=3`、fg=主窗 `0xB0E76`；4 个 Electron 进程保持运行、CDP 仍可读；修前旧 triage 在此路径下主窗未回前（旧 H1.87.21 记录），修后回前。脚本清理后 `leftGamePids=[]`。 |

- 修复版轮次的前景断言均成立：`注入前…是我方主窗=True`、`动作前…是我方游戏窗口=True`。
- 结束游戏/关闭工具栏的确认框按钮在 UIA 中是 `Pane` 而非标准 `Button`，脚本的 UIA Invoke 未命中，改用 `PostMessage(WM_COMMAND, IDYES=6)` 触发同一个系统“是”按钮；确认框消失 772/811ms，后续动作与设计一致。这是本轮唯一的自动化回退点，不影响关闭逻辑结论。
- 测试脚本清理后 `leftGamePids=[]`；每轮结束只 `Stop-Process` 本隔离副本路径下的 `Sunmeadow Ranch.exe` 和我方 GTBox PID，不影响其他 agent 的 H 实例。

## 5. 未验 / 限制（如实）
1. **未验证真正进入游戏**：只到标题欢迎页（Continue 之前）；未点击 Continue、未验证后续玩法画面/成人内容/存档。
2. **未验证翻译注入与运行时功能**：隔离库无译文，只执行“只附加”；`window.__gtboxStats` 返回 `NO_GTBOX_STATS`；「运行时翻译」「运行时统计」「截图」按钮未验。
3. **修复尚未进 H 1.87.24 安装版/Release**：验证的是共享工作树 Debug 构建 `new-electron\app-fix`（构建时共享工作树含其他 agent 的未提交 Core/引擎改动；本任务改动仅 `ElectronHostController.cs` +3 行）。未覆盖 `H:\Game\Other\GTBox`，未改版本、未 commit/push/签名/Release。安装版 H 基线仍存在 4.1 的“关闭后主窗不回前”。
4. `--electronhosttest` 专项自测与完整 selftest 未跑（本轮只做隔离真机 GUI + dotnet build 0 error）。
5. Electron 忽略隔离 APPDATA，自行使用 `C:\Users\Administrator\AppData\Roaming\Sunmeadow Ranch`；未修改/清空该目录。
6. 并发环境：其他 agent 同时在用 H GUI，曾出现其他 GTBox 实例/对话框抢焦点导致首轮 `endgame` 确认框延后 26s 未被脚本等到（证据 `result.json` 显示对话框实为我方 PID 45000）。最终轮次通过前置 Activate/断言 + 我方覆盖层置顶重试 + 只枚举本 PID 的对话框窗口，三次有效复验（wmclose-fix/endgame-fix/overlay-toolbar-fix）输入均命中；旧轮次仅作排障过程，不计入结论。
7. “关闭工具栏/WM_CLOSE 覆盖层”按现有 UI 确认文案只断开 CDP、游戏继续运行；若要“全退”需产品改设计。其余两路（WM_CLOSE 游戏窗、结束游戏）均验证 4 进程全退、覆盖层消失、主窗回前、无残留。

## 6. 证据索引
- 基线缺陷：`docs\evidence\electron-sunmeadow\wmclose\timeline.txt`、`result.json`（`action.mainForegroundMs=-1`、`mainAfter.isForeground=false`、`gameGoneMs=1711`、`overlayGoneMs=1711`）。
- 画面/OCR：`docs\evidence\electron-sunmeadow\wmclose-fix\03-game-t02/06/12/19-printwindow.png|ocr.txt`、`03-game-t06/19-screen.png`；DOM：`06-cdp.json`、`06-cdp-late.json`。
- 修复版 WM_CLOSE：`docs\evidence\electron-sunmeadow\wmclose-fix\timeline.txt`、`result.json`（`status=PASS`）。
- 修复版结束游戏：`docs\evidence\electron-sunmeadow\endgame-fix\timeline.txt`、`result.json`、`05-confirm-dialog.*`、`05-overlay-panel.uia.json`（`status=PASS`）。
- 修复版关闭工具栏：`docs\evidence\electron-sunmeadow\overlay-toolbar-fix\`（`overlayGoneMs=0`、`mainForegroundMs=0`、4 进程按设计保留）。
- 修复版覆盖层 WM_CLOSE：`docs\evidence\electron-sunmeadow\overlay-wmclose-fix\`（`overlayGoneMs=3`、`mainForegroundMs=3`、4 进程按设计保留）。
- 工具日志：`tools\compat-electron-sunmeadow\last-{wmclose-fix,endgame-fix,overlay-toolbar-fix,overlay-wmclose-fix}.log`、`build-fix.log`。
- 代码 diff：`git diff -- src/GTBox.App/ElectronHostController.cs`（仅 +3 行）。
