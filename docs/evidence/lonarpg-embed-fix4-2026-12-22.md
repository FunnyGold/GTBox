# LonaRPG 嵌入间歇停滞 P0 变体E（最后稳健判据：窄门控持续置前 + WS≥250MB/累计CPU≥10s + 90s保底）——4/5 到标题、r5 失败、不采纳已回退（H 1.87.31，2026-12-22）

> 子任务 task-138（lonarpg-loading-dev）。工作副本 `E:\Downloads\DeepSeek\GTBox`，基线 `main 408030f`（1.87.31 clean；H 已装 1.87.31+81ec004）。**候选改过 `src\GTBox.Core\Runtime\NativeEmbedSession.cs` 与 `src\GTBox.App\SelfTest.EmbedDisplay.cs`；真机 5 轮中 r5 失败（4/5，未达 ≥5/5），已按约定立即停止、清理并 `git checkout --` 回退两产品文件到 HEAD，`git diff HEAD -- 两文件` 为空。** 未改版本/Release/签名/未 commit/push/联网/未碰 H 真实数据与原件；每轮结束确认本任务无 Game/GTBox 残留（本轮最终 10:15 复查 lonarpg 路径进程=0）。保留物：`tools\compat-lonarpg\*`、`gtbox-compat-20261221\lonarpg\` 隔离构建/证据、本报告。

## 1. 结论（先看这里）

| 项 | 结果 |
|---|---|
| 最终裁定 | **不采纳、已回退 HEAD 408030f**。变体E（窄门控宽屏小窗 + 每250ms持续置前 + 稳健进度 WS≥250MB 或累计CPU≥10s + 90s超时保底）Lona 真机 **fix4-r1~r4 到标题、fix4-r5 在进度触发嵌入后停滞 LOADING 至 t140 → 4/5，未达目标 ≥5/5 或 6/6**，立即停止并回退；不建议合入 1.87.32。若后续继续：按 lead 指示转为“此类大工程保持独立外部窗到标题再嵌/不自动嵌”最稳妥。 |
| 判据实现（已回退） | `NativeEmbedSession.cs`：VX Ace 原 6s 基线内不置前；`elapsed>=3s` 起若窗口为已观察到的宽屏小窗（**宽 600~800 且宽高比 ≥1.5**，即 Lona 646×389；550×445、646×509/rux、大窗、其他 VX 均不进入、走原6s、不抢焦点）则 `dynamicWait=true`；动态等待期间每 250ms `BringGameToFront`（AttachInput+SetForegroundWindow+BringWindowToTop+SW_RESTORE）；**只有稳健进度 `WorkingSet64≥250MB || TotalProcessorTime累计≥10s` 才嵌入**（不靠瞬时 CPU 占比/仅大窗稳定），否则最多 **90s 超时保底**。`NativeHostWindow.xaml.cs` 未改。 |
| 自测 | 最终候选隔离 Debug（`app\fix4-debug`，ProductVersion `1.87.31+408030f…`）：**通过 1479 / 1479，全部通过，61.2s**；新增 4 条断言均 PASS：变体E常量（6s/3s/90s/600~800/≥1.5/WS≥250MB/CPU≥10s）；仅宽屏小窗进入动态等待（646×389、700×400是；550×445、646×509、大窗否）；稳健进度边界（35MB/0.7s与249MB/9.99s否；250MB或10s是）；仅稳健进度/非小窗原路径/90s超时才就绪（仅大窗或瞬时CPU不提前嵌）。任务称当前约 1476，实际总数 1479 已如实记录。回退后未重跑（HEAD 未改）。 |
| 真机结果 | **4/5 到标题**：r1 90.1s 超时保底（WS107MB/CPU9.6s差0.4s）嵌入 t91.87→**t105 到标题**；r2/r3/r4 均 **稳健进度就绪（CPU=10.0s，WS103~107MB）** 等待72.9/64.2/69.8s→嵌入74.29/70.13/70.93s→t85/t85/t105到标题并保持到t140；r5 **稳健进度就绪（CPU=10.0s WS109MB）等待62.4s→嵌入t63.63，但此后 CPU/WS 停在10.28~10.62s/102.5MB、OCR全程 `LOADING LONA PORTRAIT` 至 t140 未到标题**。5轮关闭均成功、残留全0。 |
| 关键实测轨迹 | ①外部置前等待期（嵌入前）游戏窗口在等待18~35s 自行切为1926×1100；**但 WorkingSet 长期仅 ~83–109MB，从未达到250MB阈值**；**累计CPU≥10s 是唯一实际触发路径**（r2~r5 均在10.0s触发；r1 90s时9.6s差0.4）。②嵌入后成功轮在10~35s内 WS 从~100MB 冲至~340MB、CPU继续增长并到标题（t85~105）；r5 嵌入后 WS 几乎不动（~102.5MB）、CPU仅+0.34s→停滞。说明 CPU10s 阈值过近边界/不能保证已进入不可逆的快速加载阶段，仍存在 ~20% 失败率。 |
| 回归 | rux/sayoko/HeNTeRia/Mogitate **未执行**：Lona r5 失败后按约定立即停止并回退两产品文件，不占用桌面做回归；回退后代码即 HEAD 408030f。窄门控 `IsVxAceSmallWindow` 断言与 fix3c 同款（550×445、646×509、大窗均false），但未真机回归，不宣称通过。 |

## 2. 代码改动（已回退）与自测
- `src\GTBox.Core\Runtime\NativeEmbedSession.cs`（回退前）：
  - `StartAsync` 的 VX Ace 分支由 `Task.Delay(6000)` 改为 `await WaitVxAceEmbedReadyAsync(gameHwnd, proc, ct);`（退出/窗口消失检查不变）。
  - 新增常量：`VxAceBaseWait=6s`、`VxAceDynamicProbeAfter=3s`、`VxAceMaxWait=90s`、`VxAceSmallWindowMinWidth=600`、`VxAceSmallWindowMaxWidth=800`、`VxAceWideWindowMinAspect=1.5`、`VxAceReadyWorkingSetMb=250`、`VxAceReadyCpuSeconds=10`、`VxAcePoll=250ms`。
  - `IsVxAceSmallWindow(width,height)`：`width>=600 && width<800 && height>0 && width/height>=1.5`。
  - `IsVxAceProgressReady(wsBytes,cpuSec)`：`wsBytes >= 250*1024*1024 || cpuSec >= 10`。
  - `IsVxAceEmbedReady(elapsed,progressReady,inDynamicWait)`：`elapsed>=6s && (progressReady || !inDynamicWait || elapsed>=90s)`。
  - `WaitVxAceEmbedReadyAsync`：每250ms 读取窗口矩形/WS/`TotalProcessorTime`，3s后满足宽屏小窗即进入动态等待并每 tick `BringGameToFront`；宽≥1000时记一条「动态等待中：游戏窗口已切大」日志；就绪时记「预嵌入等待 {t}s（稳健进度就绪/90s超时保底/原6s路径(非宽屏小窗)）：rect=.. WS=..MB CPU=..s 动态置前等待 进度就绪=..」。
  - `BringGameToFront` 与 DllImport（GetForegroundWindow/BringWindowToTop/AttachThreadInput/GetCurrentThreadId/IsIconic）；注释 `shortcut:` 说明阈值/超时需按实测校准。
- `src\GTBox.App\SelfTest.EmbedDisplay.cs`：末尾新增 4 条 `Check`（见§1自测），实现与代码同步；其余自测未动。
- 候选 Debug 构建：`lonarpg\app\fix4-debug`，ProductVersion `1.87.31+408030fb6cdef7406a610443980b46bfd79b30b4`。selftest 命令：`tools\compat-lonarpg\run-selftest.ps1 -OutName selftest-fix4 -AppLeaf fix4-debug` → 1479/1479 PASS，61.2s，日志 `lonarpg\selftest-fix4\data\logs\selftest-20261222-095940.log`。
- **回退**：`git checkout -- src\GTBox.Core\Runtime\NativeEmbedSession.cs src\GTBox.App\SelfTest.EmbedDisplay.cs` 成功；`git diff HEAD -- 两文件` 为空；未重装 H、未改版本号、未 commit/push。回退后未重跑 selftest（HEAD 已验证）。

## 3. 真机轮次明细（LonaRPG 隔离 Debug，干净/等价副本 `games\lona-fix` 每轮从 baseline 还原，独立 `data\host-fix4-rN`/`home`/`evidence`，默认未设 `GTBOX_RGSS_INJECT`，首张宿主截图延迟到 t45 以排除测试干扰）

| 轮 | 等待日志/触发原因与触发值 | 嵌入 t(click后) | 到标题/画面证据（宿主整窗 luma/colors/OCR） | t140 保持 | 关闭/残留 |
|---|---|---|---|---|---|
| **fix4-r1** | `等待90.1s（90s超时保底）：rect=1926x1100 WS=107MB CPU=9.6s 动态置前等待 进度就绪=False`（动态切大在等待~35s） | 91.87s | **到标题**：t105.59 luma87.75/colors311，OCR「新的冒险/继续冒险/系统设定/成就列表/功德名簿/赞助我/MODS/离开…B.0.10.4.1」完整菜单；CPU44.55s/WS345.4 | luma87.97/colors259 | 1108/1108/1108ms，残留0 |
| **fix4-r2** | `等待72.9s（稳健进度就绪）：rect=1926x1100 WS=105MB CPU=10.0s 动态置前等待 进度就绪=True`（动态切大在等待18.2s） | 74.29s | **到标题**：t85.76 luma87.71/colors314 + 完整标题菜单 OCR；t65 时CPU9.55s/WS105.6MB，t85 CPU16.97s/WS348.5MB | luma87.68/colors288，CPU44.12/WS349.1 | 444/446/446ms，残留0 |
| **fix4-r3** | `等待64.2s（稳健进度就绪）：rect=1926x1100 WS=103MB CPU=10.0s 进度就绪=True`（动态切大在等待18.2s） | 70.13s | **到标题**：t85.5 luma87.38/colors301 + 完整标题菜单 OCR；t65 CPU10.06s/WS106.2MB→t85 CPU15.56s/WS342.1MB | luma87.49/colors271，CPU48.55/WS342.5 | 968/968/394ms，残留0 |
| **fix4-r4** | `等待69.8s（稳健进度就绪）：rect=1926x1100 WS=107MB CPU=10.0s 进度就绪=True`（动态切大在等待25.1s） | 70.93s | **到标题**：t105.2 luma88.01/colors310 + 完整标题菜单 OCR；t65 CPU7.59s/WS108.4→t85 CPU12.66/WS106.8→t105 CPU22.66s/WS338.9 | luma88.22/colors266，CPU42.83/WS339.3 | 717/721/721ms，残留0 |
| **fix4-r5** | `等待62.4s（稳健进度就绪）：rect=1926x1100 WS=109MB CPU=10.0s 进度就绪=True`（动态切大在等待17.6s） | 63.63s | **未到标题/停滞**：t65 CPU10.28s/WS102.5MB，t85 10.55/102.5，t105 10.58/102.5，t125 10.62/102.5，**t140 10.62s/102.5MB**；t65~t140 luma36.39~36.76/colors约80~103（t45为234.79/42 切换过渡），OCR 全程 `LOADING LONA PORTRAIT`（宿主整窗）；进程 Responding=True | 同左仍 LOADING | 670/673/673ms，残留0 |

- 外部等待期（嵌入前）实测：r1~r5 动态窗口自切1926×1100 分别在等待约35s/18.2s/18.2s/25.1s/17.6s；WS 始终约83~109MB，**未达250MB**；累计 CPU 稳定爬升（约 t45 CPU4.9~5.1s/WS94~97MB，t65 CPU7.6~9.6s/WS105~108MB），r2~r5 在CPU=10.0s触发；r1到90s为CPU9.6s超时。
- 成功轮嵌入后：CPU/WS 快速拉升到 ~17-48s/340+MB 并在 t85~105 于宿主 OCR 出现完整 LonaRPG 标题菜单，t105~140持续保持（luma87.4~88.2/colors259~314）。
- **r5 失败性质**：不是超时路径（进度判据在62.4s已满足），而是进度触发嵌入后游戏停在 `LOADING LONA PORTRAIT`、CPU累计几乎不涨（10.28→10.62s）、WS≈102.5MB 不动持续≥75s；与 r2~r4 触发值仅差等待时长（62.4s略早/CPU刚好10.0s）和负载波动，说明“累计CPU10s”仍不能稳定区分已离开早期静默与将停滞状态，失败率约1/5，不满足5/5或6/6目标。按约定未再调阈值/加轮次（lead 明确“任何失败立即停止回退；若再失败建议转外部窗到标题再嵌/不自动嵌”）。

## 4. 失败后建议（未实现/未验证）
1. **本轮不采纳、已回退 HEAD 408030f；LonaRPG P0 在 H1.87.31 仍未关闭**，1.87.32 不应包含变体E。此前多种嵌入门控/判据（固定6s/12s、大窗稳定、CPU瞬时占比、CPU累计10s/WS）均无法稳定5/5（最好4/5或宽松门控5/5但误伤其他VX），风险>收益。
2. **推荐最终产品方案转为“此类大工程保持独立外部窗口直到标题后再嵌入/不自动嵌入”**：
   - 窄门控（宽600~800且宽高比≥1.5）识别到慢启动大工程时，不调用 SetParent 自动嵌入，让游戏作为独立窗口在桌面可见加载（不抢其他 VX 焦点，用户能直接看到进度）；
   - 待标题出现（或用户点击「重新嵌入」）再嵌入；或提供设置项“慢启动大工程不自动嵌入”。该方案需产品/UX 决策与真机验证（至少 Lona 5轮+rux/HeNTeRia/sayoko/Mogitate回归）。
3. 若仍要自动嵌入：阈值更保守（例如累计CPU≥12~15s 或 WS≥200MB + 最长外部等待120s）或检测壳层加载完成（OCR/像素/游戏输出）后再嵌，但本轮证据显示边界仍可能偶发停滞，优先度低于外部窗方案。
4. 保留本次诊断字段（等待reason/WS/CPU/rect/切大时刻）有助后续；所有脚本/证据在 `lonarpg\`。

## 5. 未验 / 限制
- 真机完成 5 轮：4 成 1 败（r5 失败）；r5 失败后未继续第6轮或调阈值（按 lead 失败即停指示）。r1 是90s超时保底成功（进度未达但t105到标题），r2~r5为稳健进度触发（4轮中r5失败）。目标≥5/5或6/6未达。
- rux/sayoko/HeNTeRia/Mogitate 回归与回退后 selftest 未执行（失败即停回退；fix4 窄门控与 fix3c 相同且单测断言通过，但未真机回归，不宣称）。
- r5 停滞原因未用调试器抓线程栈；从数据看是嵌入后 CPU/WS 几乎冻结（10.28→10.62s/102.5MB），非超时；是否与触发时 CPU恰10.0/负载有关未确定。
- t45 宿主整窗 luma≈234.6/colors≈41 疑似游戏切全屏过渡/白屏瞬间或并行干扰，t65后恢复深色加载（luma36~37）；标题判定以 t85/t105/t125/t140 的稳定 luma≈87~88、colors260~314 + 完整菜单 OCR 为准。
- 每轮清理确认 lonarpg 进程=0（最终 10:15 复查）；`git diff HEAD -- NativeEmbedSession.cs SelfTest.EmbedDisplay.cs` 为空；未碰 H 真实数据/原件；未 commit/push/Release/签名/联网。

## 6. 证据索引
- `E:\Downloads\DeepSeek\gtbox-compat-20261221\lonarpg\evidence\host-fix4-r1…r5\`（`result.json`、`monitor.csv`、`03-t*.png/.geometry.json`、`data-logs`、各轮 console.log 等；r5 t65~t140 全 LOADING证据）、`rounds-fix4.txt`、`selftest-fix4.*`；候选 Debug `app\fix4-debug`；副本 `games\lona-fix`/baseline。
- 工具 `tools\compat-lonarpg\`：`probe-bare.ps1`、`run-host.ps1`、`monitor.ps1`、`run-lona-fix-rounds.ps1`、`run-selftest.ps1`、`run-fix-regressions.ps1`（未跑）、`nudge-game.ps1`、`crop-host.ps1`。
- 历史报告：`docs\evidence\lonarpg-loading-2026-12-22.md`、`lonarpg-embed-fix-2026-12-22.md`、`lonarpg-embed-fix2-2026-12-22.md`、`lonarpg-embed-fix3-2026-12-22.md`。

## 7. Ponytail 回执
- 已重新加载 `skill ponytail` 并遵循：读现有 `NativeEmbedSession.StartAsync`/等待/Process 句柄，最小单函数状态机+少量常量+4条断言+`shortcut:` 注释；自测1479/1479全部通过。无无用抽象/选项。
- **回执**：变体E 5轮真机 **4/5 成功、r5停滞失败**，未达≥5/5；按约定**不保留代码、不宣称修复、已回退 HEAD 408030f**，回归未跑。风险：LonaRPG 长时间LOADING P0未关闭；建议后续放弃自动嵌入，转“独立外部窗到标题再嵌/不自动嵌”。
