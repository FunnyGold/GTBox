# LonaRPG 嵌入间歇停滞 P0 变体F（窄门控持续置前 + 固定驻留≥90s/总上限105s 再嵌入）——首轮仍失败、已回退，正式结束自动阈值探索（H 1.87.32，2026-12-22）

> 子任务 task-144（lonarpg-loading-dev；Round10 曾因 AUTH403 中断，Round15 恢复后继续）。工作副本 `E:\Downloads\DeepSeek\GTBox`，基线 `main a33dc0e`（1.87.32 clean；H 已装 1.87.32+61941cf）。**候选改过 `src\GTBox.Core\Runtime\NativeEmbedSession.cs` 与 `src\GTBox.App\SelfTest.EmbedDisplay.cs`；真机 fix5-r1 固定驻留90.2s嵌入后仍未到标题（t150 仍 LOADING），按约定立即停止、清理并 `git checkout --` 回退两产品文件到 HEAD，`git diff HEAD -- 两文件` 为空。** 未改版本/Release/签名/未 commit/push/联网/未碰 H 真实数据与原件；最终复查 lonarpg 路径进程=0。保留物：`tools\compat-lonarpg\*`、`gtbox-compat-20261221\lonarpg\` 证据/构建、本报告。

## 1. 结论（先看这里）

| 项 | 结果 |
|---|---|
| 最终裁定 | **变体F首轮即失败：固定驻留90.2s后嵌入仍未到标题；按约定立即停止（r2刚启动即清理，r3–r5未跑），不采纳、已回退 HEAD a33dc0e。** 至此自动嵌入阈值/计时探索正式结束；建议转“此类大工程保持独立外部窗到标题/手动嵌入/产品取舍”方案；**H1.87.32 LonaRPG P0 保持未关闭**。 |
| 实现（候选，已回退） | `NativeEmbedSession.cs`：VX Ace 原 6s 基线内不置前；`elapsed>=3s` 起若窗口为宽屏小窗（**宽600~800且宽高比≥1.5**，Lona 646×389；550×445、646×509/rux、大窗及其他 VX 均不进入、不置前、走原6s）则进入动态等待：每250ms `BringGameToFront`；**不再用 CPU/WS 提前触发**，仅做日志记录；**从进入动态等待起固定驻留 ≥90s，或总等待 ≥105s 超时保底**才返回给宿主嵌入。`NativeHostWindow.xaml.cs` 未改。 |
| 自测 | 候选隔离 Debug（`app\fix5-debug`，ProductVersion `1.87.32+a33dc0e…`）：**通过 1478 / 1478，全部通过，63.8s**；新增 3 条断言均 PASS：变体F常量（6s/3s/90s/105s/600~800/≥1.5）；仅宽屏小窗进入动态等待（646×389、700×400是；550×445、646×509、大窗否）；仅固定驻留≥90s/总105s或非小窗原6s就绪（不按CPU/WS提前）。任务称当前约1476，实际总数1478已如实记录。回退后未重跑（HEAD未改）。 |
| 真机 fix5-r1 | **失败（唯一完成轮）**：进入动态等待后 window 自切大在等待 **56.3s**（比变体E-r1 的35s更慢；本机外置加载受负载波动）；日志 `预嵌入等待 93.2s（固定驻留≥90s）：rect=1926x1100 WS=101MB CPU=2.0s 动态驻留=90.2s` → **嵌入 t+95.13s**。嵌入后 t105 luma37.41/colors56、CPU3.25s/WS94MB、OCR `LOADING CHS`；t120 luma37.64/colors74、CPU4.12/WS95.8、OCR `LOADING ARP6 SKILLS`；t135 CPU4.38/WS96.6；**t150 luma37.56/colors74、CPU5.86s/WS105.4MB，OCR 仍 `LOADING ARP6 SKILLS`，全程未出现标题菜单**。关闭 606/609/609ms、残留0。 |
| fix5-r2 | 13:27:51 启动；仅动态窗口切大日志 `等待51.2s rect=1926x1100 WS=85MB CPU=1.7s`；r1 失败后立即停止并清理，未到90s驻留/未嵌入，无 result；r3–r5未跑。 |
| 关键实测解读 | r1 的固定90.2s驻留**并未带来成功**：外部置前阶段本机较慢（窗口自切大推迟到56.3s；90s时 WS仅101MB/CPU仅2.0s，而变体E-r1在90s时已是WS107MB/CPU9.6s），嵌入后 CPU/WS 增长极慢（t150仅5.86s/105MB）并停在 `LOADING ARP6 SKILLS`。**证明“等待足够长固定时间”不能稳健区分已就绪/仍处早期静默**——外部加载速度随系统负载波动，固定计时既可能等不够、也会让用户白等90s；r5最早嵌失败 vs r1较晚成功只是样本相关性，不是可靠因果。应停止用自动阈值/计时猜就绪。 |

## 2. 代码改动（已回退）与自测
- `src\GTBox.Core\Runtime\NativeEmbedSession.cs`（回退前）：
  - `StartAsync` VX Ace 分支：`await Task.Delay(6000, ct);` → `await WaitVxAceEmbedReadyAsync(gameHwnd, proc, ct);`（退出/窗口消失检查不变）。
  - 常量：`VxAceBaseWait=6s`、`VxAceDynamicProbeAfter=3s`、`VxAceSlowDwell=90s`、`VxAceMaxWait=105s`、`VxAceSmallWindowMinWidth=600`、`VxAceSmallWindowMaxWidth=800`、`VxAceWideWindowMinAspect=1.5`、`VxAcePoll=250ms`。
  - `IsVxAceSmallWindow(width,height)`：`width>=600 && width<800 && height>0 && width/height>=1.5`。
  - `IsVxAceEmbedReady(elapsed,dynamicFor,inDynamicWait)`：`elapsed>=6s && (!inDynamicWait || dynamicFor>=90s || elapsed>=105s)`。
  - `WaitVxAceEmbedReadyAsync`：每250ms读取窗口矩形、`proc.Refresh()`/`WorkingSet64`/`TotalProcessorTime`（仅记录）；3s后命中宽屏小窗即进入动态等待并记录 `进入慢加载固定驻留等待`；窗口宽≥1000时记录 `动态等待中：游戏窗口已切大`；就绪时记录 `预嵌入等待 {t}s（固定驻留≥90s / 105s总超时保底 / 原6s路径(非宽屏小窗)）：rect=… WS=…MB CPU=…s 动态驻留=…s`；动态等待期间每tick `BringGameToFront`。
  - `BringGameToFront`（IsIconic→SW_RESTORE；AttachThreadInput+SetForegroundWindow+BringWindowToTop）及对应 DllImport；注释含 `shortcut:`（固定驻留仅照顾窄门控慢加载大工程，非通用快启动）。
- `src\GTBox.App\SelfTest.EmbedDisplay.cs`：新增 3 条 `Check`（见§1自测），其余未动。
- 候选构建 `lonarpg\app\fix5-debug`（1.87.32+a33dc0e）；`run-selftest.ps1 -OutName selftest-fix5 -AppLeaf fix5-debug` → **1478/1478 PASS，63.8s**，日志 `lonarpg\selftest-fix5\data\logs\selftest-20261222-132331.log`。
- **回退**：`git checkout -- src\GTBox.Core\Runtime\NativeEmbedSession.cs src\GTBox.App\SelfTest.EmbedDisplay.cs`（exit0）；`git diff HEAD -- 两文件` 为空；未重装H、未commit/push；回退后未重跑selftest。

## 3. 真机证据（Lona 隔离 Debug `app\fix5-debug`，干净/等价副本 `games\lona-fix` 从 baseline 还原，独立 `data\host-fix5-rN`/`home`/`evidence`，默认未设 `GTBOX_RGSS_INJECT`）
- **fix5-r1 时间线**（click 约 13:25:10.7；证据 `lonarpg\evidence\host-fix5-r1\`）：
  - 进入动态等待约 t3s（门控命中 Lona 宽屏小窗）；此后每250ms前台激活。
  - t+56.3s：日志 `动态等待中：游戏窗口已切大 rect=1926x1100（56.3s，WS=84MB CPU=1.3s）`。
  - 等待 t+70s：宿主整窗 luma234.79/colors42（切全屏过渡白屏画面），OCR字体缺字；t+70/90 外部阶段进程 CPU1.78→2.02s、WS99.8→96.3MB（极慢爬升，远低于E成功轮同期）。
  - **t+93.2s 固定驻留就绪**：日志 `预嵌入等待 93.2s（固定驻留≥90s）：rect=1926x1100 WS=101MB CPU=2.0s 动态驻留=90.2s`；**t+95.13s 宿主内出现游戏子窗口（嵌入）**。
  - 嵌入后：t105（click后105.32s）luma37.41/colors56、CPU3.25s/WS94MB、OCR `LOADING CHS`；t120 luma37.64/colors74、CPU4.12s/WS95.8MB、OCR `LOADING ARP6 SKILLS`；t135 CPU4.38s/WS96.6MB；**t150 luma37.56/colors74、CPU5.86s/WS105.4MB，OCR 仍 `LOADING ARP6 SKILLS`，无标题菜单/版本 OCR**。
  - 关闭：`gameGoneMs=606, hostGoneMs=609, mainForegroundMs=609`，`residualGameProcesses=[]`、`appAlive=True`；均正常。
- **fix5-r2（部分，已清理）**：13:27:51 启动，13:28:56 日志仅 `动态窗口切大 rect=1926x1100（51.2s，WS=85MB CPU=1.7s）`；r1失败后立即停止，未到90s驻留/未嵌入，无 result；进程清零。
- r3–r5 未执行（失败立即停，不再耗轮/调参）。

## 4. 正式收束建议（自动阈值探索结束；未实现/未验证）
1. **1.87.32 不合入变体F（已回退 HEAD a33dc0e）；LonaRPG P0 保持未关闭。** 至此已尝试：固定6s、12s+稳定、窄门控动态激活+大窗/CPU瞬时/CPU累计10s、固定驻留90s——最优仅4/5或宽松门控误伤其他VX；继续堆阈值/计时无可靠解，正式结束自动阈值线。
2. **推荐方案A（外部窗到标题/手动嵌入）**：窄门控识别到慢启动大工程时，不自动 `SetParent` 嵌入；让游戏以独立前台窗口完整显示并加载（用户能看到真实进度/或继续操作），待用户点「嵌入游戏」或检测到标题后再嵌入。对普通 VX（rux/sayoko/hent等 550×445、646×509）保持原6s自动嵌入不受影响。需产品UX决策与真机验证（Lona多轮+4游戏回归）。
3. **备选/产品取舍**：对这类窄门控大工程默认“始终外部窗口运行，不提供自动嵌入”（最安全，零回归风险）；或在应用设置中提供“慢启动大工程不自动嵌入/等待我手动嵌入”，把选择交给用户；文档/提示明确 LonaRPG 可能需~1–2分钟加载且嵌入易停滞，用户可独立窗口游玩。
4. 不建议继续自动阈值/固定计时方案（含更长驻留/更保守CPU或WS）：本轮 r1 表明外部加载速度随负载变化大，固定90s仍可能不够，更久只会显著恶化体验且不保证成功。

## 5. 未验 / 限制
- 变体F真机仅完成 **1 轮（fix5-r1 失败）**；r2仅启动到窗口切大即按约定停止清理；r3–r5未跑；未达“≥5轮”，因为首轮失败即触发 lead 约定“任何失败立即停回退、不继续耗轮/调参”。
- 回归（rux/HeNTeRia/sayoko/Mogitate）未执行：候选已失败回退，不宣称；selftest候选Debug 1478/1478通过（3条新断言），回退后未重跑。
- r1 失败后未抓调试器线程栈；t70/90 宿主整窗 luma≈234.6/colors≈41~42 为切全屏过渡/字体缺字画面，不作为标题判定；标题判定需完整菜单OCR+luma≈87~88，本r1从未出现。
- 清理：r1关闭606/609/609ms、残留0；r2清理后复查 lonarpg路径进程=0（13:30）；未触碰 H 真实数据/原件；未commit/push/Release/签名/联网。

## 6. 证据索引
- `E:\Downloads\DeepSeek\gtbox-compat-20261221\lonarpg\evidence\host-fix5-r1\`（`result.json`、`monitor.csv`、`03-t*.png/.geometry.json`、`data-logs`、console）；`rounds-fix5.txt`（r1/r2记录）；`selftest-fix5.*`；候选构建 `app\fix5-debug`。
- 工具 `tools\compat-lonarpg\`：`probe-bare.ps1`、`run-host.ps1`、`monitor.ps1`、`run-lona-fix-rounds.ps1`、`run-selftest.ps1`、`run-fix-regressions.ps1`（未跑）、`nudge-game.ps1`、`crop-host.ps1`。
- 历史报告：`docs\evidence\lonarpg-loading-2026-12-22.md`、`lonarpg-embed-fix-2026-12-22.md`、`lonarpg-embed-fix2-2026-12-22.md`、`lonarpg-embed-fix3-2026-12-22.md`、`lonarpg-embed-fix4-2026-12-22.md`。

## 7. Ponytail 回执
- 已重新加载 `skill ponytail` 并遵循：最小单函数状态机+少量常量（无CPU/WS判据、无滑动窗口）+3条断言+`shortcut:`注释；selftest 1478/1478全过；未加无关框架/选项。
- **回执**：变体F固定驻留90.2s真机首轮即失败（r1嵌入后t150仍LOADING），按约定不保留代码、不宣称修复、已回退 HEAD a33dc0e，回归未跑；正式结束自动阈值探索。风险：H1.87.32下 LonaRPG 长LOADING P0未关闭；建议转“外部窗到标题/手动嵌入/不自动嵌”的产品取舍方案。
