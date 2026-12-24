# Round51 动态分辨率边界补测（H1.87.64）：强制重排Refresh保持新Initial / 宿主移动缩放不覆盖 / 来回切恢复旧尺寸+幂等

## 0. 结论（A/B全部PASS；C WOLF真实F4谨慎未跑）

- 被测 **H1.87.64**：FileVersion **1.87.64.0**，ProductVersion **1.87.64+ccdb3070c0f8cabddf5ed3d0da81aae83217def1**，mtime 2026-12-24 07:41:32，SHA256 `05BF0C5CC700B509ED42330A54BAA17A627E999403CA33D1BC5DE0A1B5263FEF`。真实安装H；UTW库洛真实exe normal自启；每轮fresh外部`r51-dynamic-edge\work\<tag>\{data,home}`；无副本/无备份/未改存档/无Steam；不改产品源码。
- **A1 强制重排入口先Refresh保留新Initial：completed 5/5 PASS**（`R51-A1-UTW`，08:05:56–08:06:36；H1.87.64；child`0xA60984` pid7412，初始client1264×686）：
  - SetWindowPos仅改嵌入子窗→实际GetClientRect **1024×768**（MeasureState game1024×768）。
  - **先真实点悬浮`强制重排`** clicked=True → 1.3s后实际嵌入child被按当前面板1264×822以新4:3比例fit为 **1096×822，aspect=1.333**（1096/822=4/3），host仍default1280×860/area1264×822/game1096×822。**日志原文**：`[08:06:23] INFO 检测到游戏自行改变分辨率：1520×825 → 1024×768（当前窗口 1024×768，宿主上次摆放 1264×686）→ 已刷新对齐目标，后续「对齐游戏分辨率」/Resize 按新尺寸计算。` → 证明强制重排前Refresh入口已捕获自改并更新新Initial/GameAspect，未被重排覆盖。
  - **再真实点`对齐游戏分辨率`** clicked=True → **host1040×806 rect440,137,1040×806 / area1024×768 rect448,167,1024×768 / gameClient1024×768（actualChild1024×768）**，inside=True/centered=True/samePx=True；日志`[08:06:27] INFO 已对齐游戏分辨率：游戏 1024×768 → 宿主窗口 1040×806 DIP，面板 1024×768 DIP（实际 1024×768px），1:1`。注：首轮我脚本误将“强制重排”期望child client仍保持1024×768而误判False；实际强制重排正常按新4:3比例fit1096×822（反而证明新GameAspect/Initial已生效），已按lead说明改断言为afterRelayout aspect≈4/3+Refresh日志+随后对齐1040×806/1024×768成功，重跑clean 5/5；非产品bug。
  - 恢复原child client1264×686（original）→真实WM_CLOSE宿主→gameGone **2894ms** / hostGone **2896ms** / mainForeground **2896ms**、appAliveTrue、residual=[]；最终GTBox0/UTW0。
- **A2 宿主移动/缩放后仍按新Initial对齐：completed 6/6 PASS**（`R51-A2-UTW`，08:04:35–08:05:20；child`0x5D08A2` pid14928，初始1264×686）：
  - SetWindowPos child→实际GetClientRect **1280×720**（MeasureGame1280×720）→真实点对齐→**host1296×758 / area1280×720 / gameClient1280×720** inside/centered/samePx True（host rect312,161,1296×758；area320,191,1280×720）；日志`[08:05:04] 已对齐游戏分辨率：游戏 1280×720 → 宿主窗口 1296×758 DIP，面板 1280×720 DIP（实际 1280×720px），1:1`。
  - **Win32 SetWindowPos仅改宿主顶层窗口**到 (250,80)、1200×800 触发ResizeSessionToHost：实际host rect250,80,1200×800 / area1184×762 / **child被H等比fit缩放到1184×666**（MeasureGame1184×666，actualChild1184×666）——证明宿主缩放确实执行。
  - ☞ **再真实点`对齐游戏分辨率`** clicked=True → **仍按已刷新Initial 1280×720：host1296×758 / area1280×720 / gameClient1280×720（actualChild1280×720）** inside/centered/samePx True；日志两次均`游戏 1280×720 → 宿主窗口 1296×758 DIP，面板 1280×720 DIP…1:1`（`[08:05:04]`与`[08:05:11]`）；宿主临时scale到1184×666未覆盖新Initial。
  - 恢复original client1264×686→真实WM_CLOSE→gameGone **3260ms** / hostGone **3262ms** / mainForeground **3262ms**、appAliveTrue、residual=[]；最终0。
