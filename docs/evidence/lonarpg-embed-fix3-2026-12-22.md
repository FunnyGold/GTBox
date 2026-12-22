# LonaRPG 嵌入间歇停滞 P0 再试变体D：仅 CPU 持续活跃 ≥20% 单核 2s 才嵌入 + 45s 保底——最终未达可靠成功、已回退（H 1.87.30，2026-12-22）

> 子任务 task-131（lonarpg-loading-dev）。工作副本 `E:\Downloads\DeepSeek\GTBox`，基线 `main e73a322`（1.87.30 clean；H 已装 1.87.30+fd2f8f2）。**候选曾改 `src\GTBox.Core\Runtime\NativeEmbedSession.cs` 与 `src\GTBox.App\SelfTest.EmbedDisplay.cs`；因最终门控版真机复测不足（1/2 到标题，r2 45s 超时路径慢爬 t130 仍 LOADING），已于 08:09 停止并 `git checkout --` 回退两产品文件到 HEAD，`git diff HEAD -- 两文件` 为空。** 未改版本/Release/签名/未 commit/push/联网/未碰 H 真实数据与原件；每轮结束确认本任务无 Game/GTBox 残留（最终 08:10 复查 lonarpg 路径进程=0）。保留物：`tools\compat-lonarpg\*`、隔离构建/证据 `gtbox-compat-20261221\lonarpg\`、本报告。

## 1. 结论（先看这里）

| 项 | 结果 |
|---|---|
| 最终裁定 | **不采纳、已回退 HEAD e73a322**。按建议实现的变体D（持续置前 + 只在 CPU 持续活跃 ≥20% 单核约 2s 后嵌入，不再仅大窗稳定即嵌，45s 超时保底）在**收窄门控的最终版 fix3c** 只完成 2 轮：**r1 成功到标题、r2 45s 超时保底且 t130 仍 LOADING 慢爬 → 1/2，未达 ≥5/5**，立即停止 r3–r5 并回退。此前宽松门控版 fix3b 曾在 Lona 上 5/5 到标题，但快速回归发现它误把 550×445 的 sayoko/hent 也当作动态等待对象，导致 sayoko 延迟、hent 失败；收窄门控后回归风险消除，却在 Lona r2 上暴露 CPU 判据临界不稳定（未见 CPU 活跃值持续达标）→ 不能带入 1.87.31。 |
| 判据实现（已回退） | `NativeEmbedSession.cs`：VX Ace 原 6s 基线内只采样 CPU，不激活、不抢焦点。`elapsed>=3s` 起若窗口呈“宽屏小窗”特征（**宽 600~800 且宽高比 ≥1.5，即 Lona 646×389；排除 550×445、646×509、大窗**）且 CPU 尚未活跃，进入动态等待：**每 250ms `BringGameToFront`（AttachThreadInput+SetForegroundWindow+BringWindowToTop，必要时 SW_RESTORE）**；**只有 CPU 持续 ≥2s 占比 ≥20% 单核（5 样本≈1s 滑窗，每250ms 采样）才嵌入；不看窗口大/稳定提前嵌**。6s 后非动态等待走原路径；动态等待最多 **45s 超时保底**。`self-test` 涵盖常量、门控、就绪边界。`NativeHostWindow.xaml.cs` 未改。 |
| 自测 | 最终候选 fix3c 隔离 Debug（`app\fix3c-debug`，ProductVersion `1.87.30+e73a322…`）**通过 1477 / 1477，全部通过，55.9s**；新增 3 条断言均 `[PASS]`：常量（6s/3s/2s/45s/0.20/800/600/1.5）；仅已观察到的宽屏小窗进入动态等待（646×389 是；550×445/646×509/1000×600 否）；仅 CPU 活跃/非小窗原6s路径/45s 超时才嵌（仅大窗稳定不提前嵌）。任务称当前约 1475，实际总数 1477 已如实记录。回退后未重跑（HEAD 未改）。 |
| 真机最终版 fix3c | **r1✓**：日志 `预嵌入等待 21.6s（CPU曾持续≥2s活跃）：rect=1926x1100 动态置前等待 cpu活跃=True` → **嵌入 t+22.96s** → t92 仍过渡深色 → **t112 hostLuma88.87/colors296，OCR 完整标题菜单** →t130 luma86.36/colors265 保持；关闭 778/780/780ms、残留0。**r2✗**：日志 `预嵌入等待 45.2s（45s超时保底）：rect=1926x1100 动态置前等待 cpu活跃=False` → 嵌入 t+46.95s → t56~**t130 一直深色 LOADING**（t130 CPU5.39s/WS105.3MB 慢爬，t92 OCR CHS、t130 控制台 OCR `LOADING … ARP6 SKILLS`，持续打印 `Barters data from…`）；关闭 360/361/361ms、残留0。**1/2 到标题，不足**，r3–r5 已停止未完成。 |
| 宽松门控 fix3b（开发中间版，仅作证据） | Lona **5/5 全部到标题**（均 CPU 活跃触发、等待18.4~34.9s、嵌入19.45~36.03s、title≤t92~112、t130保持、关闭395~1083ms、残留0）；但回归 rux✓/Mogitate✓、**sayoko 误入动态等待延迟到 embed10.1s**、**hent 误入动态等待45s超时才嵌且 t27 非标题、关闭 gameGone15.5s 异常** → 因此必须收窄门控；fix3b 不采纳。 |
| 关键根因认识 | ① H 把游戏窗口压在后台时 LonaRPG 早期静默不自行切全屏；每 tick 持续置前（约 t3s 起）能使它自切 1926×1100 并继续加载——fix3b 5/5 证明置前必要且有效。② 但 **CPU 活跃 ≥20% 单核持续2s 的判据在临界负载下不稳定**：fix3b-r2 曾达标（等待18.7s），同类 fix3c-r2 中 CPU 仅在 1s 采样瞬时达 ~21.9%（多数 0.8~15.6%），始终未形成“持续≥20%满2s”，45s 超时保底嵌入后陷入慢爬至 t130 仍 LOADING（CPU5.39s/WS105）。因此“只看 CPU 活跃就嵌”会把临界慢启动误判为未就绪并拖到超时，超时路径又不可靠。 |
| 回归状态 | 旧门控 fix3b：rux✓、Mogitate✓、sayoko 延迟（仍亮/luma205.97 colors1510）、hent✗（细节见§4）。收窄门控 fix3c 预计排除 sayoko/hent 动态等待（550×445 不满足宽屏小窗门控，单测已断言），但 **fix3c 的 rux/sayoko/hent/Mogitate 回归未重跑**（Lona r2 已失败按约立即停止回退，不宣称其通过）。裸启对照 bare-1/2/3 历史均成功到标题（3/3）。 |

## 2. 真机轮次与证据（隔离 Debug；独立 data/home/evidence；`games\lona-fix` 每轮从 baseline robocopy /MIR /IT /FFT 还原；默认未设 `GTBOX_RGSS_INJECT`；首张宿主截图推迟至 click 后 t38 以排除测试截图抢焦点干扰）

### 2.1 初始开发版 fix3（仅在6s基线后、即第6秒末才开始置前）— 失败已弃
- 日志 `[07:37:40] RGSS VX Ace 预嵌入等待 45.4s（45s超时保底）：rect=1926x1100 动态置前等待 cpu活跃=False`；游戏到 t+44.94s 才切 1926×1100（比 nudge 的 t21 晚太多），嵌入 t+47.02，未到标题即被停止。→ 改为 **3s 起即探测小窗/宽屏并开始持续置前**。

### 2.2 宽松门控开发版 fix3b（`app\fix3b-debug`；`IsVxAceSmallWindow` 含宽<600→550×445 也算）— Lona 5/5 但回归暴露门控过宽
| 轮 | 等待日志/触发原因 | 嵌入 t | 到标题/画面证据 | t130 | 关闭/残留 |
|---|---|---|---|---|---|
| fix3b-r1 | 19.7s（CPU曾持续≥2s活跃）rect=1926×1100 动态置前等待 cpu活跃=True | 20.93s | 首次标题采样 t112：luma88.11/colors289，OCR完整菜单 | luma86.59 | 395/983/397ms 残留0 |
| fix3b-r2 | 18.7s（CPU曾持续≥2s活跃）cpu活跃=True | 19.75s | t92：luma88.03/colors276 OCR完整菜单 | luma87.60 | 659/664/664ms 残留0 |
| fix3b-r3 | 18.4s（CPU曾持续≥2s活跃）cpu活跃=True | 19.45s | t92：luma89.55/colors303 OCR完整菜单 | luma87.47 | 415/417/417ms 残留0 |
| fix3b-r4 | **34.9s**（CPU曾持续≥2s活跃）cpu活跃=True | 36.03s | t92：luma89.45/colors307 OCR完整菜单 | luma87.79 | 380/382/382ms 残留0 |
| fix3b-r5 | 20.2s（CPU曾持续≥2s活跃）cpu活跃=True | 21.77s | t92：luma88.40/colors308 OCR完整菜单 | luma87.88 | 1083/1083/1083ms 残留0 |

> fix3b Lona 5/5，但门控把 550×445 初始窗当作小窗 → 见 §4 回归 sayoko/hent 问题，故否掉。

### 2.3 收窄门控最终版 fix3c（`app\fix3c-debug`；仅已观察到宽600~800且宽高比≥1.5的宽屏小窗进入动态等待）
| 轮 | 等待日志/触发原因 | 嵌入 t | 结果/证据 | 关闭/残留 |
|---|---|---|---|---|
| **fix3c-r1** | `预嵌入等待 21.6s（CPU曾持续≥2s活跃）：rect=1926x1100 动态置前等待 cpu活跃=True` | 22.96s | **到标题**：t38~t92 深色加载（CPU4.2→11.7s/WS93→104MB，OCR `LONA PORTRAIT`/过渡），**t112 hostLuma88.87/colors296 OCR完整标题菜单「新的冒险/继续冒险/系统设定/成就列表/功德名簿/赞助我/MODS/离开…B.0.10.4.1」**，t130 luma86.36/colors265保持 | 778/780/780ms 残留0 |
| **fix3c-r2** | `预嵌入等待 45.2s（45s超时保底）：rect=1926x1100 动态置前等待 cpu活跃=False`；monitor显示窗口已自切1926×1100，CPU 1s占比多数0.8~15.6%，仅个别瞬时~21.9%，未持续≥20%满2s | 46.95s | **未到标题**：t38 CPU1.39→t56 2.56→t74 2.73→t92 3.73→t112 4.77→**t130 5.39s/WS105.3MB 慢爬**；宿主整窗 luma t56~t130 约36.3~36.4/colors60~91 深色加载；控制台 t56 OCR `LOADING SCRIPT LIST`、t92 `CHS`、t130 `ARP6 SKILLS` 并持续打印 `Barters data from ->Data/Barters/...json`、`Barters data...` | 360/361/361ms 残留0 |
| fix3c-r3~r5 | r2 失败后立即停止（r3 刚启动即清理），未完成 | — | — | 已清理，无残留 |

### 2.4 裸启对照（历史本轮引用）
- `bare-1` t+59.7 首亮 luma61.67/colors287；`bare-2` t+50.37 luma61.93/colors285（早期静默7.5→21.3s后自切大窗再加速）；`bare-3` t+31.41 luma62.35/colors283。裸启 3/3 正常到标题。

## 3. 代码改动（已回退）与自测
- 回退前 `NativeEmbedSession.cs`：`NativeEmbedSession.StartAsync` VX Ace 分支改调用 `WaitVxAceEmbedReadyAsync`；新增 `VxAceBaseWait=6s`、`VxAceDynamicProbeAfter=3s`、`VxAceCpuActiveFor=2s`、`VxAceMaxWait=45s`、`VxAceCpuActiveShare=0.20`、`VxAceSmallWindowMaxWidth=800`、`VxAceSmallWindowMinWidth=600`、`VxAceWideWindowMinAspect=1.5`、`VxAcePoll=250ms`；`IsVxAceSmallWindow(width,height)`（宽600~800且宽高比≥1.5）；`IsVxAceEmbedReady(elapsed,cpuReady,dynamicWait)`；`WaitVxAceEmbedReadyAsync`（CPU滑窗累计、动态等待/每tick置前、45s超时、日志 reason）；`BringGameToFront`（AttachThreadInput+SetForegroundWindow+BringWindowToTop+SW_RESTORE）；相关 DllImport；注释含 `shortcut:`。
- `SelfTest.EmbedDisplay.cs` 新增 3 条 `Check`（见 §1 自测）；候选 Debug 构建 `lonarpg\app\fix3-debug`、`fix3b-debug`、`fix3c-debug`；`run-selftest.ps1 -OutName selftest-fix3c -AppLeaf fix3c-debug` 结果 **1477 / 1477 全部通过 55.9s**（日志 `selftest-fix3c\data\logs\selftest-20261222-080311.log`）。
- **回退状态**：`git diff HEAD -- src\GTBox.Core\Runtime\NativeEmbedSession.cs src\GTBox.App\SelfTest.EmbedDisplay.cs` 为空（exit 0）；工作树只剩本任务早前 `tools\compat-lonarpg\` 脚本跟踪差异/未跟踪报告；未重装 H、未改版本。回退后未跑 selftest（HEAD 已验证）。

## 4. 回归证据（均为 fix3b 旧门控快速回归；fix3c 收窄后未重跑，如实记录）
| 样本 | 运行日志/路径 | 画面/OCR/像素 | 关闭/残留 | 判定 |
|---|---|---|---|---|
| rux（VX Ace，鲁克斯利亚遗迹） | `原6s路径(非小窗宽屏)：rect=646x509 cpu活跃=False`；嵌入 7.3s（click后） | t18/t27 宿主 luma141.96/2354 与141.92/2353，子窗 luma126.56/126.62，OCR「新的游戏/退出游戏」；`data\host-fixreg-rux\tmp` 无探针 | 610/612/612ms，残留0 | **PASS**（保持原6s、无置前、默认不注入） |
| Mogitate（RPG Maker MZ） | 非 VX Ace，未进动态等待 | t27 宿主 luma155.59/colors1541，子窗 luma153.61，OCR 旧版正常菜单 | 472/472/472ms，残留0 | **PASS** |
| sayoko（VX Ace） | 旧门控误入动态等待：`等待 8.1s（CPU曾持续≥2s活跃）：rect=550x445 动态置前等待 cpu活跃=True`，嵌入 10.1s（原6s） | t27 宿主 luma205.97/colors1510，子窗 luma206.85（旧基线 t12 207.35/1646，t24 206.87/1615）；OCR 未清晰读出 sayoko 标题（打乱字符，画面对但行为延迟/抢焦点） | 525/525/525ms，残留0 | **行为变化**（被误抓动态等待；不采纳 fix3b 的原因之一） |
| HeNTeRia（VX Ace） | 旧门控误入动态等待：`等待 45.2s（45s超时保底）：rect=550x445 动态置前等待 cpu活跃=False`，嵌入约45s后 | t18/t27 进程 CPU1.09→1.25s/WS47.7MB 低活跃，宿主 t27 luma234.63/colors52、OCR仅「HeNTeRia Chronicles…」非标题菜单（旧基线 t12 luma177.84/colors190 + 标题 OCR） | gameGoneMs **15484** / hostGone369ms / mainFg369ms，残留0 | **FAIL（被旧门控误伤）**；fix3c 门控单测断言550×445不再进入动态等待，但未真机重测 |

> fix3c 收窄后 rux/sayoko/hent/Mogitate 回归未执行：Lona r2 已失败，按 lead “不足即停止并回退两产品文件” 立即清理回退；不宣称 fix3c 回归通过，后续如再试需先/后完整回归。

## 5. 建议（未实现/未验证）
1. **1.87.31 不合入变体D当前代码**：已回退 HEAD e73a322，保持原状并如实记录 Lona P0 未关闭。fix3b 的 5/5 只是门控过宽下的结果，不可直接套用；fix3c 门控正确但 CPU 活跃判据临界不稳（1/2）。
2. 下一步方向：不要用“持续≥20%单核2s”单点阈值决定是否嵌入；可考虑更稳健的**外部等待到标题/明显进度**（如持续置前 + 等待顶部窗口/画面脱离深色 LOADING，或累计 CPU 达到更大绝对量如 ≥8~10 CPU秒 / WS≥200MB 后嵌入），并保留 45~60s 上限；或 LonaRPG 这类小窗宽屏游戏始终先用外部窗显示（不自动 SetParent）直到加载完成，再嵌入。任何方案需 ≥5–6 轮 Lona 且回归 sayoko/hent/rux/Mogitate。
3. 门控经验可复用：**550×445 是 sayoko/hent 原生窗，646×389 宽屏才是 Lona 早期特征**；动态置前必须只作用于已观察到 600~800宽且宽高比≥1.5 的窗口，否则会误抢其他 VX 焦点并拖住 hent（45s超时、关进程15s）。
4. 诊断日志建议保留 reason/rect/CPU活跃字段；本轮 fix3c r1 成功、r2 超时慢爬的差异正是判据临界导致，对后续调参有用。

## 6. 未验 / 限制
- 最终版 fix3c 只完成 2 轮（1 成 1 败），未完成 ≥5 轮：r2 失败后按 lead 约定立即停止并回退，r3 启动即被清理。fix3b 5/5 为旧门控（误伤 sayoko/hent）不作为最终候选成功数。
- 回归只在 fix3b 上跑过；fix3c 门控收窄后的 sayoko/hent 恢复原6s 行为仅为单测/代码推理（`IsVxAceSmallWindow(550,445)=false`），未真机复测。
- r2 的 CPU 采样来自 monitor.csv（1.5s 间隔，瞬时21.9%但非持续）；程序内部1s滑窗/2s持续更严格，日志 cpu活跃=False。r2 t130 仍 LOADING，若继续等到更久（t150+）是否最终到标题未验；已远超裸启/成功轮耗时，按慢爬失败计。
- 未挂调试器抓线程栈；未测 `GTBOX_RGSS_INJECT=1`；未改/重装 H；每轮清理后确认 lonarpg 下本任务进程=0（08:10 复查0）。

## 7. 证据索引
- `E:\Downloads\DeepSeek\gtbox-compat-20261221\lonarpg\evidence\`：`host-fix3-r1`（初始开发版失败）、`host-fix3b-r1…r5`（宽松门控5/5）、`host-fixreg-{rux,sayoko,hent,mogitate}`（fix3b回归）、`host-fix3c-r1/r2`（最终门控；r2失败）、`rounds-fix3*.txt`、`fix3b-regressions.progress.txt`、`selftest-fix3c.*`；构建 `app\fix3-debug`/`fix3b-debug`/`fix3c-debug`。
- 工具 `tools\compat-lonarpg\`：`probe-bare.ps1`、`run-host.ps1`、`monitor.ps1`、`run-lona-fix-rounds.ps1`、`run-selftest.ps1`、`run-fix-regressions.ps1`、`nudge-game.ps1`、`crop-host.ps1`。
- 历史报告：`docs\evidence\lonarpg-loading-2026-12-22.md`、`docs\evidence\lonarpg-embed-fix-2026-12-22.md`、`docs\evidence\lonarpg-embed-fix2-2026-12-22.md`。

## 8. Ponytail 回执
- 已先重新调用 `skill ponytail` 并遵循：读现有 `NativeEmbedSession.StartAsync`/等待/CPU句柄/调用方；仅改目标1文件+自测3条断言，无复杂框架/无无关选项，写 `shortcut:` 注释；3条断言与selftest实际1477/1477通过。
- **回执**：变体D在宽松门控 fix3b 上 Lona 5/5 到标题，但回归暴露 sayoko 延迟/hent 失败；收窄门控 fix3c 修正了门控（单测+日志）但 Lona r2 CPU 活跃判据临界未触发、45s超时后慢爬 t130 仍 LOADING → **最终候选不足、不保留，已回退 HEAD**；fix3c 回归未跑。风险与 P0：H1.87.30 下 LonaRPG 仍可能长时间停在 LOADING；后续应采用更稳健进度判据或外部窗到标题策略，且必须多轮真机+完整回归验证后才能合入。
