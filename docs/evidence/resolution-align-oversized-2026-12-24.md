# Round65 Released H1.87.67 UTW 大于工作区「等比不越屏」真机边界：真实自改client 2304×1296 → 对齐受工作区限制等比缩放，host 1868×1080 完整在1920×1080 WorkArea内居中，area/game1852×1042 1:1 inside/centered/samePx

## 0. 结论（PASS，全部10项checks=True；未发现越出工作区/非等比拉歪/假成功；不判产品bug）

- 被测 **Released H1.87.67**：FileVersion **1.87.67.0**，ProductVersion **1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461**，mtime 2026-12-24 11:58:06，SHA256 `6F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF`；真实安装`H:\Game\Other\GTBox\GTBox.exe`；真实UTW `UTW_Gothic-Win64-Shipping.exe`；不改源码/不提交/不push/不Release；无副本/无备份/未改游戏文件或存档/无Steam；外部审计`r65-utw-oversized`，隔离GTBox data/home；只代理改动H自启自有嵌入子窗尺寸，随后恢复/正常关闭。
- **当前屏幕/WorkArea（真实System.Windows.Forms.Screen读取）**：`Screen.Bounds=0,0,1920×1080`；**`WorkingArea=0,0,1920×1080`**（本机任务栏自动隐藏/工作区等于屏；按实际，不自定假设）。
- **H normal自启UTW**：H PID?（events/summary；启动H1.87.67 release SHA6F040EF0…8EDF）；host ready t+**26295ms**；host`0x20C12`；嵌入自有子窗`0x30C24` pid**23840** cls`UnrealWindow` title`UTW_Gothic  `；初始**GetClientRect=1264×686** outer1264×686（MeasureHost1280×860 / MeasureArea1264×822 / MeasureGame1264×686）。
- **代理超大真实client**：Win32 `SetWindowPos` 仅改嵌入子窗（target2304×1296，16:9，宽>1920、高>1080）→**try1实际GetClientRect=2304×1296**，outer=2304×1296，at328,208，responding=True（MeasureState game=2304×1296）。没有改游戏文件/存档，只改自有窗口尺寸。
- **真实点H overlay`对齐游戏分辨率` clicked=True** → 实测：
  - 自改检测日志：`[12:24:14] INFO 检测到游戏自行改变分辨率：1520×825 → 2304×1296（当前窗口 2304×1296，宿主上次摆放 1264×686）→ 已刷新对齐目标，后续「对齐游戏分辨率」/Resize 按新尺寸计算。`
  - 对齐日志：**`[12:24:15] INFO 已对齐游戏分辨率：游戏 2304×1296 → 宿主窗口 1868×1080 DIP，面板 1852×1042 DIP（实际 1852×1042px），受工作区限制等比缩放`**（诚实标注受工作区限制等比缩放）。
  - **最终实际几何（Measure-State after-align + Win32 GetClientRect）**：
    - **host窗口 rect = `26,0,1868×1080`**（左26，顶0，宽1868，高1080）；
    - **HostArea rect = `34,30,1852×1042`**；
    - **game rect = `34,30,1852×1042`；gameClient = `1852×1042`；实际嵌入子窗 GetClientRect = `1852×1042`**；
    - `inside=True`、`centeredInArea=True`、**`samePx=True`（game=area 1:1像素）**、gameAspect=`1.7774`、targetAspect=`1.7778`、areaAspect=`1.7774`、aspectDiff=`0.0004`（16:9等比保持，无非等比拉歪）；
    - **`hostWithinWorkArea=True`，溢出 `L0 T0 R0 B0`，host中心相对工作区中心偏移 `0,0`，`hostCenteredWA=True`**；host 1868×1080 完整在1920×1080 WorkArea内（左右各26px留边，顶底贴合），**不越屏/不越出工作区**；
    - 按源码clamp公式算的期望 **clamped host=1868×1080 / clamped panel=1852×1042** 与实测完全命中（scale=min(1,1904/2304,1042/1296)=1042/1296→area floor=1852×1042；host=1868×1080）。
    - Responding=True；overlay仍在；无全屏/黑屏/弹框。
  - **再点对齐幂等**：clicked=True→host1=host2=`1868×1080`、area1=area2=`1852×1042`、game1=game2=`1852×1042`、child1=child2=`1852×1042`、inside/centered不变；第二次日志`[12:24:20] INFO 已对齐游戏分辨率：游戏 2304×1296 → 宿主窗口 1868×1080 DIP，面板 1852×1042 DIP（实际 1852×1042px），受工作区限制等比缩放（已在 1px 内对齐）`。
