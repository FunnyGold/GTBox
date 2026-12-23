# Round50 动态分辨率独立验收：H1.87.63 预修缺口真实复现 + H1.87.64 修复通过（UTW 动态改子窗客户区→真实点对齐）

## 0. 最终结论（缺口已真实复现且已修复验证通过；未发现产品残留异常）

- **预修 H1.87.63 baseline 缺口复现（UTW，completed 5/5 checks PASS）**：normal自启→默认follow host1280×860/area1264×822/game1264×686→Win32 `SetWindowPos` 仅改嵌入子窗使 **GetClientRect实际=1280×720**（outer1280×720，Measure-State gameClient1280×720）→真实点击`对齐游戏分辨率` clicked=True→**旧版仍按旧缓存返回 host1536×863 / area1520×825 / game1520×825**（inside/centered/samePx=True；rect host192,109,1536×863；area200,139,1520×825）；日志`[07:29:24] 已对齐游戏分辨率：游戏 1520×825 → 宿主窗口 1536×863 DIP，面板 1520×825 DIP（实际 1520×825px），1:1`。点击前实际client已1280×720，旧版未刷新→缺口客观复现（`gapDetected=true`）。
- **修复 H1.87.64 UTW同比例1280×720：completed 5/5 PASS**：初始client1264×686→SetWindowPos→**GetClientRect实际1280×720**→真实点对齐→**host1296×758 / area1280×720 / gameClient1280×720（outer1280×720）inside=True centered=True samePx=True**；日志`[07:51:46] 已对齐游戏分辨率：游戏 1280×720 → 宿主窗口 1296×758 DIP，面板 1280×720 DIP（实际 1280×720px），1:1`；不再回旧1520×825；恢复child client回到original **1264×686** 成功；正常WM_CLOSE→**gameGone2903 / hostGone2905 / mainForeground2905ms**、appAliveTrue、residual=[]。
- **修复 H1.87.64 UTW异比例1024×768（4:3）：completed 5/5 PASS（must-fix GameAspect刷新验证）**：初始1264×686→SetWindowPos→**GetClientRect实际1024×768**→真实点对齐→**host1040×806 / area1024×768 / gameClient1024×768（outer1024×768）inside=True centered=True samePx=True**；日志`[07:52:26] 已对齐游戏分辨率：游戏 1024×768 → 宿主窗口 1040×806 DIP，面板 1024×768 DIP（实际 1024×768px），1:1`；`fixedGeometryOK=True/logMentionsNew=True`；恢复original1264×686成功；正常关闭→**gameGone3057 / hostGone3059 / mainForeground3059ms**、appAliveTrue、residual=[]。H自身实际几何/日志确认真1:1且game=area 1024×768 inside/centered（异比例不沿用旧16:9 Fit；外部audit有`S-desktop-before-resize/after-resize/after-align`与`S-host-after-align`截图供目视，无模型像素分析）。
- **修复 H1.87.64 WOLF普通对齐回归：completed 7/7 checks PASS**：normal自启加载窗/上屏正常→overlay→真实点对齐→**host976×578 / area960×540 / game960×540** inside/centered/samePx=True；关闭gameGone1028/hostGone1028/mainFg636ms/appAliveTrue/residual0。注：本轮`logTimeoutHit=True`（WOLF本次warm上屏较慢，触发了设计内12s就绪等待超时兜底后仍正常显示/对齐/关闭），不是动态修复回归。

## 1. 版本/环境/脚本

