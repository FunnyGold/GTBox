# H1.87.67 最终覆盖回归（R64）：普通Electron「注入运行」旧自启成功路径仍原成功头图/通用关闭确认/保活；Native WOLF normal仍原生label/对齐976×578/关闭残0

## 0. 被测版本与结论

- **H1.87.67安装版**：FileVersion **1.87.67.0**，ProductVersion **1.87.67+04ced97496fa74d7e408bd4d9f59f81c577c1121**，mtime 2026-12-24 10:48:40，SHA256 `71BF401F0D39CE9BD5A8A7E309A73ACA6F3F4758EAB26B00ECEC3605BEC90103`；真实安装`H:\Game\Other\GTBox\GTBox.exe`；真实样本，无副本/无备份/未改存档/无Steam；不改源码/不提交。
- **A 普通Electron「注入运行」旧自启成功路径：核心checks全PASS（最终clean轮11:09:39–11:10:23）**。重点确认R62 `SetEngineLabel` / `CloseToolbarConfirm` 泛化未影响成功Electron旧自启路径：
  - 不预启动；隔离GTBox data/home+历史seed `b07ed42e…project.json`+APPDATA/LOCALAPPDATA/USERPROFILE/TEMP全部audit临时；去`ELECTRON_RUN_AS_NODE`；H PID**14092**真实点原`注入运行`→H自己拉起Electron root **PID14876** `--remote-debugging-port=64469`，窗口**0x8708B4** title`Sunmeadow Ranch` rect160,90,1600×900，pids`[6460,14876,19044,20164]`。
  - overlay独立可见（初始运行tab）：**实际头图UIA原文=`Electron 独立窗口 · CDP 附加（不改游戏文件）`**——**原成功label，无任何失败label（无“显式附加失败：未连接 CDP…”）**。⚠️ 与lead任务消息写的“原`Electron 独立窗口 · CDP 附加注入（不改游戏文件）`”相比实际没有“注入”二字；核对 **R55/H1.87.65旧自启真实summary overlayNames同样是`Electron 独立窗口 · CDP 附加（不改游戏文件）`**，即H1.87.67保持历史原label未变，**不是回归**；若期望把文案改成“附加注入”属另一项产品文案变更，H1.87.67当前未改。
  - 动作原文：**`运行时翻译：开（点击关闭） | 运行时统计 | 截图 | 结束游戏 | 关闭工具栏`**（含结束游戏/关闭工具栏；**无`断开附加`**；无失败label）。
  - 只读CDP探针（端口64469，页面title`Sunmeadow Ranch`）：`hasGtbox=object, statsFn=function, installed=true, enabled=true, hits=5, sentenceHits=0, subHits=0, uiHits=0, looked=496, enNodes=261, enHits=5, dictType=object, dictSize=12, title=Sunmeadow Ranch`（hits>0、dictSize12）。
  - 真实点overlay`日志`tab读到成功原文：`[11:10:08] 启动游戏并等待调试端口… / [11:10:09] 已附加：app://game/game.html?campaign=sunmeadow-ranch（端口 64469） / [11:10:09] 注入完成（词典 12 条）`（脚本旧check `oldpath-overlay-log-shows-attach-or-inject-dict=True`）。
  - **真实点`关闭工具栏`**→标准MessageBox #32770原文仍原通用：
    `是(Y) || 否(N) || 关闭后将仅断开 CDP 连接，游戏会继续运行，运行时翻译也会停止。\n\n确定关闭悬浮工具栏吗？`
    →真实点`是(Y)`动作成功→**overlayGoneMs=365ms、overlayGone=True**；**H自启的Electron仍全alive**：pidsAfter=`[6460,14876,19044,20164]` 与关闭前完全一致、rootAlive=True、顶层窗口`Sunmeadow Ranch` visible=True；H `appAlive=True / mainVisible=True`。记录后仅清自有Electron树root14876/H PID14092→`finalGtbox=[] / finalElectron=[]`；当前GTBox=0/Sunmeadow=0。未误改成功确认（仍通用，不是失败专用文案），R62 Close泛化未回归。
  - 说明：旧复用脚本check `oldpath-hostlog-selflaunch-attach-or-inject=False`仍是查GTBox.Core主数据日志通道（控制器启动/已附加/注入写overlay日志tab，已真实点击读到原文）；非产品失败；核心动作/头图/CDP/关闭保活checks均True。
