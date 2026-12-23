# Round41 准备：悬浮栏「对齐游戏分辨率」独立重复测试方案（未启动GUI，待新构建）

## 0. 状态与范围
- 仅只读检查了 H 安装版/HEAD/悬浮栏源码与历史 WOLF/UTW runner；**本准备阶段未启动任何 GTBox/游戏/真实GUI**，未改 repo/模板/真实库/无副本无备份。
- 当前 H 安装版 `1.87.56.0`（`1.87.56+aeb73ab5…`），HEAD `f3a2ba32` 仅需求记录（尚未实现）；`ConstructivistOverlayRunView.xaml` 目前无「对齐游戏分辨率」动作。等 lead 构建安装新版本后，再对**真实安装版H**按本脚本/矩阵执行并写实测报告。
- 脚本/大证据均在外部：`H:\File\DeepSeek\gtbox-audit-20261224\r41-resolution-align\run-resolution-align-r41.ps1`、`evidence\`、`work\`；轻量报告/证据完成后交 lead 收 repo；不写 repo 脚本、不改真实库/无副本无备份。

## 1. 样本与重复次数（至少3次暖启动/引擎）
| 引擎 | 真实exe（直接运行，无副本） | 预期原生/对齐基线 | 重复 |
|---|---|---|---|
| WOLF RPG Editor 2.23（fixed 960×540） | `E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe` | 960×540（历史已知，脚本同时独立抓取嵌入前第一顶层client作nativeRef） | 连续3轮暖启动（每轮全新隔离data/home，自有H/游戏进程） |
| UTW Gothic 库洛的房间（Unreal Shipping，warm） | `E:\Other\Game\魔女的侵袭\库洛的房间\PC\UTW_Gothic_KurosRoom_Ver_0_5_2\UTW_Gothic\Binaries\Win64\UTW_Gothic-Win64-Shipping.exe` | 原生以脚本实测嵌入前第一顶层client为准（旧库洛为1536×864级；不预设写死，记录实测+1:1几何） | 连续3轮暖启动（可能首轮偏冷，如实计入并注明启动/嵌入耗时；超时>15min无法嵌/对齐则如实未验） |

数据隔离：每轮 fresh `work\<engine>-r<n>\data`（backups/covers/games/logs/projects/save-backups/save-edits/tmp；settings：ProviderId echo/不联网/UpdateAutoCheck false/Embeds默认/Overlay skip guide）与独立 `home`（APPDATA/LOCALAPPDATA/TEMP/TMP/USERPROFILE）；library单条指向真实exe（EngineId=generic，RootDir=WOLF游戏根/UTW Binaries\Win64）。不复制游戏、不备份/不改存档/不写真实H data或模板。

## 2. 每轮真实流程（脚本实现）
1. **启动前空档检查**：阻塞等待 `GTBox.exe=0` 且目标引擎Game/UTW进程=0（默认WaitFreeSec=90s；开始前另行Get-Process确认；有chona/lead占用先等/消息，不自启并发）。
2. 启动真实H安装版（只读exe；记录FileVersion/ProductVersion/SHA256、PID、主窗hwnd）→等待主窗→真实UIA点「注入运行」→记录点击成功/时间。
3. 等待真实游戏进程PID出现；**100ms轮询捕获嵌入前第一顶层游戏窗口（rect/client/DIP/DPI）作 `nativeRef`**；继续等待嵌入完成（host窗口title `GTBox · *` 的 WinAspect 子孙出现该游戏PID、可见且rect>150×100；Static宿主区出现）并等嵌入稳定（WOLF默认1.8s/UTW2.4s，可调；嵌入超时WOLF45s/UTW60s）。
4. **对齐前基线测量** `pre-align`。
5. **UIA展开悬浮GT按钮**：找 H PID可见顶层窗口 title `GTBox 覆盖层`；若未展开，物理点击其中心（或UIA按钮若可Invoke）→等待→读取UIA全部names/rects存 `uia-overlay-open.json`→定位并真实物理点击 **「对齐游戏分辨率」**（默认精确名称，参数`-AlignText`可改；若名称带省略号/菜单差异，脚本回退匹配含`对齐`且含`分辨率`的唯一可见项并记录实际名称；若不存在则报错并保存overlay UIA供定位）。等待`-AlignSettleMs`默认1500ms。
6. **对齐后测量** `post-align-1`；再次点「对齐游戏分辨率」→等→`post-align-2`（幂等/不越对齐越小）。
7. **状态切换后再对齐**：
   - `强制重排`：悬浮栏展开→点`强制重排`→等1.5s→测量`after-force-relayout`→再点`对齐游戏分辨率`→等→`post-relayout-align`。
   - `重新嵌入`：悬浮栏展开→点`脱离窗口`（或`脱离`）→等1.6s→`detached`→点`重新嵌入`→等2.6s→`reembedded`→再点`对齐游戏分辨率`→等→`post-reembed-align`。
   - `拖宿主后再对齐`：用Win32 SetWindowPos将宿主窗口移动偏移（默认+80,+50或到指定位置，保持尺寸；记录动作/前后rect）模拟拖动→`moved`→点`对齐游戏分辨率`→等→`post-move-align`（验证重新居中回原生1:1）。
   - 每步保存完整测量/截图；失败则保留证据并按lead要求报bug。
8. **关闭验证**：对宿主窗口 `WinProbe.CloseWindow(hostHwnd)`（真实WM_CLOSE，不Swap直接杀）→观察 gameGoneMs/hostGoneMs/mainForegroundMs（主窗回前前台ownPid）、旧host窗口消失、H主进程存活、游戏残留0；若超时仅在取证后finally清理本轮自有H/Game PID（绝不动其它进程）。重复3轮。

## 3. 每次测量采集字段（写入每轮 result.json）
- **Host窗口**：hwnd/title/class、`GetWindowRect`物理L/T/W/H、`GetClientRect`客户区、`ClientToScreen`原点、`GetDpiForWindow`、窗口总尺寸DIP=W*96/dpi、位置/中心、IsZoomed、工作区(SystemParametersInfo/WinForms)物理rect、host中心相对工作区中心delta、host是否完全在工作区内。
- **HostArea（内嵌游戏区域）**：Win32子窗口 Static（HWND host）的物理rect（主来源；旧宿主HostArea内容即Static）；同时尝试UIA元素 AutomationId/Name含`HostArea`的物理rect（新实现若暴露则记录两套）；保存HostArea物理W/H、DIP W/H、相对host的边距。
- **游戏窗**：真实游戏PID；嵌入子窗 hwnd/class/title/parent/topLevel/style；`GetWindowRect`物理L/T/W/H；`GetClientRect`物理W/H及ClientToScreen；DIP/DPI；`insideHostArea`/`centeredInHostArea`（rel L/T/R/B，居中容差±2px）；`winAspect`/`clientAspect`；是否仍是嵌入子窗口。
- **1:1/不拉伸判据**（脚本自动计算）：
  - `nativeRef.client`（嵌入前第一顶层窗口client）若获取到：`postAlign.gameClient == nativeRef.client`（±1px，游戏原生像素未被强行改）；
  - `postAlign.hostAreaPhysicalW/H == postAlign.gameClientW/H`（±1px）→宿主游戏区域与游戏实际像素1:1；
  - `postAlign.gameClientAspect == nativeRef.aspect`（±0.002）且与WOLF已知960×540/UTW实测native一致；
  - `postAlign.gameEmbeddedInsideHostArea` true且居中；`hostWindowFitsWorkArea`（若原生>工作区按设计等比缩小并记录比例）；
  - 幂等：两次对齐/重排后对齐/重嵌后对齐/拖宿主后对齐的hostArea与gameClient尺寸一致、不持续漂移；host居中/delta稳定；
  - 画面：对嵌入游戏区域 `WinProbe.CaptureWindowRect`保存外部PNG→`WinProbe.Stats`（meanLuma/stdLuma/darkRatio/distinctColors）与pre-align对比（只作非黑/同内容辅助；几何1:1为主，不把像素/OCR当拉伸证明）；不人工目视，脚本输出像素统计供参考。
- **DIP/DPI**：记录DpiForWindow/Host DPI；物理与DIP两套；如系统为96dpi，二分相等注明；若120/144dpi环境记录实际DIP尺寸（W*96/dpi）。
- **日志**：捕获隔离data\logs\gtbox-*.log（每轮复制到evidence `<engine>-r<n>\host-final.log`），记录嵌入宽高比/对齐/重排/重嵌/对齐动作相关日志原文、错误/warning行；记录H/Game响应 CPU/WS/线程/Responding。
- **关闭**：gameGoneMs/hostGoneMs/mainForegroundMs/returnedToMain/foregroundAfter ownPid/oldHostWindowsAlive/residualGameProcesses/finally清理记录；残留/H/Game最终进程0。
- **整体结果**：root `matrix-summary.json` + `matrix-summary.txt`：引擎×轮次×每阶段pass/fail/实际关键数字；任何失败标FAIL不掩盖；如某阶段无控件/超时附overlay UIA names和日志原文。

## 4. 主要风险/待确认（等新build后实际按UI调整）
- 当前源码尚无该功能；新实现可见名称/结构可能为按钮或两模式菜单，脚本已参数化`-AlignText`并保存overlay UIA names，实际首轮如名称微调只需传参/外部脚本修改（不写repo）。
- UTW原生分辨率/是否大于工作区需实测；若>工作区，按设计等比缩到工作区内并记录缩比；不能把它判成1:1绝对失败而要先读实际UI模式/规格。
- WOLF固定960×540：预期对齐后HostArea=960×540且游戏client保持960×540（warm初始嵌入前顶层client应960×540）；宿主总窗可能含侧栏/边框大于960×540，脚本如实记录不误判为游戏画面拉伸。
- 多显示器/DPI>100%/动态改分辨率/记忆跨重启等需另测（本准备阶段先覆盖指定5项+2引擎各3轮暖启动；可后续扩展）。

## 5. lead/chona确认的语义（2026-12-24 00:5x，仍待新build；本阶段未启动GUI）
- **入口**：新动作在悬浮GT展开后的运行页动作按钮区；可见文本精确 **「对齐游戏分辨率」**；Border+TextBlock，无额外AutomationId，用现有悬浮栏 UIA 名称中心物理 RealClick；**无子菜单、单次点击即触发**。脚本中第二次点击仅作为幂等复测（非激活所需）。
- **范围**：本轮仅一键动作；**没有「恢复跟随宿主/取消对齐」按钮；未实现持久化跟随模式/按游戏记忆**——报告须如实注明未实现/未验，不把本脚本当成模式切换/记忆验证。
- **WOLF 预期**：对齐后 HostArea 物理≈嵌入前 nativeRef.client（960×540）；宿主总窗 **976×578 DIP @100%**，边框 **16×38 DIP**，侧栏收起。脚本 check `host-total-border-plus-area-DIP`（Host总窗DIP − HostAreaDIP =16×38，容差2.5DIP）；HostArea = 游戏client=960×540（±1px）；宿主总窗在workarea居中。
- **UTW 预期**：以脚本捕获的嵌入前实际客户区为准（可能约1520×825或1536×864，取决于全屏降级后的窗口客户区）；若原生超过当前显示器工作区，允许按设计等比缩并提示「受工作区限制等比缩放」：脚本 `Get-ClampExpected` 根据 nativeRef 与可用区（workarea减16×38 DIP）判断，clamp 时改用 `hostArea-clamp-fits-workarea-aspect`、`gameClient-native-or-proportional-clamp`、`hostArea-gameClient-clamped-consistency` 等宽松但保持aspect/≤availability/居中不越界的判据，并要求日志含「受工作区限制」；非 clamp 仍严格1:1。
- **日志**：对齐日志输出 `已对齐游戏分辨率…面板…实际…px，1:1` 或 `受工作区限制…`；脚本从隔离data\logs读取并写入 `alignmentLogLines`，新增 check `align-log-emitted`（至少1条对齐日志；clampFinal时须含受工作区限制），同时保留完整host日志拷贝供报告引用原文。
- **状态**：以上语义在新版1.87.57安装通知前仅写准备，不启动真实GUI；本阶段继续冻结repo（只写外部audit）。