- **B 来回切1024×768→对齐→改回1264×686→对齐跟随+幂等：completed 6/6 PASS**（`R51-B-UTW`，08:06:36–08:07:20；child`0x3E0ADA` pid5352，初始1264×686）：
  - 自改child→实际GetClientRect **1024×768**→真实点对齐→**host1040×806 / area1024×768 / game1024×768** inside/centered/samePx True；日志`[08:07:04] 游戏1024×768→宿主窗口1040×806 DIP，面板1024×768 DIP…1:1`。
  - **再自改回1264×686**→实际GetClientRect **1264×686**（MeasureGame1264×686）→真实点对齐→**host1280×724 rect320,178,1280×724 / area1264×686 rect328,208,1264×686 / gameClient1264×686（actualChild1264×686）** inside/centered/samePx True；日志`[08:07:09] 已对齐游戏分辨率：游戏 1264×686 → 宿主窗口 1280×724 DIP，面板 1264×686 DIP（实际 1264×686px），1:1`；证明检测到自改从1024×768切回旧1264×686并跟随回到host1280×724。
  - **再次点对齐幂等** clicked=True→host仍1280×724 / area1264×686 / game1264×686 / actualChild1264×686 inside/centered/samePx True（与前一模一样，无漂移）。
  - 恢复original1264×686（已相同）→真实WM_CLOSE→gameGone **3092ms** / hostGone **3093ms** / mainForeground **3093ms**、appAliveTrue、residual=[]；最终0。
- **C WOLF真实F4 Change Display：未跑（如实列未验）**。按任务谨慎原则，WOLF F4可能切换独占全屏/写显示或分辨率持久设置，本轮不强行发送；WOLF固定尺寸外部SetWindowPos代理在R50已证实被拒绝且非需求复现；WOLF正常对齐回归已在R50 H1.87.64通过（976×578/960×540）。本轮动态边界证据均来自UTW真实可缩放代理（Win32改child/GetClientRect/真实UIA点击/Measure-State/主日志）。

## 1. 环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | H1.87.64.0 / prod1.87.64+ccdb3070c0f8cabddf5ed3d0da81aae83217def1 / SHA05BF0C5C…FEF；各summary记录 |
| 代理/方法 | UTW normal自启H1.87.64→等待宿主上屏/嵌入自有UnrealWindow→GetClientRect/GetWindowRect；C# Win32 `SetWindowPos`仅改child外框（outer=client）达到1024×768 /1280×720 /1264×686，每步读GetClientRect+Measure-State确认；真实物理点击overlay`强制重排`/`对齐游戏分辨率`（Click-OverlayAction）；A2用Win32 `SetWindowPos(host,0,250,80,1200,800)`移动/缩放宿主触发ResizeSessionToHost并读实际host/area/child缩放结果；每步保存state-*.json与UIA；读hostlog原文；恢复original child client/outer→真实WM_CLOSE宿主→校验gameGone/hostGone/mainForeground/appAlive/resid0；脚本finally仅兜底自有H/Game并先恢复子窗顶层防孤儿。 |
| 脚本 | 外部`r51-dynamic-edge\r51-common.ps1`、`run-r51-edge.ps1`（`-Case A1|A2|B`；短分步、嵌步骤硬超时、检查/清理分离、纯文本summary）；repo副本`tools\compat-resolution-align\r51-common.ps1`、`run-r51-edge.ps1` |
| 轻证据（repo，44文件/232,932B，无PNG/work） | `tools\compat-resolution-align\evidence\library-r51\`：`R51-A1-UTW\`（12文件，summary.txt/checks/events.log/hostlog.txt/state-*.json/uia等）；`R51-A2-UTW\`（14文件）；`R51-B-UTW\`（15文件）；根`run-r51-a1-console.txt`、`run-r51-a2-console.txt`、`run-r51-b-console.txt`；无大PNG |
| 外部审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r51-dynamic-edge\`（脚本/证据/console/work已清）；最终各轮summary均completed无bad；最终GTBox=0/UTW=0/Game=0 |

## 2. 未验/限制（如实）

- C可选WOLF真实F4未跑（风险/可能持久设置，谨慎跳过）；WOLF动态外部代理不可行（固定尺寸拒绝，R50已记录）；RenPy可缩放代理本轮未跑；未测FitTimer延迟触发、真实鼠标拖拽边框（以Win32移动/缩放host触发同一ResizeSessionToHost事件等价验证）、异DPI/多显示器/cold、真实游戏菜单改分辨率（代理为Win32改嵌入子窗并GetClientRect证实）；未逐像素目视截图（R51脚本未额外截图，几何/日志/Measure-State为客观证明）；A1首轮脚本断言错误已修正重跑，产品无异常；无产品残留/无孤儿清理完成。

## 3. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\resolution-align-dynamic-edge-2026-12-24.md`；外部audit同副本`...\r51-dynamic-edge\resolution-align-dynamic-edge-2026-12-24.md` |
| 轻证据（repo，44文件/232,932B） | `tools\compat-resolution-align\evidence\library-r51\`：`R51-A1-UTW\`、`R51-A2-UTW\`、`R51-B-UTW\`、3份console |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r51-dynamic-edge\`（脚本/证据/console） |
| 脚本（repo副本） | `tools\compat-resolution-align\r51-common.ps1`、`run-r51-edge.ps1`（依赖外部`r42-follow-persist\v2-helpers.ps1`） |
| 相关报告 | `docs\evidence\resolution-align-dynamic-library-2026-12-24.md`（R50 H1.87.63缺口/H1.87.64 16:9/4:3修复/WOLF回归）；`docs\evidence\resolution-align-dynamic-risk-2026-12-24.md`（chona风险分析） |
| H版本 | 1.87.64.0 / prod1.87.64+ccdb3070c0f8cabddf5ed3d0da81aae83217def1 / SHA25605BF0C5CC700B509ED42330A54BAA17A627E999403CA33D1BC5DE0A1B5263FEF |