| 项 | 实际值 |
|---|---|
| H baseline | FileVersion **1.87.63.0** / prod **1.87.63+6f1828ed75b12df11958e670d62a7c8ae7eae237** / mtime 2026-12-24 07:10:02 / SHA256 `CD1A603A12C046AA48E67508064E6D8812B0A17CE4281D900A58E49C72657F91` |
| H fixed | FileVersion **1.87.64.0** / prod **1.87.64+ccdb3070c0f8cabddf5ed3d0da81aae83217def1** / mtime 2026-12-24 07:41:32 / SHA256 `05BF0C5CC700B509ED42330A54BAA17A627E999403CA33D1BC5DE0A1B5263FEF` |
| 样本/隔离 | 真实UTW库洛exe `...\UTW_Gothic-Win64-Shipping.exe`；H tree内直接normal自启；每轮fresh外部`r50-dynamic-res\work\<tag>\{data,home}`；settings ProviderId=echo/不联网/UpdateAutoCheck=false；无副本/无备份/未改存档/无Steam；不改产品源码 |
| 动态代理方法 | 自启到宿主上屏/嵌入自有game子窗（UnrealWindow，同UTW PID）；C# Win32 `GetClientRect/GetWindowRect`；仅对子窗`SetWindowPos(child,0,0,0,targetW,targetH,SWP_NOMOVE|SWP_NOZORDER|SWP_NOACTIVATE)`改外框（UTW outer=client，extra0）；多次/即时读GetClientRect确认实际达到目标；Measure-State确认gameClient；截图`WinProbe.Capture host`+桌面CopyFromScreen外部PNG；真实物理点击overlay`对齐游戏分辨率`（Click-OverlayAction）；读hostlog；之后恢复original outer/client、真实WM_CLOSE宿主结束自有Game并校验残0。 |
| 脚本 | 外部`r50-dynamic-res\r50-common.ps1`、`run-r50-dynamic.ps1`（支持 `-Engine UTW -NewClientWidth -NewClientHeight -Tag [-ExpectFixed]`；fixed按目标断言host/area/game/inside/centered/samePx/log；baseline默认记录旧尺寸gap）；repo副本`tools\compat-resolution-align\r50-common.ps1`、`run-r50-dynamic.ps1`；纯文本summary/checks/events避免JSON挂起；检查与清理分离，finally仅在必要时兜底并先恢复子窗顶层防孤儿；WOLF回归复用`r46-multiengine\run-multiengine-r46.ps1 -Mode Success -Engine WOLF -Round 9`。 |
| 轻证据（repo） | `tools\compat-resolution-align\evidence\library-r50\`（**/223,727B，无PNG/work**）：`R50-Baseline-H18763-UTW`（10文件）、`R50-Fixed-H18764-UTW-1280x720`（10）、`R50-Fixed-H18764-UTW-1024x768`（11）、`Success-WOLF-r9`（10文件，来自r46 Success WOLF回归）；各summary.txt/checks.txt/events.log/hostlog.txt/state*/uia；根`run-r50-baseline-utw-console.txt`、`run-r50-fixed-utw-1280x720-console.txt`、`run-r50-fixed-utw-1024x768-console.txt`、`run-r50-wolf-normal-regress-console.txt`；外部audit保留所有桌面/宿主PNG及failed WOLF固定尺寸代理轮（不计产品）。 |

## 2. 修复前后UTW动态对比

| 轮次 | 初始client | 点击对齐前实际GetClientRect（MeasureState game） | 真实点对齐后host | 对齐后area / gameClient | 对齐日志（关键） | 判定 |
|---|---|---|---|---|---|---|
| **H1.87.63 baseline**（R50-Baseline-H18763-UTW；child0x4B0A00 pid20440；child初始outer1264×686 at328,208） | 1264×686 | **1280×720**（SetWindowPos第1次即达到，outer1280×720；MeasureState game1280×720） | **1536×863** rect192,109,1536×863 | **1520×825 / 1520×825**（inside/centered/samePx True） | `[07:29:24] 游戏 1520×825 → 宿主窗口 1536×863 DIP，面板 1520×825 DIP（实际 1520×825px），1:1` | **旧版未刷新，缺口复现**（期望新约area1280×720/host1296×758；仍回旧缓存1520×825） |
| **H1.87.64 fixed 16:9 1280×720**（R50-Fixed-H18764-UTW-1280x720；child0x6C0A36 pid4108；初始outer1264×686 at328,208） | 1264×686 | **1280×720**（outer1280×720；MeasureState game1280×720） | **1296×758** rect312,161,1296×758 | **1280×720 / 1280×720**（outer1280×720；inside/centered/samePx True） | `[07:51:46] 游戏 1280×720 → 宿主窗口 1296×758 DIP，面板 1280×720 DIP（实际 1280×720px），1:1` | **PASS**（fixedGeometryOK=True/fixedLogMentionsNew=True；oldHostMatch=False） |
| **H1.87.64 fixed 4:3 1024×768**（R50-Fixed-H18764-UTW-1024x768；child0x160B86 pid8668；初始outer1264×686 at328,208） | 1264×686 | **1024×768**（outer1024×768；MeasureState game1024×768） | **1040×806** rect440,137,1040×806 | **1024×768 / 1024×768**（outer1024×768；inside/centered/samePx True） | `[07:52:26] 游戏 1024×768 → 宿主窗口 1040×806 DIP，面板 1024×768 DIP（实际 1024×768px），1:1` | **PASS must-fix**（GameAspect已刷新；真实1:1无旧16:9 Fit黑边，fixedGeometryOK=True/logNew=True） |

- 收尾恢复/关闭：H1.87.63 baseline：脚本旧restore先写回对齐后outer1520×825（非产品，后脚本已修保存original）；随后真实WM_CLOSE→gameGone3665/hostGone3665/mainFg2918/appAliveTrue/resid0。H1.87.64 fixed两轮均恢复child **1264×686=original** 成功→真实WM_CLOSE→1280×720轮gameGone2903/hostGone2905/mainFg2905；1024×768轮gameGone3057/hostGone3059/mainFg3059；均appAliveTrue/residual[]；最终GTBox=0/UTW=0，无孤儿。
- 证据文件对应：各轮`summary.txt`的`gapEvidence.fixedGeometryOK`/`fixedLogMentionsNewClient`/`alignState`/`alignLogLines`/`closeHost`/`cleanup`；hostlog.txt原文；state-before/resized/after-align.json；uia宿主/overlay；外部audit PNG：`S-desktop-before-resize.png`、`S-desktop-after-resize.png`、`S-desktop-after-align.png`、`S-host-before-resize.png`、`S-host-after-resize.png`、`S-host-after-align.png`。

## 3. H1.87.64 WOLF普通对齐回归（防破坏默认）

- 复用R46脚本Success WOLF Round9（tag `Success-WOLF-r9`）：H1.87.64 normal自启，加载窗first1025ms、阶段1025启动@30→6790等待就绪@80→7860等待完成启动@81，host首上屏19662ms/loadingClosed19044ms（先隐藏618ms），overlay含结束游戏；真实点对齐→**host976×578 / area960×540 / game960×540**（rect472,251,976×578/area480,281,960×540）inside/centered/samePx=True；关闭**gameGone1028/hostGone1028/mainFg636ms**、appAliveTrue、residual0。7/7 checks PASS。
- 注：`logTimeoutHit=True`，WOLF本次warm启动较慢触发设计内12s就绪等待超时兜底（H日志如实按当前窗口显示），非动态修复回归；仍正常对齐/关闭残0。

## 4. 未验/限制

- WOLF自身固定尺寸拒绝外部SetWindowPos（4次GetClientRect仍960×540，outer960×540；非需求复现/非产品异常），WOLF真实F4/游戏菜单显示切换未做；故动态缺口与修复主证为UTW代理（真实Win32改嵌入子窗、GetClientRect客观达到目标）；RenPy可缩放代理未跑。
- 可选目标1024×576（host1040×614）未跑；可选的同轮再次对齐幂等、宿主resize/强制重排后保持新Initial、恢复旧client后再对齐到旧尺寸未单独跑；未测真实cold/多DPI/多显示器/真实游戏菜单改分辨率；未做模型逐像素截图分析（几何/日志/Measure-State/inside-centered-samePx为客观证明，外部PNG可供目视）。
- 修复轮初次运行因脚本log写入`-join`括号错误报错（非产品，未执行对齐判定）；修脚本后重跑两目标全部completed；此前failed summaries已被同tag成功重跑覆盖，外部audit保留最终clean证据。无产品异常/无自有残留。

## 5. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\resolution-align-dynamic-library-2026-12-24.md`；外部audit同副本`...\r50-dynamic-res\resolution-align-dynamic-library-2026-12-24.md` |
| 轻证据（repo，/223,727B） | `tools\compat-resolution-align\evidence\library-r50\`：`R50-Baseline-H18763-UTW\`、`R50-Fixed-H18764-UTW-1280x720\`、`R50-Fixed-H18764-UTW-1024x768\`、`Success-WOLF-r9\`；根4份console；无大PNG |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r50-dynamic-res\`（脚本/最终证据/console/全部PNG；WOLF固定尺寸失败代理summary仅外部保留） |
| 脚本（repo副本） | `tools\compat-resolution-align\r50-common.ps1`、`run-r50-dynamic.ps1`（外部同版；依赖外部`r42-follow-persist\v2-helpers.ps1`）；WOLF回归`run-multiengine-r46.ps1` |
| 相关文档 | chona风险报告`docs\evidence\resolution-align-dynamic-risk-2026-12-24.md`；前序对齐/加载报告`resolution-align-follow-persist-library-2026-12-24.md`等 |
| H版本 | H1.87.63 SHA256 CD1A603A12C046AA48E67508064E6D8812B0A17CE4281D900A58E49C72657F91；H1.87.64 SHA256 05BF0C5CC700B509ED42330A54BAA17A627E999403CA33D1BC5DE0A1B5263FEF |
