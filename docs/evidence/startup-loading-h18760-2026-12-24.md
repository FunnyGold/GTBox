# Round45 独立验证：H1.87.60 嵌入自启可取消加载窗口（需求③首版）

## 0. 结论（真实安装H1.87.60全矩阵通过；未发现产品P0/P1）

- **被测**：H安装版 FileVersion **1.87.60.0**，ProductVersion **1.87.60+7f68684f16f009e114524986ce636aefafd691ed**，mtime 2026-12-24 04:49:00，SHA256 `3EE436F9FA146DAF0E0F38B2031AEB89C15B7BDF4D800593A48B8B272FC5D119`。
- **成功加载（WOLF×3 + UTW×2，全部completed，各7/7 checks PASS，共35/35）**：真实H点`注入运行`→**只看到加载窗** `GTBox · 启动加载`（480×248，屏内rect720,416；UIA `LoadingStageText`/`LoadingProgress`/`LoadingCancelButton`；取消按钮实际`取消启动|enabled=True`），**加载期NativeHost从不在屏幕工作区可见**（hostOnScreenDuringLoading=False，firstLoading.hostWindows=[]；主窗口可见正常）；阶段文字/进度随真实阶段变化（WOLF观测启动游戏并等待主窗口@30→等待游戏启动就绪@80→等待游戏完成启动（响应中）…；UTW多观测嵌入游戏窗口@65/等待画面稳定；准备阶段极快未采样到，报告如实）；**加载窗关闭/隐藏后NativeHost才上屏**（WOLF-r1 loadingClosed==hostOnScreen 17739ms；WOLF-r2/r3/UTW-r2 loading先隐藏再上屏-469/-315/-852ms；UTW-r1同刻16118ms），host回到屏幕内`GTBox · 変態兎頭巾`或UTW宿主 rect320,110,1280×860，自有Game同PID已嵌入；overlay可见/展开含`结束游戏`；对齐1:1（WOLF host472,251,976×578/area480,281,960×540/game960×540；UTW host192,109,1536×863/area200,139,1520×825/game1520×825）；关闭宿主正常结束自有Game回主窗残0。
- **取消（WOLF early/mid/late各1轮，全部completed；early 6/6含无关UTW不误杀、mid/late各5/5，全部PASS；含重试成功）**：三个时点均真实点加载窗按钮`取消启动|aid LoadingCancelButton`；取消后**NativeHost全程从未在屏幕工作区出现**、加载窗关闭、自有Game干净退出无残留、GTBox主窗alive/回前台；**每轮随后重试再注入均成功**（加载窗出现→加载结束→host上屏→overlay结束游戏→对齐1:1→关闭结束自有Game回主窗残0）；early另预启动无关真实UTW PID21484，取消后仍alive/顶层1（不误杀既有）。
- **失败（WOLF 1轮，console全部4 checks PASS）**：加载窗阶段（启动游戏并等待主窗口@30，loaderFirst/trigger ms746）脚本仅终止本次H自启Game PID6808→**加载窗保留并显示可读错误**：`启动失败：游戏启动后退出了（exit=-1），可能缺运行库或被安全软件拦下（启动器退出后宽限内未发现本次新出现的同根子进程）。关闭后可在 GTBox 重新点「注入运行」重试；不会残留未完成的宿主窗口。`，按钮`关闭`；**host全程未上屏（空宿主未露出）**；自有Game残0、主窗alive；H日志有启动器退出/启动失败WARN。**原脚本在全部checks打印PASS后finally收尾自动化卡顿，未写原summary；据console保存`reconstructed-summary.json`与console原始输出，非产品问题**。
- **超时兜底（WOLF 1轮，completed 8/8 checks PASS；`GTBOX_LOADING_MAX_WAIT_MS=1200`）**：加载窗/进度stage正常（first loading ms773 stage启动并等待主窗口@30；6605ms等待游戏完成启动（响应中）…@80）；**主日志真实写入** `[05:10:59] INFO 启动加载：就绪等待超时（1200ms），按当前窗口状态显示宿主（已嵌入=True，窗口有效=True，响应=True，标题='Starting up, initializing system'）；不谎称完全就绪。` 与 `[05:10:59] INFO 启动加载完成：宿主已显示（変態兎頭巾，窗口1280×860 DIP，位置320,110）。`；loading关闭/host于8464ms屏内上屏，overlay/对齐/关闭残0正常；未卡死/无假称完全就绪。
- **回归显式附加（WOLF 1轮，completed 5/5 checks PASS）**：预启动真实WOLF PID19300 hwnd`0x4309F0`→H PID1884点`附加运行…`→能力确认→**全程loadingEverSeen=False（无加载窗/无LoadingCancelButton）**→同PID19300/同hwnd接管嵌入host t+817ms、无新Game；overlay含`断开附加`不含`结束游戏`；对齐976×578/960×540/960×540；点`断开附加`→标准MessageBox `是(Y),否(N)`→点是(Y)成功→**原Game19300 alive=True、顶层恢复visible/topLevel/iconic=False、hostGone501ms/mainForeground501ms/visibleFound504ms、appAliveTrue**、测后清自有进程残0。
- **UIA全页97/97、focused46/46由lead门禁完成**（本代理未重复）。