- **恢复/正常关闭**：先`SetWindowPos`把代理放大的child恢复original **GetClientRect=1264×686**（成功）；真实WM_CLOSE宿主→**sent=True；gameGoneMs=3241 / hostGoneMs=3243 / mainForegroundMs=3243；appAlive=True；residualPids=[]**；最终GTBox=0/UTW=0，无孤儿。
- **判读**：按任务“若实现clamp/等比缩放或诚实不越屏则记录pass”——实测H1.87.67 release对>工作区的真实client2304×1296：**不越出WorkArea、整窗居中、等比缩放并诚实日志说明、area/game等比且1:1、幂等、可恢复/正常关闭残0**，**PASS**；未发现越屏产品bug/假1:1/非等比拉伸。

## 1. 环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | 1.87.67.0 / prod1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461 / SHA6F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF；mtime2026-12-24 11:58:06 |
| 样本/隔离 | 真实UTW `...\UTW_Gothic-Win64-Shipping.exe`；H1.87.67 release normal自启；fresh外部`r65-utw-oversized\work\R65-UTW-2304x1296\{data,home}`；settings echo/不联网；无副本/未改游戏文件/存档；仅Win32代理自有嵌入子窗尺寸（随后恢复） |
| 脚本 | 外部`r65-utw-oversized\run-r65-utw-oversized.ps1` + `r52-common.ps1`（复用R60/R52 UTW normal runner；新增System.Windows.Forms Screen/WorkArea读取、Proxy SetWindowPos2304×1296真实GetClientRect、真实点对齐、实测clamp/等比/越WorkArea/居中/inside/centered/samePx、日志原文、幂等、恢复/关闭；小txt无大Save-Json收尾）；repo副本`tools\compat-resolution-align\run-r65-utw-oversized.ps1`、`r52-common.ps1` |
| 轻证据（repo，13文件/71,200B，无PNG/work） | `tools\compat-resolution-align\evidence\library-r65\R65-UTW-2304x1296\`：summary.txt、checks.txt、events.log、hostlog.txt、uia-host-initial/after-resize/after-align/after-align-idempotent.json、uia-overlay-before-open/before-align/before-align-idempotent/open-open.json；根`run-r65-utw-oversized-console.txt`；PNG（S-host-after-resize/after-align、S-desktop-after-resize/after-align等）仅外部audit保留 |
| 外部审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r65-utw-oversized\`（脚本/console/evidence含PNG/work隔离data/home；当前无进程） |

## 2. 过程说明/未验（如实）

- **首轮等待上限偏短**：R52原脚本maxWait=45s时首轮H启动UTW至45s尚未上屏（H日志仅到启动加载/启动前快照，脚本超时正常清理、无UTW/GTBox残；未进行任何代理/对齐，不能作为超大越屏结论）；把等待上限提高至75s后同一脚本同一样本重跑：host ready t+**26295ms**，随后完整通过。属复用脚本等待上限偏短（本次启动较慢），非超大对齐产品异常；报告/证据取最终成功轮。
- 当前环境WorkArea=Screen=1920×1080（任务栏自动隐藏/环境实际；未在带任务栏缩减高度或其它DPI/多显示器环境测）；只测UTW normal一轮、目标2304×1296；未测更大8K等/边界刚超1px；未人工逐像素目视PNG（外部保留；几何/日志/Measure-State/inside-centered-samePx为客观证据）；只代理嵌入子窗尺寸非真实游戏菜单设置，随后恢复original并正常关闭；未改游戏文件/存档；无产品bug/无自有残留/当前0。

## 3. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\resolution-align-oversized-2026-12-24.md`；外部audit同副本`...\r65-utw-oversized\resolution-align-oversized-2026-12-24.md` |
| 轻证据（repo，13文件/71,200B） | `tools\compat-resolution-align\evidence\library-r65\R65-UTW-2304x1296\`+根`run-r65-utw-oversized-console.txt` |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r65-utw-oversized\` |
| 脚本（repo副本） | `tools\compat-resolution-align\run-r65-utw-oversized.ps1`、`r52-common.ps1`（依赖外部`r42-follow-persist\v2-helpers.ps1`） |
| 相关前序 | `docs\evidence\resolution-align-dynamic-library-2026-12-24.md`（R50 UTW1024×768/1280×720）；`docs\evidence\resolution-align-dynamic-edge-2026-12-24.md`（R51）；`docs\evidence\h18766-cross-feature-regression-2026-12-24.md`（R60 UTW）；`docs\evidence\h18767-final-regression-2026-12-24.md`（R64 H1.87.67） |
| H版本 | FileVersion1.87.67.0；ProductVersion1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461；SHA2566F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF |
