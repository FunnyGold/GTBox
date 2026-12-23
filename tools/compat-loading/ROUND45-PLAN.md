# Round45 准备：需求③可取消嵌入启动加载窗口独立重复测试计划（H1.87.60，未安装；当前不启动GUI）

## 状态
- 当前H安装1.87.59（mtime03:49:52），HEAD a75b4200；源码尚无加载窗实现/`GTBOX_LOADING_*`；chona正实现task-223。等lead构建安装1.87.60后通知再实跑。
- 本阶段只写外部audit `H:\File\DeepSeek\gtbox-audit-20261224\r45-startup-loading\`（计划/脚本/输出），不改产品/源/模板/真实库/存档；无副本/无额外备份/无Steam；一次只一个H；最终轻报告/证据交lead收 `docs\evidence\startup-loading-h18760-2026-12-24.md` + `tools\compat-loading\evidence\library-r45\`。

## 真实测试矩阵（安装后）
### A 正常成功加载（WOLF≥3轮，UTW≥2轮；每轮fresh独立data/home）
- H点`注入运行`后高频采样（~60-100ms）可见顶层窗/UIA/矩形：
  - 预期加载窗标题含`启动加载`/`GTBox · 启动加载`，UIA含 `LoadingStageText`、`LoadingProgress`、`LoadingCancelButton`（取消启动/取消）；**加载窗可见在屏幕内**时 NativeHost `GTBox · <game>` **不得出现在屏幕工作区**（允许离屏/隐藏但不可见黑框/不可见未完成宿主）；GTBox主窗正常可见非黑框；保存加载窗截图（外部PNG，轻证据不复制）与时间线。
  - 阶段文字/进度真实变化（准备运行时→启动游戏并等待主窗口→嵌入游戏窗口→等待启动就绪→显示宿主）；记录首次可见时间、每阶段首次出现ms/进度值、取消按钮状态。
  - 全部就绪后：加载窗关闭（时刻）→NativeHost在屏幕内可见/前台（时刻）嵌入自有Game PID；overlay GT可见/展开含`结束游戏`；悬浮`对齐游戏分辨率`验证几何（WOLF976×578/area960×540/game960×540；UTW1536×863/area1520×825/game1520×825 1:1）；点关闭宿主正常结束自有Game、回主窗、残0；总耗时/各阶段耗时。检查host出现前从未在屏幕工作区出现过。
- 若默认CLI加载很快/阶段合并，可记录实际distinct阶段/进度；如需观察稳定就绪阶段，用外部环境变量测试钩子（如`GTBOX_LOADING_STABLE_MS`，待chona报告精确名）另跑展示；不改变生产默认。
### B 取消多时点（WOLF至少3次：早/中/晚；每轮fresh独立data/home；含重试成功）
- 早：加载窗一出现即真实点击`取消启动`/取消按钮（或Esc若按钮不可用），记录当时阶段/进度/Game PID；中：等待游戏主窗/嵌入阶段（stage文字含启动游戏/等待主窗口/嵌入或自有Game已出现但loading仍可见）点取消；晚：等待就绪/稳定阶段（stage含就绪/稳定/显示宿主或进度≥75%，可用`GTBOX_LOADING_STABLE_MS`测试钩子拉长该阶段确保命中）点取消。
- 每次检查：加载窗关闭、**NativeHost全程从未在屏幕工作区可见**、GTBox主窗仍alive/前台正常、自有Game进程退出无残留、无多余加载窗/空宿主；可选预启动一个无关游戏/对照进程仍alive（不误杀既有）；之后同H同data再次点注入运行→正常加载→成功宿主（重试成功），记录retry。
### C 失败（WOLF至少1次）
- 正常点注入后，加载窗可见且自有Game进程出现、宿主未上屏时，脚本只杀死本次H自启的Game PID（Stop-Process自有）；观察加载窗显示可读错误（失败/退出/无法启动/重试/关闭等）或关闭+主窗反馈/主日志错误；无空宿主露出、无残留自有Game/加载窗、主窗alive/回前台；记录原始UIA文本/日志。
### D 超时兜底（若环境变量钩子可用/时间）
- 用chona提供测试环境变量（预计`GTBOX_LOADING_MAX_WAIT_MS`/`GTBOX_LOADING_STABLE_MS`，待源码/构建确认）缩短就绪等待；观察超时后是否按当前已嵌入/响应状态显示宿主（不卡死）、日志注明`超时/按当前状态显示`、或仍在加载合理等待；如实记录，不把未提供的钩子当失败。
### E 回归（普通自启+显式附加）
- 普通自启：A已覆盖`注入运行`正常自启/加载/对齐/关闭；叠加此前R44回归。
- 显式附加既有游戏（WOLF至少1轮）：先直接打开真实WOLF→H点`附加运行…`→确认→**全程不出现加载窗**（采样标题/阶段无loading）、同PID/HWND嵌入/无新Game、overlay含`断开附加`不含`结束游戏`、对齐1:1、点`断开附加`→MessageBox是(Y)→原Game alive顶层可见不孤儿/回主窗/残0；验证adoptOnly不启用加载条/不误杀。
- UIA97/focused由lead门禁，不在本脚本重复（可引用其结论）。

## 证据/断言
每轮`summary.json`（H版本/hash；timeline事件含ms/stage/progress/loadingRect/hostWindows/onScreen、loading截图路径、stage列表、first/last seen、总耗时；对齐/关闭/残0；checks）+`events.log`+加载/宿主UIA快照+日志；大截图/完整console外部audit；work轮末清；最终repo轻证据。脚本先静态解析不运行；等H1.87.60安装通知且空档确认。