## 1. 环境/脚本/证据

| 项 | 实际值 |
|---|---|
| H | 1.87.60.0 / prod1.87.60+7f68684f16f009e114524986ce636aefafd691ed / SHA3EE436F9…D119；构建/安装后lead门禁1548/1548、UIA97/97、focused46/46通过 |
| 真实样本 | WOLF `E:\Other\Game\SLG\[Kimochi] 変態兎頭巾 2026-08-12\Game.exe`；UTW库洛 `...\UTW_Gothic-Win64-Shipping.exe`；均直接由H自启，真实exe无副本/无备份/未编辑存档；early取消另预启动无关UTW（真实exe，非H库目标）作不误杀对照；未启动Steam |
| 隔离 | 外部`r45-startup-loading\work\<tag>\{data,home}`每轮fresh；settings ProviderId=echo/不联网/UpdateAutoCheck=false/AutoBackupBeforePatch=false；library单条真实exe（generic）；work轮末清；测试后GTBox=0/Game=0/UTW=0；未写真实H data/模板/真实库/存档；不改产品/源 |
| 脚本 | `H:\File\DeepSeek\gtbox-audit-20261224\r45-startup-loading\run-loading-r45.ps1`（最终版PS解析0错；repo副本 `tools\compat-loading\run-loading-r45.ps1`）、`ROUND45-PLAN.md`。分模式单独执行每次1个H：Success/Cancel/Fail/Timeout/AttachRegression，高频~65ms采样**仅可见顶层窗口**（WinProbe WindowsOf visible过滤；隐藏宿主HWND不算上屏），用Win32 rect与workArea判host是否在屏幕工作区；UIA读LoadingStageText/Progress/CancelButton/overlay；截图`WinProbe.Capture`存外部PNG（未入repo）。 |
| 证据（repo） | `tools\compat-loading\evidence\library-r45\`（**114文件/846,984B**：Success-WOLF-r1/2/3，Success-UTW-r1/2，Cancel-WOLF-early/mid/late-r1，Fail-WOLF-r1(console+reconstructed-summary)，Timeout-WOLF-r1，AttachRegression-WOLF；11份console；summary/events/UIA/截图路径引用；无work/大PNG）；外部audit保留PNG/完整console/work已清 |

## 2. Success：WOLF×3 + UTW×2（各7/7 checks True）

| 轮次 | 加载窗首次可见（ms/rect/stage/progress） | 阶段变化 ms:stage@progress | host上屏 / loading关闭 ms | 对齐后几何 | 关闭（gameGone/hostGone/mainFg） |
|---|---|---|---|---|---|
| WOLF-r1 | 794ms；`GTBox · 启动加载` rect720,416,480×248；启动游戏并等待主窗口@30 | 794 启动游戏并等待主窗口@30；4924 等待游戏启动就绪@80；5508 等待游戏完成启动（响应中）@80 | host **17739** / loading **17739**（先隐藏后显示同采样）；host rect320,110,1280×860；overlay可见含结束游戏 | host472,251,976×578 / area480,281,960×540 / game960×540 1:1 | 574/777/690ms；appAliveTrue/resid0 |
| WOLF-r2 | 725ms；同上 rect；启动游戏并等待主窗口@30 | 725@30；4709 等待游戏启动就绪@80；5157 等待游戏完成启动@80 | host17705 / loadingClosed17236（**loading先隐藏469ms**）；host rect320,110,1280×860 | 同上 1:1 | 578/764/672ms；resid0 |
| WOLF-r3 | 764ms；同上；启动游戏并等待主窗口@30 | 764@30；4756 等待就绪@80；5236 等待完成启动@80 | host17640 / loadingClosed17325（**先隐藏315ms**） | 同上 1:1 | 572/703/703ms；resid0 |
| UTW-r1 | 875ms；同上；启动游戏并等待主窗口@30 | 875@30；4283 嵌入游戏窗口@65；11143 等待游戏启动就绪@80；13596 等待游戏画面稳定@80 | host16118 / loading16118；host rect320,110,1280×860 | host192,109,1536×863 / area200,139,1520×825 / game1520×825 1:1 | 2657/2866/2866ms；resid0 |
| UTW-r2 | 911ms；同上；启动游戏并等待主窗口@30 | 911@30；4753 嵌入游戏窗口@65；10196 等待启动就绪@80；12423 等待画面稳定@80 | host14520 / loadingClosed13668（**先隐藏852ms**） | 同上 1:1 | 2693/2880/2880ms；resid0 |

- 五轮共同：加载窗标题`GTBox · 启动加载`；加载/宿主截图保存（`S-loading-*.png`/`S-ready-*.png`外部audit）；**hostOnScreenDuringLoading=False、firstLoading.hostOnScreen=False、firstLoading.hostWindow不存在/不在屏**；主窗可见；overlay after ready names含`结束游戏`及对齐等；对齐后inside/centered/samePixels=True；close真实WM_CLOSE后自有Game结束、主窗前台、appAliveTrue。
- 注：Success summary中`firstLoading.cancelButton`字段因当时UIA取值/序列化显示空（旧版脚本取值竞态）；**加载窗原始UIA文本与截图含`取消启动`，且Cancel三轮实际UIA点击`取消启动|aid LoadingCancelButton`成功**，证明按钮真实存在可用；该字段为空非产品问题。阶段均未采样到极快的“准备运行时…”（加载窗出现前已完成/仅几十ms），已按实际观测记录；WOLF阶段常见启动游戏并等待主窗口→等待游戏启动就绪→等待游戏完成启动（响应中）…/UTW有嵌入→等待稳定。

## 3. Cancel：early / mid / late（各1轮+重试；early 6/6含无关UTW不误杀，mid/late各5/5，全PASS）

| 轮次 | 触发时刻/阶段/进度/自有Game PID/无关对照 | 取消方法 | 取消后（loadingGone/gameGone；host ever上屏；主窗；残0） | 重试成功 |
|---|---|---|---|---|
| **early**（带`GTBOX_LOADING_STABLE_MS=3000`+预启动无关UTW；05:03:12–05:03:38） | 加载窗首次可见ms1190 stage`嵌入游戏窗口…`@65，Game PID6220；无关预启动UTW PID21484 | 真实UIA点击`取消启动|LoadingCancelButton` | loaderGone **3248ms** / gameGone **2795ms**；**hostOnScreenEver=False**；loaderStillFalse/residual[]/mainAliveTrue/mainFgTrue/hostVisibleFalse/overlayFalse；**无关UTW21484 alive=True topWindows=1未被误杀** | loader出现→hostFirst **9528ms**/loadingClosed9528；hasEndGameTrue/alignOKTrue/close587/683/683ms/resid0 |
| **mid**（默认env；05:01:06–05:01:26） | 加载窗首次可见ms775 stage`启动游戏并等待主窗口…`@30，Game PID19916（自有Game已出现但加载窗仍显示，属等待启动/主窗阶段） | 同上UIA点击 | loaderGone **3101ms** / gameGone **3101ms**；hostOnScreenEver=False；residual[]/mainAliveTrue/mainFgTrue/hostVisibleFalse/overlayFalse | hostFirst **6714ms**/loadingClosed6714；hasEndTrue/alignOKTrue/close584/682/682ms/resid0 |
| **late**（`GTBOX_LOADING_STABLE_MS=3000`拉长就绪阶段；05:03:46–05:04:10） | 加载窗首次ms920 stage启动游戏并等待主窗口@30；**触发ms4029 stage`等待游戏启动就绪…`@80**，Game PID5992（真实就绪等待阶段） | 同上UIA点击 | loaderGone **1227ms** / gameGone **869ms**；hostOnScreenEver=False；residual[]/mainAliveTrue/mainFgTrue/hostVisibleFalse/overlayFalse | hostFirst **8571ms**/loadingClosed8107；hasEndTrue/alignOKTrue/close587/772/677ms/resid0 |

- 三轮均检查：取消按钮真实点击成功（method `uia-button:取消启动|aid=LoadingCancelButton`）、**NativeHost全程从未上屏**（hostOnScreenEver=False/hostOnScreenDuringLoading=False）、加载窗关闭、自有Game已退出且无残留、GTBox主窗alive且前台、无host/overlay残留；重试再注入后正常加载→host屏内可见→overlay含结束游戏→对齐1:1→关闭宿主结束自有Game回主窗残0。early额外证明无关既有UTW进程未被误杀。
- early实际触发时已到嵌入阶段（加载窗首次被采样可见ms1190@65），是对首次可见加载窗立即取消；mid@30启动阶段；late@80真实等待就绪阶段；三时点覆盖不同阶段。stable3000ms为测试环境变量（chona提供测试钩子）只用于拉长晚阶段，不改生产默认/用户设置。

## 4. Fail（WOLF 1轮；console 4项真实checks全PASS，原summary因脚本finally收尾卡未落盘）

- H点注入→加载窗出现（loaderFirst ms746，stage`启动游戏并等待主窗口…`@30，自有Game PID6808）→脚本**仅终止本次自启Game PID6808**（killed=True；hostOnScreenBefore=False）。
- 结果：**加载窗不无声消失，而保留并显示可读错误**：`启动失败：游戏启动后退出了（exit=-1），可能缺运行库或被安全软件拦下（启动器退出后宽限内未发现本次新出现的同根子进程）。` / `关闭后可在 GTBox 重新点「注入运行」重试；不会残留未完成的宿主窗口。`；按钮变为`关闭`（最终loadingStillVisible=True）。
- **host全程未上屏（空宿主未露出）**；自有Game残留[]、killPidAlive=False、主窗appAlive=True；H日志WARN：`启动器 PID=6808 已退出（exit=-1）…宽限 10 秒内没有发现…`、`启动失败：游戏启动后退出了（exit=-1）…`。
- 原脚本在console打印全部PASS后finally自动化卡住未写原summary（进程最终被清理为0）；`evidence\Fail-WOLF-r1\run-fail-wolf-console.txt`保留原始输出并附`reconstructed-summary.json`（明确reconstructed=true；checks说明来自console）；属脚本收尾问题非产品。失败后重试未再单独真机跑（Cancel三轮重试已证成功后重试路径）；失败场景未点`关闭`再注入（如实未验）。

## 5. Timeout WOLF（1轮，8/8 checks True/completed，`GTBOX_LOADING_MAX_WAIT_MS=1200`）

- first loading ms773 stage启动游戏并等待主窗口@30 progress30 cancel=`取消启动|enabled=True`；阶段至6605ms`等待游戏完成启动（响应中）…`@80；**hostOnScreenFirstMs8464、loadingClosedMs8464（同刻关闭/上屏）**；host rect320,110,1280×860；overlay可见含结束游戏；对齐976×578/960×540/960×540；close561/768/658ms/resid0。
- 主日志原文：`[05:10:59] INFO 启动加载：就绪等待超时（1200ms），按当前窗口状态显示宿主（已嵌入=True，窗口有效=True，响应=True，标题='Starting up, initializing system'）；不谎称完全就绪。` + `[05:10:59] INFO 启动加载完成：宿主已显示（変態兎頭巾，窗口1280×860 DIP，位置320,110）。`。确认超时不卡死、按当前状态显示且诚实记录，不假称完全就绪；未崩溃/无残留。

## 6. AttachRegression WOLF（1轮，5/5 checks True/completed）

- 真实预启动WOLF **PID19300** hwnd`0x4309F0`（alive）；隔离H PID1884→点`附加运行…`→能力确认（仅接管/不保证运行时译文/取消不杀原文）→点确定；**采样全程loadingEverSeen=False、无`启动加载`标题/LoadingCancelButton（显式附加不启用自启加载条）**；host接管t+817ms，child pid19300/同hwnd`0x4309F0`，gamePids仅[19300]，无新Game。
- overlay含`断开附加`、不含`结束游戏`；对齐clicked=True→976×578/area960×540/game960×540 1:1。
- 点`断开附加`→标准MessageBox `#[32770]`标题GTBox按钮`是(Y),否(N)`→点`是(Y)` msgAck=True→**原Game19300 alive=True、顶层恢复visible/topLevel/iconic=False；hostGoneMs501/mainForegroundMs501/visibleFoundMs504；appAliveTrue；最终resid0**。确认需求③改造未破坏显式附加（不弹加载条/同PID不杀/断开恢复顶层）。

