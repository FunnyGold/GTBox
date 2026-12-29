# Round99 证据（注入主线）：T1 真实目标暖轮/超时回滚收口 + T2 RGSS 探针 v3（RGSS300/301 双库）直注验证

日期：2026-12-29（Asia/Shanghai）
轮次：Round 99（T1 收尾 + T2 开始；goal round 100 承接）
工作根：`G:\DeepSeek`；仓库：`G:\DeepSeek\GTBox`；审计：`G:\DeepSeek\gtbox-audit-20261224\r242-t2-rgss-probe`（T2）与 `r241-g1-real-bridge`（T1 暖轮/回滚）
版本：1.88.66（本地；非推送节点，下次推送 Round105）
本轮性质：**注入主线**（T1 真实目标补证 + T2 RGSS 运行时注入探针改进与真实游戏直接注入验证），非脚本安装/非字体分支。

## A. T1 收口：真实 `sayoko` 暖轮 + 超时回滚

### A.1 H CLI 真实 `sayoko` 暖轮（`r241-g1-real-bridge\h-real-run-warm\`、`h-cli-real-sayoko-warm.out.txt`）
- `H:\Game\Other\GTBox\gtbox-cli.exe inject-g1 --exe <sayoko>\Game.exe --bridge --bridge-args h-sayoko-warm --json`（隔离 APPDATA/LOCALAPPDATA；H 随包 x86 bootstrap）。
- PID **28688**，moduleBase **0x5A1B0000**，tid **32216**，注入 96ms，会话 303ms；握手 ping/capabilities/command(`echo:h-sayoko-warm`)/shutdown 全 true；审计 4 条 ok（seq1–4）；窗口 `Sayoko ~ The Summer we Wished Upon the Stars ~`；`WM_CLOSE` 后 exit **0**，总 1.16s；无残留。

### A.2 H CLI 真实 `sayoko` 超时回滚（`h-real-run-rollback\`、`h-cli-real-sayoko-rollback.out.txt`）
- 以 H 的 `own-locale\x86\gtbox_locale_hook.dll` 作为“不握手 payload”（真实注入、不写脚本），`--timeout 2 --working-dir <隔离工作目录>`：
  - `success=false stage=HandshakeTimeout`，error=“在 2000 ms 内未收到原生 bootstrap 的握手状态文件”；PID **47492**；moduleBase **0x5A1B0000**；tid **22856**；注入 107ms；总 2233ms。
  - `targetExited=true`、`targetExitCode=-1`、`rolledBack=true`、`rollbackDetail=terminated`、`handshake=null`、`audit=[]`；H CLI exit code **1**；无残留 `Game` 进程。
  - locale hook 的测试回执仅落在隔离工作目录 `workdir\日本語_受領.txt`（未进游戏目录）。
- 运行后对比 sayoko 基线清单（`sayoko-manifest-compare-after-rollback.json`）：**4086 文件 / 450,027,368 字节，same=true，0 增删改**；`Game.ini`/`Scripts.rvdata2`/`Game.exe` 哈希不变。

### A.3 T1 v1 判据对照（诚实评估）

| 判据 | 状态 | 证据 |
|---|---|---|
| 自有 DLL 被注入且可观测 | ✅ | 自测 x64/x86；真实 sayoko x86（Debug harness + H CLI）；进程模块列表含 `gtbox_g1_bootstrap.dll` |
| 认证 IPC 握手（token/HMAC） | ✅ | GTB1 + HMAC-SHA256；正确 key 全过、错误 key `unauthorized`/`ResponseMacInvalid`（Round96）；真实 sayoko 握手成功 |
| 至少一个真实 Hook/桥行为 | ✅（受控桥命令） | `command(g1.echo)` 经 gate allowlist/`commandHandler` 返回 `echo:<args>`，原生校验并通过 HMAC 响应回传；**非引擎文本/Font Hook**（属 T2/T6） |
| 失败/超时回滚 | ✅ | 自测 x64（Round97/98）+ **真实 sayoko**（A.2） |
| 干净关闭/退出 | ✅ | 自测目标优雅事件 exit0；真实 sayoko `WM_CLOSE` exit0（Round98/99）；回滚终止无残留 |
| x64+x86 自测目标 | ✅ | Round96–98；冷/暖重复 |
| ≥1 真实非保护目标证据 | ✅ | VX Ace `sayoko` x86（Debug harness 27/27 + H CLI ×3 轮：常规/暖轮/回滚）；原始目录清单哈希全同；未写脚本/未改文件 |
| 未写游戏脚本 | ✅ | 未安装/修改 Scripts/Game.ini；sayoko/rux 清单哈希一致 |

**T1 v1 结论**：自研 DLL 注入底座 v1 判据满足（真实目标目前仅 x86 `sayoko`；x64 真实目标未测；无 detach/unload；引擎级 Hook 不在 T1 底座范围）。转入 **T2 RGSS 注入稳定化**。

## B. T2 开始：RGSS 探针 v3（RGSS300/301 双库）+ 真实游戏直接注入

### B.1 现状问题（源码核对）
- `experimental/RgssEvalProbe/GTBoxRgssProbe32.lpr` 的 `GTBoxRgssRun`/`GTBoxAgentProcess` 只 `GetModuleHandleA('RGSS301.dll')`；**鲁克斯利亚遗迹** `Game.ini` 为 `Library=System\RGSS300.dll`，会返回 **-1004**（找不到 RGSS 模块），无法执行 Ruby。
- `FindGameWindow` 只对顶层窗口调用 `EnumChildWindows`，不检查顶层窗口自身；GTBox 嵌入路径下游戏是子窗口所以能工作，但**直启/独立运行**时 RGSS Player 是顶层窗口，`GTBoxRgssRun` 返回 **-1001**（实测）。
- `GTBoxAgentProcess` 还硬编码读取 `G:\DeepSeek\_archive-20261229\root-files\rgss_eval.txt`（历史调试路径），既是残留依赖也不安全。
- 历史黑屏：`NativeHostWindow` 仅在 `GTBOX_RGSS_INJECT=1` opt-in 下、嵌入后等 4s 远程 LoadLibraryW 注入探针、再等 30s Eval；rux 曾偶发永久黑屏（默认已关闭）。日志无“注入桥已加载/失败”落盘，根因未定。

### B.2 探针 v3 改动（`experimental/RgssEvalProbe/GTBoxRgssProbe32.lpr`）
1. `FindRgssModule`：依次 `GetModuleHandleA('RGSS301.dll')` → `RGSS300.dll` → `RGSS302.dll`；`GTBoxRgssRun` 与 `GTBoxAgentProcess` 共用。
2. `FindGameWindow`：先检查每个顶层窗口自身（`FindProcChild(H, 0)`），再枚举子窗口；同时支持独立运行（顶层 RGSS Player）与 GTBox 嵌入（子窗口）。
3. 移除硬编码 `_archive-20261229\...\rgss_eval.txt` 读取；`GTBoxAgentProcess` 仅用 `GTBOX_RGSS_EVAL` 环境变量（`GTBoxRgssRun` 不受影响）。
4. FPC 3.2.2 i386 重建（`-Mdelphi -Twin32 -O2 -Xs -XX`）；产物 **39,424B**，SHA-256 `14151faa49d5d7ad6a483ce342d4b025f895b7d683a935029140468cc491ea8e`；导出仍为 `GTBoxRgssRun`、`GTBoxAgentProcess`。
5. 嵌入产品 `src/GTBox.App/Assets/rgss/GTBoxRgssProbe32.dll`（替换旧 39424B/`449783…` 版本）；新增 selftest 断言（x86 PE、含 `RGSS300.dll`/`RGSS301.dll`/`RGSS302.dll`/双导出、不含旧归档路径/`rgss_eval.txt`）；Debug 1776→**1777/1777 PASS**。

**FPC 构建踩坑**：FPC 自带的 GNU `ar.exe` 位于含中文路径 `E:\LinShi\AI\DSH\软件\CHM页匠\tools\fpc\install` 时，创建 `.a` 归档会报 `Permission denied / Can't create archive file`（连手工 `ar rcs` 都失败）；把 FPC 安装复制到 ASCII 路径（`G:\DeepSeek\gtbox-audit-20261224\r242-t2-rgss-probe\fpc`）后编译成功。`C:\Temp\fpc-install` junction 仍会解析到真实中文路径，故无效；必须物理复制。

