# VX Ace 内嵌黑屏 P0：鲁克斯利亚遗迹（H1.87.25）根因定位与保守修复（2026-12-22）

> 子任务 task-108（vxace-blackscreen-dev）。工作副本 `E:\Downloads\DeepSeek\GTBox`，基线 `main 22eb1d1`（1.87.25）。
> 只改允许作用域；未改版本号，未 commit/push/Release/签名，未联网；未触碰原件与 H 真实数据。
> 所有真机数据在外部隔离根 `E:\Downloads\DeepSeek\gtbox-compat-20261221\vxace-black\`（`games\` 独立复制、`data\`/`home\`/`evidence\` 按 Tag 独立、`app\fixed-debug\` 为本次 Debug 构建副本）。

## 1. 结论（先看这里）

| 项 | 结论 |
|---|---|
| 触发因素 | VX Ace 嵌入后自动执行的 RGSS 运行时注入链路：`NativeHostWindow` 在 `Embed`+`Resize` 后启动 `InitRgssInjectionAsync()` → 等 4s → `RgssInjectionClient.TryAttachByGameWindow()` 远程线程 `LoadLibraryW` 32 位探针 `GTBoxRgssProbe32.dll` 进 `Game.exe`（`RGSS Player`）→ 再等 30s 才 `Eval` Ruby。 |
| 直接证据（triage 代理，独立 A/B） | 同一 `rux` 副本、同一 H1.87.25：默认注入首轮黑屏（子窗 1096×822，meanLuma5.51/std2.67/dark0.8198/colors≈8，OCR 全空，10/22/36/52s 持续）；设 `GTBOX_RGSS_INJECT=0` 后同几何恢复 meanLuma126.66/126.49、colors2580/2576、OCR「新的游戏/退出游戏」；裸启动正常（119.5/2500 色）。详见 `new-engines2-triage-2026-12-21.md` §1。 |
| 本人复核（如实） | 自建隔离 harness 用 H1.87.25 **默认注入连跑 3 次（r2/r3/r4）均未复现黑屏**（子窗 1096×822，luma126.46–126.66，colors2570–2580，宿主 OCR 均读到「新的游戏/退出游戏」）；说明该黑屏是**偶发竞态**而非默认必现，本轮没有在指令级（attach vs 探针 DllMain/`SetWindowLongA`）把根因钉死到某一行。 |
| 排除「6s 延迟太短」 | 裸启动时间线（`evidence\bare-rux-timing\timeline.txt`）：`RGSS Player` t+0.28s 出现（550×445）→ t+2.46s 稳定 646×509 → **t+3.22s 首次非黑**（meanLuma119.37/colors2479）→ t+4.30s 复采 119.25/2472。首帧早于 6s 嵌入（t+6.4~7.1s），故「首帧晚于 6s」不是本样本原因。 |
| 保守修复 | `NativeHostWindow.xaml.cs`：VX Ace **RGSS 运行时注入默认关闭**，改为显式 opt-in —— 仅 `GTBOX_RGSS_INJECT=1` 才自动加载探针；默认路径完全不提取/加载 `GTBoxRgssProbe32.dll`，保留现有补丁脚本（F8）路径。同步更新能力/提示文案；opt-in 时 attach 后增加进程存活/会话一致性检查。`NativeEmbedSession.cs` 仅注释澄清，6s 延迟、几何、关闭逻辑均未改。 |

## 2. 代码事实

- `src\GTBox.App\NativeHostWindow.xaml.cs`
  - L126–138 新增 `RgssRuntimeInjectionOptIn()`：`Environment.GetEnvironmentVariable("GTBOX_RGSS_INJECT") == "1"`（仅 `"1"` 为 opt-in；缺省、`0` 或其他值都不自动注入）。
  - L139–156 `InitRgssInjectionAsync()`：load 后新增 `if (_hostClosed || session.Process.HasExited || !ReferenceEquals(_session, session)) { client.Dispose(); return; }` 再等 30s；注释说明只在显式 opt-in 调用。
  - L225/L228 `OverlayDetails` 能力展示改为基于 `RgssRuntimeInjectionOptIn()`。
  - L254–260 `OverlayCheatText`：默认显示「运行时注入默认关闭（避免部分游戏加载探针后黑屏）…安装作弊脚本或设置 `GTBOX_RGSS_INJECT=1`」；仅 opt-in 时显示等待注入；已注入状态不变。
  - L592–595 `StartAsync`：`if (... EngineId=="vxace" && !IsInstalled && RgssRuntimeInjectionOptIn()) _ = InitRgssInjectionAsync();`（原为 `GetEnvironmentVariable(...) != "0"`）。
  - L1010 `SetupCheatPanel`：提示文案同步改为默认关闭/脚本或 opt-in。
- `src\GTBox.Core\Runtime\NativeEmbedSession.cs`：仅 L403–408 注释；保留 6s 等待、窗口样式/SetParent/Resize/ForceRelayout/Detach/Stop 全部原逻辑。
- 未改 `RgssInjectionClient.cs` / 内嵌 `GTBoxRgssProbe32.dll`（本身无仓库源码；字符串含 `RGSSEval`、`SetWindowLongA`、`CreateThread`、`GTBOX_RGSS_EVAL` 等）。探针仍作为 opt-in 实验能力保留，默认不触碰游戏进程。
- 全局 `GTBOX_RGSS_INJECT` 读取点仅 `NativeHostWindow.xaml.cs`（3 处已统一走 opt-in helper）。

## 3. 真机验证（修复后 Debug 构建）

- 构建：`dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --no-restore` → **0 个错误、26 个警告**（均为既有警告）；构建副本 `vxace-black\app\fixed-debug\`（`GTBox.exe` SHA256 `49A6D058C529120DFFA036D51CC30F0CD9DA962DA3F4E9E5ADF24197660CE2A8`，ProductVersion `1.87.25+22eb1d1bc6c393a5d647fe5c21b9129347d66a48`，含本次未提交修改）。
- 工具：`tools\compat-vxace-black\run-host.ps1`（隔离 `GTBOX_DATA_DIR`/`APPDATA`/`LOCALAPPDATA`/`TEMP`/`USERPROFILE`；UIA 真实点击「注入运行」；Win32 真窗口、截图统计算子窗裁切像素、OCR；关闭走宿主 UIA「关闭」并测进程/窗口/前台返回）。
- **鲁克斯利亚遗迹（rux，默认路径不设任何 `GTBOX_RGSS_INJECT`）** 证据 `vxace-black\evidence\rux-h18725-fixed-debug-rux\`（`result.json`、`timeline.txt`、`03-t10/22/32*.png`、`logs\fixed-debug-rux.out.txt`）：
  - 子窗 `RGSS Player` `鲁克斯利亚遗迹1.4 —CT汉化` rect `412,140,1096,822`（4:3，宿主内左右各 92 居中，相对 L/T/R/B=92/30/92/8）。
  - 子窗像素：t10 **meanLuma126.49**/std59.08/**colors2576**；t22 **126.50**/59.07/**2574**；t32 **126.64**/58.97/**2583**（对比 triage 的 H 注入黑屏 5.51/8；对比禁注入对照 126.66/2580）。
  - OCR：子窗 t10/t22「· 退 出 游 戏」、t32「白 的 鲁 克 ， 亚 遗 迹 新 的 游 戏」；宿主整窗三时点均读到「新 的 游 戏 - 退 出 游 戏」。
  - **未注入确认**：该 run 的隔离 `data\rux-h18725-fixed-debug-rux\tmp\` 为空（无 `GTBoxRgssProbe32-*.dll`）；而 H 默认 run（r2/r3/r4）的 `tmp\` 有 `GTBoxRgssProbe32-449783166027.dll`（确已 load 探针，但仍亮——偶发性的另一面）。
  - 关闭：`gameGoneMs=421`、`hostGoneMs=423`、`mainForegroundMs=423`、`residualGamePids=[]`、`mainAfter.visible=True iconic=False mainFg=True`。
- **H1.87.25 原始基线复核（3 次）**：`rux-h18725-H-default-r2/r3/r4\result.json`：
  - r2：t12 luma126.47/colors2570（OCR 退出游戏）；t22 126.54/2573（子窗 OCR 空，宿主 OCR 有「新的游戏/退出游戏」）；close 416/418/418ms、残留 0。
  - r3：t12 126.55/2572；t22 126.57/2578；close 423/424/424ms、残留 0。
  - r4：t12 126.46/2570；t22 126.66/2580；close 398/398/398ms、残留 0。
  - 三次均未复现黑屏 → 不能声称「用 H 亲自从黑复亮」；修复依据是 triage A/B + 默认路径已移除其唯一可辨差异环节（探针加载）。
  - 另：首次 `H-rux-default-run1` 因复制脚本 BOM 丢失解析失败（`logs\H-rux-default.err.txt`），不计证据；已补 BOM 后重跑。

## 4. 回归（修复后 Debug 构建，全部默认路径 = 不自动注入）

证据：`vxace-black\evidence\{key}-h18725-fixed-debug-{key}\result.json` 与 `logs\fixed-debug-*.out.txt`。

| 样本 | 子窗几何/引擎 | 修复后默认运行观测 | 关闭返回 | 判定 |
|---|---|---|---|---|
| rux 鲁克斯利亚遗迹 | RGSS Player 1096×822（4:3） | t10/22/32 luma126.49/126.50/126.64，colors2576/2574/2583，OCR「新的游戏/退出游戏」 | 421/423/423ms，residual 0，mainFg True | **PASS**（同 triage 禁注入对照量级） |
| hent HeNTeRia Chronicles | RGSS Player 1075×822 | t12 luma**177.84**/colors190，子窗 OCR HeNTeRia Chronicles…Chapter 1…Continue…Game；t24 截图被共享桌面其他窗口污染（OCR 为无关中文/luma26），不作游戏内容判据；仍存活 | 428/430/430ms，residual 0，mainFg True | **PASS（t12 标题）**；t24 采样污染已如实记录 |
| sayoko | RGSS Player 1075×822 | t12 luma**207.35**/colors1646，OCR「sayoko」；t24 luma**206.87**/colors1615 | 434/435/435ms，residual 0，mainFg True | **PASS** |
| lonarpg LonaRPG | RGSS Player 1264×711 | t12 luma0.9「LOADING…RPG SKILLS」；t24 luma0.19；加长 run t30/t45/t60 子窗仍为加载脚本滚动画面（子窗 luma2.23–2.33/dark≈0.98，宿主 OCR「LonaRPG … LOADING… [SCRIPT LIST]」且逐次变化的脚本行），进程存活未卡死；与历史 triage（LonaRPG 嵌入时仍大量脚本加载、未稳定识别到正文）一致 | 长跑 419/421/421ms（首跑 1343ms），residual 0，mainFg True | **未回归到标题画面（加载中）；无黑屏冻结/关闭正常**；不声称标题 PASS |
| mogitate Mogitate（MZ） | 1264×822 | t12 luma**153.61**/colors1589、t24 153.57/1592，宿主 OCR「重新開始 繼續遊戲 選項 回想模式 閱讀我」 | 526/527/527ms，residual 0，mainFg True | **PASS** |
| kirihero4 kiri-hero4（Kirikiri） | TTVPWindowForm 1024×768 | t12=t24 luma**82.57**/colors3644，OCR「START/LOAD/OPTION/…/EXTRA」 | 3332/3332/3332ms，residual 0，mainFg True | **PASS**（原生 1:1 居中逻辑未扰） |
| selftest | fixed-debug 副本 --selftest（隔离 `selftest-1440\`） | **通过 1442 / 1442，全部通过**（49.9s；较 task 给的 1440 基线多 2 条，来自共享工作树中其他并行改动，本任务未新增 Check） | — | **PASS** |

## 5. 未验 / 限制 / 后续建议

1. **未亲眼复现黑屏**：triage 首轮黑屏的原始 `result.json` 已被后续禁注入对照覆盖（其报告 §未验已说明，仅 stdout 保留）；本人 3 次 H 默认注入均正常。故「默认关闭后黑屏概率从 X 降到 0」无法用统计数字给出；能确证的是：修复后默认路径不加载探针、rux 恢复/保持与禁注入对照同量级标题画面。
2. **黑屏发生在 attach 还是 Eval 未指令级定证**：黑屏首样本在 click 后 t10 已黑，而 Ruby `Eval` 在 attach 后 +30s（约 click 后 44s）才执行，故时序上落在 4s→34s 的探针加载/驻留窗口；探针 DLL 无源码（仓库仅内嵌资源）。若后续要保留默认运行时注入，需要对探针 DllMain/子类化 `SetWindowLongA` 与 RGSS Player DirectDraw/GDI 呈现做插桩，并加黑屏探测/回滚；本轮保守选择默认不加载。
3. **行为变化**：VX Ace 默认不再自动运行时注入（F8 修改器/实时地图需安装「作弊脚本」补丁，或显式 `GTBOX_RGSS_INJECT=1` opt-in）；脚本补丁的装/卸代码未改。opt-in `=1` 路径本轮仅做了编译与代码检查，未回归 F8/地图传送。
4. **LonaRPG 标题**：修复前后均属慢加载（历史 triage 也只验到嵌入/加载中/关闭返回），本轮加长到 t60 仍未到标题；无法据此判定回归，也不能宣称 LonaRPG 标题 PASS。关闭/几何/无残留已验。
5. **共享桌面干扰**：多 agent 并行，屏幕裁切采样会被其他窗口抢前台污染（已见 hent t24）；判定只采用与游戏内容/像素一致的时点，不把污染帧当回归。
6. H1.87.25 上「注入默认关闭」的完整安装构建未由本人执行（H 为已装 1.87.25，不可改；本轮用 Debug 构建副本验证，最终 1.87.26 打包/安装及 H 真机复验由 lead 完成）。selftest 已在 Debug 副本跑通（见 §6）。

## 6. selftest 结果（修复后 Debug 副本）

- 命令：`tools\compat-vxace-black\run-selftest.ps1` → `vxace-black\app\fixed-debug\GTBox.exe --selftest`，工作目录 `app\fixed-debug`，`tests` junction 指向仓库 `tests`（只读 fixtures），`GTBOX_DATA_DIR/APPDATA/LOCALAPPDATA/TEMP/USERPROFILE` 全部隔离在 `vxace-black\selftest-1440\`；未触碰 H 数据或仓库 `tests`。
- 结果：**通过 1442 / 1442，全部通过**；耗时 49.9s，无失败项。日志：`vxace-black\logs\selftest-1440.out.txt`（GBK 编码，末尾「结果：通过 1442 / 1442 ? 全部通过」）、`vxace-black\selftest-1440\data\logs\selftest-20261222-012933.log`。
- 说明：task-108 给的基线是 1440/1440；当前共享工作树含其他并行子任务新增断言，实际为 1442/1442。本任务只改了 `NativeHostWindow.xaml.cs` 与 `NativeEmbedSession.cs` 的注释/条件分支，未新增/删改 selftest 用例，未出现失败；未将 1442 冒称 1440。
- stderr 中仅有一条既有的 CLI 用法输出（`gtbox-invalid-subcommand` 用例的预期输出），非失败项。

## 7. 复跑方式与证据索引

- 工具（均在 `tools\compat-vxace-black\`）：
  - `run-host.ps1`：参数 `-Key rux -Tag <唯一Tag> -ExePath <GTBox.exe> [-Inject 1|0] [-SampleOffsets 10,22] [-WaitSec 28] [-SettingsJson ...]`；自动构造隔离 data/home、UIA 点击、采样、关闭测试、写 `evidence\<key>-h18725-<Tag>\result.json`。
  - `probe-bare.ps1`：裸启动首帧时间线（rux 实测 t+3.22s 首亮，证据 `evidence\bare-rux-timing\`）。
  - `run-regression.ps1`：五样本串行回归（`logs\regression-progress.txt`）。
  - `run-selftest.ps1`：隔离 selftest。
- 关键证据：`vxace-black\evidence\rux-h18725-fixed-debug-rux\result.json`、`rux-h18725-H-default-r2/r3/r4\result.json`、`bare-rux-timing\timeline.txt`、`hent-h18725-fixed-debug-hent\result.json`、`sayoko-…`、`lonarpg-h18725-fixed-debug-lonarpg-long\result.json`、`mogitate-…`、`kirihero4-…`；日志 `vxace-black\logs\fixed-debug-*.out.txt`、`regression-progress.txt`；构建副本 `vxace-black\app\fixed-debug\`。
- 外部只读对照：`docs\evidence\new-engines2-triage-2026-12-21.md` §1、`new-engines2\evidence\run-rux-default-first-h18725.log`、`new-engines2\evidence\rux-h18725\result.json`。

### 改动文件清单
- `src\GTBox.App\NativeHostWindow.xaml.cs`（修复主体）
- `src\GTBox.Core\Runtime\NativeEmbedSession.cs`（注释澄清）
- `tools\compat-vxace-black\{run-host.ps1,probe-bare.ps1,run-regression.ps1,run-selftest.ps1}`
- `docs\evidence\vxace-blackscreen-fix-2026-12-22.md`（本报告）
- 未改其他引擎/版本/Release/签名；未 commit。