## 7. 未验/限制（如实）

- 仅WOLF/UTW两真实引擎；MV/MZ/Twine/WebView2加载条不在本轮；首版仅normal Embed，autoTest/显式附加无加载条（后者已验证）；未测真实冷启动（均warm缓存）、极慢大引擎启动/超12000ms默认超时（用env缩短验证超时策略）、取消点击后立即再点/双击、Esc取消（脚本用真实取消按钮；加载窗支持PreviewKeyDown/Esc但本代理未单独发Esc）、失败场景点关闭后重试、错误态重试按钮/主窗toast形态、加载窗Owner焦点/多显示器/非100%DPI/暗色、UIA97/focused由lead门禁；未人工目视逐帧（外部PNG截图+UIA/几何/日志/时间序列为证）；未点游戏正文/不改存档；WOLF准备阶段极快未采样到已注明；Success summary中cancelButton字段空为旧脚本UIA序列化缺陷，Cancel/UIA原始证明按钮存在可用。
- 自动化问题（非产品）：Fail脚本finally卡未落原summary（console全PASS+重构摘要）；early首次运行因缺`Get-TopWindowsOf`函数报错重跑（非产品）；early/late用stable3000ms测试钩子拉长阶段（early实际首次可见已在嵌入阶段，如实）；所有最终有效轮次见证据。

## 8. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\startup-loading-h18760-2026-12-24.md`；外部audit同副本 `...\r45-startup-loading\startup-loading-h18760-2026-12-24.md` |
| 轻量证据（repo 114文件/846,984B） | `tools\compat-loading\evidence\library-r45\`：`Success-WOLF-r1/2/3`、`Success-UTW-r1/2`、`Cancel-WOLF-early/mid/late-r1`、`Timeout-WOLF-r1`、`AttachRegression-WOLF`（各summary.json/events.log/state-aligned/UIA等）；`Fail-WOLF-r1\{run-fail-wolf-console.txt,reconstructed-summary.json}`；根11份`run-*-console.txt`；无work/大PNG |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r45-startup-loading\`：脚本/计划/完整evidence（含外部PNG截图S-loading/S-ready、完整UIA、日志）、console；work轮末清 |
| 脚本（repo） | `tools\compat-loading\run-loading-r45.ps1`、`ROUND45-PLAN.md`（外部同版；依赖外部`H:\File\DeepSeek\gtbox-audit-20261224\r42-follow-persist\v2-helpers.ps1`） |
| 相关前序 | `docs\evidence\open-then-attach-explicit-h18759-2026-12-24.md`（Round44显式附加），`docs\evidence\open-then-attach-explicit-h18759-2026-12-24.md`；chona `docs\evidence\startup-loading-cancel-2026-12-24.md` |
| H版本 | FileVersion1.87.60.0；ProductVersion1.87.60+7f68684f16f009e114524986ce636aefafd691ed；SHA2563EE436F9FA146DAF0E0F38B2031AEB89C15B7BDF4D800593A48B8B272FC5D119 |
