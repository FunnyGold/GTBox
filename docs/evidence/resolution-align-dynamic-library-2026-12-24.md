# Round50 动态分辨率独立验收：H1.87.63 预修缺口复现 + H1.87.64 修复验收（UTW 动态改子窗客户区→点对齐）

> 本报告先记录 H1.87.63 预修 baseline 真实缺口；H1.87.64 安装后在同一文件追加修复验收结果。

## 0. 预修 baseline 结论（H1.87.63，UTW 可缩放真实样本）

- **缺口真实复现（completed 5/5 checks PASS）**：H1.87.63 normal 自启 UTW → 嵌入子窗初始 `GetClientRect=1264×686` / outer1264×686（默认follow host1280×860、area1264×822、game1264×686）→ Win32 `SetWindowPos` 仅改该嵌入子窗到 **实际 GetClientRect=1280×720**（outer1280×720，位置328,208不变，MeasureState gameClient=1280×720）→ **真实点击`对齐游戏分辨率` clicked=True** → 旧版仍按旧缓存的初始尺寸计算，返回 **host1536×863 / area1520×825 / game1520×825**（inside/centered/samePx=True；rect host192,109,1536×863；area200,139,1520×825），**不是**当前新客户区1280×720对应约host1296×758/area1280×720；主日志 `[07:29:24] INFO 已对齐游戏分辨率：游戏 1520×825 → 宿主窗口 1536×863 DIP，面板 1520×825 DIP（实际 1520×825px），1:1`。→ 旧版 `AlignHostToGameResolutionAsync` 优先旧InitialClientWidth/Height、未刷新游戏自行改后的尺寸缺口已在真实 H1.87.63 / UTW 上客观复现（证据 `gapEvidence.gapDetected=true`）。
- 测后正常关闭宿主：WM_CLOSE sent=True → gameGone **3665ms** / hostGone **3665ms** / mainForeground **2918ms**、appAliveTrue、residual=[]；最终 GTBox=0/UTW=0，无孤儿。
- WOLF 代理尝试：外部 `SetWindowPos` 4次 GetClientRect仍960×540、outer960×540（WOLF自身固定尺寸拒绝外部resize；非需求复现/非产品异常），未计入缺口证据，仅外部audit保留failed summary；WOLF真实F4切换未做（避免风险）。

## 1. 版本/环境/方法