- **B Native WOLF normal回归：completed 7/7 PASS（11:11:02–11:11:30）**
  - 复用R46成熟runner（HostExe安装H，Round64）；H PID**20496** main0x2B0BE2；loading窗首见t+**1101ms** title`GTBox · 启动加载` rect720,416,480×248 onScreenTrue stage`启动游戏并等待主窗口…` progress30 cancel=`取消启动` enabled；加载期`hostOnScreenDuringLoading=False`；阶段`1101ms 启动游戏并等待主窗口…@30`→`6280ms 等待游戏画面稳定…@80`；host首上屏/loading关闭均t+**8060ms**（diff0ms），finalLoadingFalse；host=`GTBox · 変態兎頭巾` rect320,110,1280×860。
  - **overlay names engineLabel=`原生嵌入 · 自定义/未识别引擎（通用文本）`**，含`结束游戏`/`对齐游戏分辨率`等；**不含Electron/失败label**（不是`显式附加失败：未连接CDP…`或Electron独立窗口头图）。
  - 真实点对齐1:1：**host472,251,976×578 / area480,281,960×540 / game480,281,960×540（960×540）inside=True centered=True samePx=True**。
  - 正常关闭：sent=True→**gameGoneMs=984 / hostGoneMs=635 / mainForegroundMs=635**、appAliveTrue、residual=[]；最终GTBox=0/Game=0。B全部7项checks=True（本次阶段第二文字为`等待游戏画面稳定…`，按实际记录；仍完整通过加载窗/宿主上屏/对齐/关闭）。

## 1. 环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | 1.87.67.0 / prod1.87.67+04ced97496fa74d7e408bd4d9f59f81c577c1121 / SHA71BF401F0D39CE9BD5A8A7E309A73ACA6F3F4758EAB26B00ECEC3605BEC90103 |
| 样本/隔离 | A：真实Sunmeadow Ranch.exe；fresh外部`r64-h18767-regress\work\Sunmeadow-r64-A-CloseToolbar\{data,home}`，APPDATA/LOCALAPPDATA/USERPROFILE/TEMP/TMP审计临时，seed to projects gid；不预启动；B：真实WOLF，R46内置隔离data/home；每轮正常关闭；当前GTBox=0/Game=0/Sunmeadow=0 |
| 脚本 | A：外部`r64-h18767-regress\run-r64-a-selflaunch-success.ps1`（复用R55脚本改新目录/verifier；修正初始先切运行tab捕获names，纯小输出/旧Save-Json仅小summary）；repo副本`tools\compat-open-attach\run-r64-a-selflaunch-success.ps1`；B：既有`r46-multiengine\run-multiengine-r46.ps1 -Mode Success -Engine WOLF -Round 64`未改产品 |
| 轻证据（repo，16文件/94,586B，无PNG/work） | `tools\compat-open-attach\evidence\library-r64\`：`R64-A-Electron-SelfLaunch\`（4文件：summary.json/uia-overlay-open/uia-overlay-log/host.log）；`R64-B-WOLF\`（10文件：summary.json/events.log/hostlog/overlay/state/uia）；根`run-r64-a-console.txt`、`run-r64-b-wolf-console.txt` |
| 外部审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r64-h18767-regress\`（A/B完整evidence含PNG、console、work隔离data/home；B PNG仅外部保留） |

## 2. 未验/限制（如实）

- **A头图实际原文无“注入”二字（`Electron 独立窗口 · CDP 附加（不改游戏文件）`）**；与R55/H1.87.65历史原label一致，证明未回归；若lead期望的是改成`CDP 附加注入`，当前H1.87.67没这个文案，不应误当R62回归失败；A其他成功路径（动作/翻译开/CDP hits5 dict12/日志注入12条/关闭工具栏原通用确认/保活/残0）全部实测通过。
- A脚本首两次initial names因overlay打开落在旧日志tab/未切运行tab为空导致两项checks false，已修脚本先真实点回运行tab并重跑clean（本轮最终summary为clean轮）；`oldpath-hostlog...=False`为日志通道差异非产品；未重新测旧路径EndGame（R55已测，重点本轮label/confirm通过）。
- B仅WOLF normal一轮（按任务）；阶段文字与R60不同已如实记；未重跑UTW/RenPy/Electron其他矩阵（前轮/其他任务覆盖）；未人工逐像素目视；所有指标来自真实UIA/进程/Win32/只读CDP/日志；无产品异常/无自有残留。

## 3. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\h18767-final-regression-2026-12-24.md`；外部audit同副本`...\r64-h18767-regress\h18767-final-regression-2026-12-24.md` |
| 轻证据（repo，16文件/94,586B） | `tools\compat-open-attach\evidence\library-r64\`：`R64-A-Electron-SelfLaunch\`、`R64-B-WOLF\`、2份console |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r64-h18767-regress\` |
| 相关前序 | R55/H1.87.65旧自启成功label与关闭保活（`docs\evidence\electron-selflaunch-regress-2026-12-24.md`）；R59/H1.87.66成功adopt文案（`docs\evidence\open-then-attach-electron-h18766-failure-ux-2026-12-24.md`）；R63/H1.87.67诚实收口（`docs\evidence\electron-attach-honesty-h18767-2026-12-24.md`）；R60 WOLF normal（`docs\evidence\h18766-cross-feature-regression-2026-12-24.md`） |
| H版本 | FileVersion1.87.67.0；ProductVersion1.87.67+04ced97496fa74d7e408bd4d9f59f81c577c1121；SHA25671BF401F0D39CE9BD5A8A7E309A73ACA6F3F4758EAB26B00ECEC3605BEC90103 |