### B.3 直接注入审计（`r242-t2-rgss-probe\rgss_probe_audit.py`）
流程：原样启动游戏（隔离 `APPDATA`/`LOCALAPPDATA`）→ 等 `RGSS Player` 可见窗口 → **等画面稳定（meanLuma≥40）** → 截图 → 远程 `LoadLibraryW(probe v3)` → 1.5s 后截图 → 远程线程调用 `GTBoxRgssRun(script)`（Ruby 写标记文件 `rgss=<RUBY_VERSION> graphics=<W>x<H>`）→ 2s/6s 后截图 → `WM_CLOSE` → 等待退出。
脚本/结果在 `r242-t2-rgss-probe\`；截图在 `sayoko-run\`、`rux-run\`。

#### B.3.1 真实 `sayoko`（RGSS301，x86/WOW64）
- PID **33052**；窗口 `Sayoko ~ The Summer we Wished Upon the Stars ~`（class `RGSS Player`）；`windowWaitSec=0.29`，`brightWaitSec=5.43`（暗加载帧→稳定亮帧）。
- 探针：`isWow64=true`；加载后模块列表含 `GTBoxRgssProbe32.dll`；`probeModuleBase=0xDD30000`；`probeLoadedInModules=true`。
- Eval：`evalWaitResult=0`、`evalReturnCode=0`；标记文件内容 **`rgss=1.9.2 graphics=544x416`**（Ruby 在主线程真实执行）。
- 画面亮度：`beforeInject` **238.9**（colors 188）→ `afterInject` **181.02**（29344）→ `afterEval` **192.9**（66181）→ `afterWait` **190.49**（70442）——无黑屏。
- `windowAliveAfter=true`；`WM_CLOSE` → `exited=true exitCode=0`；总 13.79s；无残留。
- 清单对比（`sayoko-manifest-compare-after-probev3.json`）：**4086 文件 / 450,027,368 字节 same=true**；隔离 APPDATA/LOCALAPPDATA 0 文件。

#### B.3.2 真实 `鲁克斯利亚遗迹`（RGSS300，x86/WOW64）
- PID **44412**；窗口 `鲁克斯利亚遗迹1.4  —CT汉化`（class `RGSS Player`）；`windowWaitSec=0.27`，`brightWaitSec=2.01`。
- 探针：`isWow64=true`；`probeModuleBase=0xE540000`；`probeLoadedInModules=true`。
- Eval：`evalWaitResult=0`、`evalReturnCode=0`；标记文件内容 **`rgss=1.9.2 graphics=640x480`**（此前 RGSS301-only 版本必返回 -1004）。
- 画面亮度：`beforeInject` **119.92**（136712）→ `afterInject` **120.88**（138118）→ `afterEval` **120.69**（138156）→ `afterWait` **120.85**（138141）——**未黑屏**（历史黑屏值约 meanLuma 5.51）。
- `windowAliveAfter=true`；`WM_CLOSE` → `exited=true exitCode=0`；总 10.53s；无残留。
- 清单对比（`rux-manifest-compare-after-probev3.json`）：**1965 文件 / 518,701,725 字节 same=true**；`Game.ini`/`Scripts.rvdata2`/`RGSS300.dll`/`RGSS301.dll` 哈希不变；隔离 APPDATA/LOCALAPPDATA 0 文件。

### B.4 T2 初步结论与未决问题
- 探针 v3 已解决：**RGSS300（rux）与 RGSS301（sayoko）双库支持**、独立窗口/嵌入窗口两种查找、移除硬编码路径；两真实游戏均真实执行 Ruby（`File.open` 写标记成功）且窗口存活、无黑屏、干净退出、游戏目录零改动。
- **黑屏根因尚未复现**：在“游戏启动到稳定亮帧后再注入探针 v3”的直启路径中，rux 亮度保持 ~120、未黑屏。历史黑屏发生在 GTBox 嵌入路径（`GTBOX_RGSS_INJECT=1`：嵌入后 4s 注入、再 30s Eval）且“偶发”。因此更可能来自 **GTBox 嵌入/宿主绘制或注入时机（嵌入后 4s 可能在加载/切全屏阶段）**，而非探针 DLL 加载本身；需下一轮在宿主嵌入路径用探针 v3 复现/对比（并加像素看门狗与失败回滚）。
- 尚未完成（T2 剩余）：把 RGSS 探针与统一 G1 桥/IPC 连接（目前仍是 App 内私有 `RgssInjectionClient` 远程 LoadLibraryW）；`RgssInjectionClient` 仍然只支持 WOW64、`ExtractProbeDll` 复用文件不校验哈希、`Dispose` 只关句柄无卸载/恢复；`NativeHostWindow` 30s 后 Eval 大脚本的时机/黑屏回滚；HeNTeRia 加密包（RGSS301 + Archive）注入验收；真实 sayoko/HeNTeRia/rux GUI 嵌入验收。

## C. 门禁与状态（待 H 收尾）
- Debug selftest **1777/1777 PASS**（`selftest-debug\logs\selftest-20261229-122918.log`；新增 1 条 RGSS 探针断言）。
- 版本 **1.88.66**（六文件 bump）；H 安装/selftest/镜像见 §D。

## D. 收尾记录（H 门禁 / dist / 镜像）
- 干净 HEAD `0526a33f`（1.88.66）重建 publish+setup 成功（`publish.log`/`setup.log`）；发布包 `dist\GTBox-1.88.66-win-x64` 内含更新后的 `GTBox.exe`（嵌探针 v3）。
- H 静默安装成功：`1.88.66+0526a33fb14ed10c010b244ba014de023e894368`（GTBox/CLI 一致）；H `g1\{x64,x86}\gtbox_g1_bootstrap.dll` 哈希仍为 `b196d8b4…`/`224f37f8…`。
- H release selftest：**1776/1776 PASS**（`r242-t2-rgss-probe\h-selftest\logs\selftest-20261229-124157.log`）；新增探针断言通过：`machine=0x14C size=39424 rgss300=True rgss301=True archivePath=False`。
- H CLI bridge 烟测（`h-cli-bridge-x64.out.txt`）：PID **43248**，`success=true stage=ok`，`commandPayload=echo:h-r99`，command/审计正常，`targetExitCode=0`，`elapsedMs=298`，exit0。
- E 镜像 dist 保留 **1.88.62 / 63 / 64 / 65 / 66 五版**（按最近 5 版策略移除 `1.88.61` 的 Setup/zip/win-x64）；G/E 经 ff 同步；本轮非推送节点，**未 push**（GitHub `main` 仍 `dd6ae963`，下次 Round105）；未 Release/签名；无残留进程。

## E. 下一步（Round100）
1. T2：在 GTBox 嵌入路径（`GTBOX_RGSS_INJECT=1`）用探针 v3 重测 rux/sayoko，定位黑屏是否由嵌入后 4s 注入时机/宿主流程引起；给 `InitRgssInjectionAsync` 增加“画面稳定后再注入/像素看门狗/失败回滚/日志落盘”；评估把 4s/30s 固定等待改为条件等待。
2. T2：把 RGSS 探针接入统一 G1 会话/桥（至少共享 token/HMAC 审计/状态；避免私有注入客户端与重复逻辑），并处理 `ExtractProbeDll` 哈希校验/清理、`Dispose` 语义。
3. T2：HeNTeRia（RGSS301 加密包）与 sayoko/rux 三样本 GUI 级验收，不写 Scripts；记录黑屏/时机/回滚证据。
4. Round105 前（当前 Round99）准备第 3 次 GitHub 推送：G/E clean、ff 同步、`git ls-remote` 核对。

## F. 证据文件清单
- T1：`r241-g1-real-bridge\h-real-run-warm\`、`h-real-run-rollback\`、`sayoko-manifest-compare-after-rollback.json`
- T2 探针：`r242-t2-rgss-probe\GTBoxRgssProbe32.lpr`、`GTBoxRgssProbe32.dll`（SHA-256 `14151faa…`）、`rgss_probe_audit.py`
- 直注：`sayoko-probev3.out.txt` / `sayoko-run\sayoko-probev3-result.json` + 4 张 PNG；`rux-probev3.out.txt` / `rux-run\rux-probev3-result.json` + 4 张 PNG
- 清单：`sayoko-manifest-compare-after-probev3.json`、`rux-manifest-before.json`、`rux-manifest-compare-after-probev3.json`
- 自测：`selftest-debug\logs\selftest-20261229-122918.log`