| 项 | 实际值 |
|---|---|
| H baseline | FileVersion **1.87.63.0**，ProductVersion **1.87.63+6f1828ed75b12df11958e670d62a7c8ae7eae237**，mtime 2026-12-24 07:10:02，SHA256 `CD1A603A12C046AA48E67508064E6D8812B0A17CE4281D900A58E49C72657F91` |
| 样本/隔离 | UTW库洛真实exe `...\UTW_Gothic-Win64-Shipping.exe`，H tree内部直接自启（不经预启动/GUI外部脚本）；fresh外部`r50-dynamic-res\work\R50-Baseline-H18763-UTW\{data,home}`；settings ProviderId=echo/不联网/UpdateAutoCheck=false；无副本/无备份/未改存档/无Steam；不改源码 |
| 动态代理 | 脚本通过 `[CompatAspect.WinAspect]::Descendants(host)` 找visible嵌入自有game子窗（pid=UTW PID，class UnrealWindow）；C# Win32 `GetClientRect`/`GetWindowRect` 验证真实客户端；`SetWindowPos(child,0,0,0,targetW,targetH,SWP_NOMOVE|SWP_NOZORDER|SWP_NOACTIVATE)` 仅改子窗外框；非客户区差=0（outer=client）直接目标1280×720；等待450ms*多次读取GetClientRect验证达到；Measure-State验证state gameClient；截图 `WinProbe.Capture host` + 桌面CopyFromScreen外部PNG；真实点击 overlay `对齐游戏分辨率`（Click-OverlayAction物理点击）；读hostlog。 |
| 脚本 | 外部 `r50-dynamic-res\r50-common.ps1`、`run-r50-dynamic.ps1`（支持`-Engine UTW|WOLF -NewClientWidth -NewClientHeight -Tag [-ExpectFixed]`；`-ExpectFixed`时按目标动态expected host/area/game与log断言；基线默认验证旧尺寸）；repo副本 `tools\compat-resolution-align\r50-common.ps1`、`run-r50-dynamic.ps1`；摘要/校验/事件/hostlog纯文本避免JSON挂起；测后正常WM_CLOSE宿主结束自有Game，finally仅兜底独有H/Game并在强杀H前把子窗顶层恢复防孤儿。 |
| 轻证据（repo，baseline） | `tools\compat-resolution-align\evidence\library-r50\R50-Baseline-H18763-UTW\`（summary.txt/checks.txt/events.log/hostlog.txt/uia-host-*.json/uia-overlay-*.json；无大PNG），根`run-r50-baseline-utw-console.txt`；外部audit保留全部桌面/宿主before/after-resize/after-align PNG及failed WOLF summary。 |

## 2. H1.87.63 UTW baseline 逐步关键数字

| 步骤 | 实测 |
|---|---|
| H normal自启 | 07:28:52开始；H启动日志`[07:29:07] 已把全屏窗口降级为窗口：1536×864 @(192,108)`、`[07:29:07] 嵌入宽高比：客户区1.842，窗口1.778，启动1.778 → 按原生比例等比`、`[07:29:12] 启动加载完成：宿主已显示（UTW Kuros Room 0.5.2 (Unreal Shipping)，窗口1280×860 DIP，位置320,110）`；host ready t+15475ms host`0x160AE2` child`0x4B0A00` pid**20440** clsUnrealWindow title`UTW_Gothic  ` |
| resize前 | GetClientRect **1264×686**；GetWindowRect outer1264×686 at328,208；Measure-State host1280×860 / area1264×822 / gameClient1264×686 |
| SetWindowPos到1280×720 | 第1次即达到：**GetClientRect=1280×720**，outer1280×720，位置仍328,208；Measure-State host1280×860 / area1264×822 / **gameClient1280×720**；截图S-host-after-resize/S-desktop-after-resize |
| 真实点对齐 | overlay已展开含`对齐游戏分辨率`；`Click-OverlayAction` clicked=True（真实物理点击）；等待1700ms；Measure-State `after-align`：**host1536×863** rect192,109,1536×863；**area1520×825** rect200,139,1520×825；**gameClient1520×825**/gameOuter1520×825；inside=True/centered=True/samePx=True；child实际GetClientRect回落1520×825；hostlog原文如上`游戏1520×825→宿主窗口1536×863 DIP…1:1` |
| 缺口判定 | pre-click子窗实际client=**1280×720**；旧版对齐后host/area/child=1520×825(host1536×863)而非期望(约host1296×758/area1280×720)；`gapDetected=true`；证明旧版使用旧Initial尺寸缓存未刷新动态变化 |
| 收尾 | baseline脚本restore先写回对齐后的outer1520×825（当时脚本未保存original，非产品问题；后续脚本已修为恢复original outer）；随后真实WM_CLOSE宿主→**gameGone3665 / hostGone3665 / mainForeground2918ms**、appAliveTrue、residualPIDs=[]、最终GTBox/UTW=0，无孤儿。 |

## 3. H1.87.64 修复验收（待安装后追加）

- 计划同脚本UTW：①同比例16:9目标1280×720：确认GetClientRect实际1280×720→真实点对齐→期望新版刷新为当前客户区：area1280×720 / host1296×758 / game1280×720 inside+centered+samePx True，align日志出现新client1280×720且不再回旧1520×825；②异比例目标1024×768（4:3）：SetWindowPos使GetClientRect实际1024×768→真实点对齐→期望host1040×806 / area1024×768 / gameClient1024×768 inside+centered（无旧16:9 Fit黑边；截图留外部audit）；③恢复/正常关闭残0。若UTW异比例或16:9修复不符将如实记录并立即报lead+chona。

## 4. 未验/限制（baseline阶段）

WOLF外部SetWindowPos被固定尺寸拒绝（不计需求复现）；WOLF真实F4显示切换未做；RenPy可缩放代理未跑；未测冷启动/异DPI/多显示器/真实游戏菜单改分辨率（代理为Win32改嵌入子窗并GetClientRect证实）；baseline仅UTW1轮；修复验收见后续追加。
