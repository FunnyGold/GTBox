# 其余未测新引擎真机 Triage：SRPG Netoria / VX Ace（鲁克斯利亚遗迹、HeNTeRia）/ Kirikiri Kagachi / GameMaker wifes_bedroom（2026-12-21 任务，实测跨 00:14–00:41 12-22）

> 范围：`task-107`。只用 **H 安装版 1.87.25**（`H:\Game\Other\GTBox\GTBox.exe`，ProductVersion `1.87.25+3fd6718958a42558900e394ea0557c55c2180599`，SHA256 `DC69DC304951AB1E45E49994D7C980687570F0E46E7D875B3C82E4E3336DEEF0`，`gtbox-cli.exe` 同目录）与**外部隔离副本** `E:\Downloads\DeepSeek\gtbox-compat-20261221\new-engines2\games\<key>`、独立 `GTBOX_DATA_DIR/APPDATA/LOCALAPPDATA/TEMP/USERPROFILE`。未启动 H 真实数据；未改原件、未改共享产品源码/版本、未 commit/push/Release/签名、未联网。工具与报告仅写 `tools\compat-new-engines2\` 和本文件。
> 工作树基线 `22eb1d1`；实测时其他代理并行改 Ren'Py/Unity/Godot/Electron 并占用过桌面 GTBox 实例（两次本脚本因检测到已有 `GTBox.exe` 自动中止，未杀他人进程）。

## 0. 结论矩阵（只写本轮实测）

| 样本（key） | H1.87.25 真实 UIA「注入运行」 | 嵌入/比例/存活 | OCR / 画面 | 关闭 → 回主窗 / 残留 | 判定 |
|---|---|---|---|---|---|
| SRPG Studio `Netoria Tactics…\game.exe`（netoria） | 主窗 t+1.7s；点击注入后宿主 t+0.01s、`game.exe` t+1.10s、子窗 `game-win` t+4.27s 接管 | 宿主 1280×860；H 日志客户区 1.778、窗口 1.708、启动 1.778→按设计比例等比；10/22/36/52s 四次采样进程存活、画面稳定 | 宿主 OCR 稳定读出新游戏/继续/设置：`Netoria Tactics / Revolution / New Game / Continue / Config / ETORIA TACTICS … Wishlist… on Steam today`；宿主截图 meanLuma≈175.1 std≈71.7 colors≈1236，非黑/白屏 | `gameGone=543ms hostGone=545ms mainForeground=545ms returnedToMain=True residual=[] appAlive=True` | **PASS 到标题菜单**（未点进 New Game） |
| VX Ace `鲁克斯利亚遗迹\Game.exe`（rux） | 默认：注入后宿主 t+0.02s、`Game.exe` t+1.53s、`RGSS Player` 子窗 t+6.70s 接管；另跑 `GTBOX_RGSS_INJECT=0` 对照 | 子窗 rect `412,140,1096×822`=4:3，宿主内容区内左右各 92 居中；10/20/22/36/52s 进程存活、窗口稳定 | **默认：子窗区域几乎纯黑**——子窗 meanLuma=5.51 std=2.67 darkRatio=0.8198 colors≈8，子窗 OCR 全空；主窗 meanLuma≈43.2 仅标题栏 OCR。**同副本 `GTBOX_RGSS_INJECT=0`：子窗 meanLuma=126.66 std=58.96 colors=2580，OCR「新的游戏 / 退出游戏」正常标题**；**同副本裸启动：646×509 窗口，meanLuma≈119.5 std≈63.7 colors≈2500，同样 OCR「新的游戏 / 退出游戏」** | 默认与禁注入均 `gameGone≈434–716ms / hostGone≈436–720ms / mainForeground≈436–720ms / returnedToMain=True / residual=[] / appAlive=True` | **P0/P1 高置信缺陷：H 默认 VX Ace 运行时注入使 rux 嵌入后黑屏；关闭注入即正常，关闭返回本身 PASS** |
| VX Ace `HeNTeRia Chronicles Chap.1\Game.exe`（hent，Game.rgss3a 27MB） | 宿主/进程 t+2.03s、`RGSS Player` 子窗 t+5.50s 接管；12/25/40/55s 四次采样 | 子窗 `RGSS Player` 1075×822(1.3078)，宿主内容区左右 102/103 居中；H 日志 `客户区 1.308，窗口 1.236，启动 1.778→按原生比例等比`；全程存活 | t12 子窗裁切暂暗（meanLuma=3.65 std=11.1 colors=115）；**t25/40/55 子窗 meanLuma≈177.5 std≈77 colors≈191 正常显示标题**；子窗 OCR：`HeNTeRia Chronicles … Want … upcoming projects … Chapter 1 … Continue … Game`；宿主 OCR 同时可见标题/`Continue`/`Game` | `gameGone=766ms hostGone=768ms mainForeground=769ms returnedToMain=True residual=[] appAlive=True` | **PASS 到标题画面**（t12 有一次暗过渡，12s 内恢复；未点 Start） |
| Kirikiri `Kagachi-Sama…\kagachikai.exe`（kagachi） | 宿主 t+0.05s、`kagachikai.exe` t+1.06s、`TVPMainWindow` 已子窗化 t+1.06s（800×600→随后 1096×822）；全程 9 个真实输入动作已派发 | 子窗 `TVPMainWindow` rect `412,140,1096×822`=4:3，宿主 1280×860 内容区左右各 92 居中，t10–t86.32 几何不变；无黑屏（宿主 meanLuma≈131–235；子窗亮区 meanLuma 115–153，t22 为主窗暗底+子窗亮字） | t10/t22/t32：先 maker/伦理/IPPA 审查声明（宿主 OCR 与子窗 OCR 均出字）；**19.69s 中心点击、27.60s Enter、30.02s Space、37.92s 下方点击后，t42.31 起进入标题画面**（子窗 colors 由 106→878→2564、meanLuma 122.96 std=65.78）；t42/52/62/74/86 OCR 只剩美术字标题碎片（`慰奉…淫旌…`），未稳定识别出菜单项/正文 | `gameGone=3594ms hostGone=3594ms mainForeground=3594ms returnedToMain=True residual=[] appAlive=True mainAfter.visible=True` | **PASS：嵌入/4:3居中/存活≥86s/推进到标题/关闭返回无残留**；菜单正文 OCR 未取得（不虚报） |
| GameMaker `wifes_bedroom_v1.5_win`（wifes） | 本轮未做真实 H 注入/裸启动（只读原目录 CLI + 隔离副本探针） | — | H1.87.25 `info`=`generic`（有限/非完整支持）；`extract`=**447 条/9 文件**，并报 `dialogue_priestess.json`（数组尾逗号 L5）、`dialogue_livestream.json`（对象尾逗号 L8）解析失败 | — | **提取缺口证据确凿**：两文件是真实对白/直播弹幕；安全开启容错可增 **90 条**（23+67），预计 447→**537 条/11 文件**；本轮未改共享源码 |

未验/失败重跑：rux 默认注入的完整 `result.json` 原始目录被后续对照跑覆盖（首轮 stdout 完整保留在 `evidence\run-rux-default-first-h18725.log`）；尝试以 `-Tag default` 重跑留档时撞上其他代理的 `GTBox.exe`（PID 49972），脚本按保护逻辑中止（`evidence\rux-h18725-default-rerun-aborted\`，status=script-error，不作黑屏证据）。禁注入 H 对照在 `evidence\rux-h18725\`。

## 1. P0 候选：VX Ace 运行时注入使《鲁克斯利亚遗迹》在 H 嵌入后黑屏，禁注入即恢复

- **复现（全部隔离副本 `new-engines2\games\rux`、独立 data/home）**
  1. 默认 H1.87.25：`tools\compat-new-engines2\run-host-test.ps1 -Key rux -SampleOffsets '10,22,36,52' -WaitSec 60`（证据 `evidence\run-rux-default-first-h18725.log`，首轮目录后被覆盖）。H 日志只有 `嵌入宽高比：客户区 1.333，窗口 1.269，启动 1.778 → 按原生比例等比`；游戏进程 PID 30984 全程存活，子窗 `RGSS Player` 标题 `鲁克斯利亚遗迹1.4  —CT汉化` rect `412,140,1096,822`。t10/t22/t36/t52 主窗截图 meanLuma 43.31/43.26/43.26/43.21（1280×860 中 30px 标题栏+92px 左右边距把均值拉高）；**裁切子窗 1096×822：meanLuma=5.51、stdLuma=2.67、darkRatio=0.8198、nearWhite=0、colors=8，zh OCR 长度 0**（四次完全一致）。主窗 OCR 仅标题栏乱码「…鲁克斯利亚遗迹…」。
  2. H1.87.25 + 环境变量 `GTBOX_RGSS_INJECT=0`：同脚本 `-Key rux -SampleOffsets '10,20' -WaitSec 26`（证据 `evidence\run-rux-h18725\result.json`、`03-t10.png/03-t10-game.png/03-t20-game.png`、`run-rux-noinject-h18725.log`）。t+6.41s 嵌入同一子窗 `412,140,1096×822`；t10 子窗 meanLuma=**126.66**、std=58.96、dark=0.006、colors=**2580**；t20 meanLuma=126.49、std=59.08、colors=2576。**子窗 OCR：`白 的 鲁 克 ， 亚 遗 迹 新 的 游 戏` / `· 退 出 游 戏`；宿主 OCR：`…新的游戏 短退出游戏 / 新的游戏 - 退出游戏`**。关闭 gameGone 434ms/hostGone 436ms/mainFg 436ms/residual=[]。
  3. 裸启动对照（`bare-launch.ps1 -Key rux -ExeRel Game.exe -WaitSec 38 -ShotTimes '6,15,25,35'`，证据 `evidence\bare-rux-h18725\timeline.txt`、`shot-001..004.png`、`run-rux-bare.log` 对应 `bare-rux-run.log`）：t+1.21s `RGSS Player` 550×445（client 544×416），t+2.18s 稳定 646×509（client 640×480）；6/15/25/35s 四张截图 meanLuma=119.52/119.67/119.60/119.55、std≈63.7、colors≈2492–2508；OCR-zh 每次「魯克斯利业迹… —CTü化 新 的 游 戏 退 出 游 戏」。游戏本体/副本数据与运行库正常，窗口标题/比例正常。
- **根因候选（高置信，未改源码）**
  - `src\GTBox.App\NativeHostWindow.xaml.cs:580`：凡 `EngineId==vxace` 且未安装作弊补丁、`GTBOX_RGSS_INJECT!="0"`，嵌入并 `ResizeSessionToHost()` 后立即 `InitRgssInjectionAsync()`（L126-155）：等 4s → `RgssInjectionClient.TryAttachByGameWindow(session.GameHwnd, session.Process)`（远程线程注入 `GTBoxRgssProbe32.dll`/RGSSEval）→ 再等 30s 执行大段 Ruby。全局 grep `GTBOX_RGSS_INJECT` 仅命中 `NativeHostWindow.xaml.cs` L136(注释)/L217(能力展示)/L580(实际开关)，**该环境变量只关掉此注入分支**；关闭它同一副本即从黑屏恢复为正常标题，说明黑屏由注入链路（更高概率是 4s 时挂接/加载 32 位探针到 `RGSS301.dll`，或与 `NativeEmbedSession.cs:403-411` 的 vxace 固定只等 6000ms 的嵌入时序叠加）引起，而非游戏本体/窗口/比例问题。
  - 源码已有相关自述：`NativeEmbedSession.cs:403`「RGSS VX Ace 的窗口会早于引擎首帧初始化出现；若宿主立刻 SetParent/改窗口样式，实测偶发停在黑屏」→ 现有缓解是固定 `Task.Delay(6000)`；`NativeHostWindow.xaml.cs:136`「后续对照证实禁用注入（GTBOX_RGSS_INJECT=0）也会偶发启动黑屏，不能都归因于注入时序」。本轮 rux 结果：默认注入黑、禁注入亮，**至少本样本不能只归咎于偶发 SetParent；注入是可控触发因素**。
  - 另一 VX Ace 样本 hent 默认注入下能正常显示标题（t12 曾暗一下、t25 恢复），说明并非所有 VX Ace 必黑；可能与 rux 的 `System\RGSS300.dll`+`RGSS301.dll` 双库、游戏自定义分辨率/首帧耗时有关。H 的注入结果只写宿主内 `LogText`，落盘日志无「RGSS 注入桥已加载/失败」行，无法从日志确认 rux 卡在 attach 还是 Eval；需进一步取宿主内日志或临时插桩确认。
- **修复建议（按风险从低到高，先消息 lead 再改）**
  1. **最稳妥缓解**：VX Ace 默认不自动做运行时注入（改为显式 opt-in，或仅在用户按 F8/打开修改器时懒加载），至少对 `Library=RGSS300.dll`/双库或首帧未稳定的游戏跳过；保留补丁脚本人工作弊备选。若产品要求默认注入，需添加“注入失败/黑屏回滚”：attach 前/后对子窗做像素/响应探测，发现连续数秒近黑则立即 `client.Dispose()`、停止后续 Eval，并提示可重启或禁用注入。
  2. 延长/自适应 vxace 嵌入等待：不仅固定 6s，而等游戏完成首帧/窗口尺寸稳定（如两次 resize 后至少 2s 且子窗有非黑像素变化）再 `SetParent`；注入至少再等标题画面出现且稳定数秒后执行，并捕获 rux 的 4s attach 阶段是否单独导致黑屏。
  3. 回归门禁：rux（默认设置）H 嵌入 OCR 必须出现「新的游戏/退出游戏」或非黑像素阈值；hent 保持正常；再加 1 个普通 RGSS300 VX Ace 样本；`GTBOX_RGSS_INJECT=0` 仅作 A/B 诊断，不作为用户侧修复。
- **关闭行为**：rux 默认与禁注入均能关闭游戏、销毁宿主、主窗回前台、无残留（719–720ms / 434–436ms）；黑屏不伴随关闭卡死或进程泄漏。

## 2. 各样本实测细节

### 2.1 SRPG Studio `Netoria Tactics Revolution Femboy Carwyn Patch 2`
- 隔离副本 8 文件/533.7MB（`game.exe`、`data.dts` 467.8MB、`runtime.rts` 63.6MB、`language.dat`、`game.ini`、`system.dat`、`Walkthrough.rtf`、`Video\test.mp4`）。
- `evidence\netoria-h18725\result.json`/`timeline.txt`/`03-t10..t52.png`/`03-t10..t52.zh.ocr.txt`/`00-main.png`/`gtbox-final.log`：主窗 t+1.7s 出现（1280×860@320,110）；UIA 到「注入运行」并点击成功；宿主 t+0.01s；游戏 PID 38532 t+1.10s；t+4.27s `SUB hwnd=0x320D00 pid=38532 cls='game-win' title='Netoria Tactics: Revolu…'`；H 日志 `嵌入宽高比：客户区 1.778，窗口 1.708，启动 1.778 → 按设计比例等比处理`。t10/t22/t36/t52 宿主像素均 meanLuma=175.1 std=71.73 dark=0.0128 nearWhite=0.0113 colors=1236；OCR-zh/en 四次稳定：`Netoria Tactics … Revolution … New Game Continue Config … Netoria Tactics this Fall! Wishlist it on Steam today!`。关闭 543/545/545ms，`returnedToMain=True`、`residual=[]`、`appAlive=True`，主窗按钮恢复。
- 说明：首轮脚本的小 bug（`$hw.hostDescendants` 取错对象）导致 Netoria 未生成 game-win 子窗裁切 OCR/像素统计，只有宿主整窗；已于后续脚本修复（`$stageRec.hostDescendants`），rux/hent/kagachi 生效。tl;dr Netoria 未测独立裁切但宿主 OCR 已读清标题/菜单。

### 2.2 VX Ace `鲁克斯利亚遗迹`（rux）
见 §1。结构补充：`Game.ini` 为 GBK，`Library=System\RGSS300.dll`、`Scripts=Data\Scripts.rvdata2`、`Title=鲁克斯利亚遗迹1.4 —CT汉化`；`System\RGSS300.dll`(1,192,960)、`RGSS301.dll`(1,085,952)、`Fonts\VL-Gothic-Regular.ttf/VL-PGothic-Regular.ttf`、`Data\*.rvdata2` 183 个 map+Scripts.rvdata2 319KB、无加密归档。本副本自带 `Save09.rvdata2`，裸启动与 H 运行均未删改；未测试翻译回写/作弊面板。

### 2.3 VX Ace `HeNTeRia Chronicles Chap.1`（hent）
- 隔离副本 292 文件/274.8MB：`Game.rgss3a` 26,989,119、`Game.ini` 255、`Game.exe` 140,800；`System\RGSS301.dll`；额外资源目录 `11000010713a9c4_lunarea's resources/`、`Save Files Update6 20$+/`。
- `evidence\hent-h18725\result.json`/`03-t25-game.png` 等：宿主 t+0.02s、进程 t+2.03s、嵌入 t+5.50s；子窗 `RGSS Player`，标题 `HeNTeRia Chronicles (update 6 20$+ ver.)`，stage 裁切 1075×822（4:3 附近 1.308，H 按原生比例等比，左右 102/103 居中）；t12 子窗 meanLuma=3.65/std=11.1（加载/过场暗画面，主窗 OCR 已读到标题），t25/40/55 子窗 meanLuma=177.55/177.48/177.43、std≈77、colors 191–192；子窗 OCR `HeNTeRia Chronicles … Want … upcoming projects … Chapter 1 … Continue … Game`；宿主 OCR 同步确认。关闭 766/768/769ms、`returnedToMain=True`、residual=[]、appAlive=True。未见日志错误。结论：**默认注入下 VX Ace 归档样本可正常嵌入显示标题；未测试点 Start 后的正文/地图、存档与回写**。

### 2.4 Kirikiri `Kagachi-Sama, I Will Comfort You - Remaster`
- 隔离副本 25 文件/1.297GB 原样复制；`kagachikai.exe` 4,679,168、`data.xp3` 370.8MB、`events.xp3` 504.8MB、`voice.xp3` 415.4MB、`patch.xp3`、`plugin\*`、`Readme.txt`。
- `evidence\kagachi-h18725\result.json`/`timeline.txt`/`03-t10..t86.png`、`03-t*-game.png`、`03-t*-game.zh.ocr.txt`、`actions` 全记录：
  - 宿主 t+0.05s；`kagachikai.exe` PID 51404 t+1.06s；`TVPMainWindow` t+1.06s 初次子窗化 800×600，后续 t10 起为 `412,140,1096×822`（4:3，client 1096×822，winAspect=1.3333），宿主 1280×860 内容区左右各 92、t10–t86 几何稳定。H 日志 `嵌入宽高比：客户区 1.333，窗口 1.258，启动 1.778 → 按原生比例等比`。
  - 真实输入 9 项全部 `dispatched=True`：t19.69 子窗中心点击(960,551，真实 `SetCursorPos+mouse_event`)；t27.60 Enter；t30.02 Space；t37.92 子窗下方点击(960,650)；t48.06 Enter；t51.61 子窗中心滚轮 delta=-120×3；t61.49 Space；t68.84 中心点击；t72.44 Enter。输入由前台宿主上的 `keybd_event/mouse_event` 派发，动作前后前台句柄记录在 `result.json.actions`（多数保持 0x9A097C 宿主；滚轮前读到 0x0、后 0x150F3A，滚轮是否真正被游戏消费未证实）。
  - 画面：t10.57 主窗 meanLuma=234.96/std=54.52/nearWhite=.7019/colors=129，子窗 meanLuma=240.03/std=51.89/colors=106，OCR 为成人伦理/IPPA 审查声明；t22.83 主窗 meanLuma=40.4/dark=.8166，但子窗 meanLuma=152.68/std=97.54/colors=334（黑底白字声明）；t32.74 主窗 meanLuma=131.39/colors=892，子窗 meanLuma=114.96/colors=878，仍是免责声明文字；**t42.31 起主窗 meanLuma=139.39→139.44、colors≈2360–2370，子窗 meanLuma=122.96/std=65.78/colors=2564 稳定到 t86.32**，子窗 OCR 变为美术字标题碎片（`Lct ' Cö 小 叫 )6u 慰 奉 9 一 寝 亟 机 紂 淫 旌 哳 一`），说明已离开 logo/声明进入标题画面。**标题菜单项、语言选择、正文对白 OCR 均未取得**；无法确认是否显示中文/日文菜单或已有语言选择界面（未做文本增强 OCR；图像无法直接目视）。
  - 关闭：`gameGoneMs=3594 / hostGoneMs=3594 / mainForegroundMs=3594 / returnedToMain=True / residual=[] / appAlive=True / mainAfter.visible=True`。存活 90s+（最后采样 t+86.32，等待期 92s），无崩溃/退出/黑屏；「之前只到 maker logo」本轮通过真实点击+Enter+Space 已推进到标题阶段，未到正文。

### 2.5 GameMaker `wifes_bedroom_v1.5_win`：两份尾逗号 JSON 的提取缺口与安全容错
- 原目录只读 + 隔离数据 `data\cli-wifes`：
  - `gtbox-cli --cli info --game <原目录>`（`evidence\cli-info-wifes.txt`）：`通用文本（generic） 可提取=True（仅限散装文本兜底） 可回写=True（仅限这些散装文本文件）`，`只读探测到 447 条疑似正文/UI（9 个文件）`。
  - `gtbox-cli --cli extract`（`evidence\cli-extract-wifes.txt`）：`dialogue_alien 30 / android 18 / bratty 42 / bunny 29 / clown 26 / slime 15 / submissive 43 / tomboy 47 / language/lang_english.txt 197`，共 447；警告 `dialogue_priestess.json：The JSON array contains a trailing comma… LineNumber: 5`、`livestream.json：The JSON object contains a trailing comma… LineNumber: 8`。项目 JSON 实际 Segment.File 分组同为上述 9 文件/447。
- 内容判断（`new-engines2\games\wifes\dialogue\` 原文件只读）：`dialogue_priestess.json` 1,238 字节，为祭司角色对白（`"We must be fruitful and multiply."`、`"Your [PARTNER] will make a perfect vessel…"`、`"Embrace the holy seed!"` 等）；`livestream.json` 976 字节，为直播用户名/消息词池（`username_start/end`、`message_normal/sex/orgasm/waiting`）；与已提取的其它 `dialogue_*.json` 同构，非日志/模板/噪声。**属重要可译文本，应容错。**
- 独立容错探针（不改共享源码）：`tools\compat-new-engines2\json-probe\`（引用 Release `GTBox.Core.dll`，调用真实 `GenericTextFilter.IsLikelyGameText`；结果 `evidence\json-probe.txt`）：
  - `JsonNode.Parse(text, null, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip })` 对两文件均成功；与严格解析对照：priestess 严格 fail、容错 ok，**全文件 23 个字符串全部通过现有 `IsLikelyGameText`**；livestream 严格 fail、容错 ok，70 个字符串中 **67 个通过**，仅 `<3`、`:3`、`8======D` 3 个符号串被现有过滤器拒绝（既有策略，合理）。
  - 将容错解析的 `JsonNode` 用现有 Apply 同款 `ToJsonString`（缩进、UnsafeRelaxedJsonEscaping）序列化后严格 `JsonNode.Parse` 再解析：两文件均 `strict-valid+text-equal`（所有字符串内容/顺序完全保留，仅去掉尾逗号并规范化空白）。
  - 预计修复后：现有 447 条 + 新增 **90** 条 = **537 条/11 文件**（8 个现提取 dialogue 文件 250 + 新增 priestess 23 + livestream 67 + lang_english.txt 197；`names.json` 仍由适配器文件过滤跳过，不计入）。
- 建议最小改动（**仅建议，未改共享源码**）：在 `GenericAdapter.cs` 增加私有 `ParseJson(string text)`，内部 `JsonNode.Parse(text, null, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip })`，替换 `Extract` 第 43 行与 `Apply` 第 199 行的严格 `JsonNode.Parse(text)`；其余过滤/路径/回写逻辑不动。Apply 回写会把尾逗号去掉为严格合法 JSON（更兼容运行时），但会移除注释并重排格式；这两文件无注释，文本等值已验。建议新增单测：数组尾逗号、对象尾逗号、注释、字符串内含 `,}`/`//` 不误伤、Extract 条数 537、Apply 后严格可解析且译文保留、现有 Generic 过滤/回写测试全绿。**本轮未修改 GenericAdapter、未新增单测、未运行 1430+ 测试套件**（其他代理正在改共享树；triage 范围先不改）；也未验证游戏运行时是否读取外置 JSON，核心 UI 仍在 `data.win`，总体仍属有限支持。

## 3. 工具、环境与证据索引

- 新增（仅本任务作用域）：
  - `tools\compat-new-engines2\run-host-test.ps1`：从旧验收脚本适配 H1.87.25/`new-engines2` 隔离根；新增 `-SampleOffsets` 多时点采样、`-ActionsJson` 真实点击/按键/滚轮、子窗裁切截图+OCR+居中/比例统计、`-Tag` 分目录、日志错误关键字。只写 `new-engines2\data|home|evidence`；启动前检测已有 `GTBox.exe` 即中止；finally 只清理本次 H PID 与本次隔离副本内进程。
  - `tools\compat-new-engines2\bare-launch.ps1`：裸启动隔离副本（修正 WinProbe 窗口过滤误用 `.topLevel` 导致 RGSS 窗口漏检；改为 `.visible`）；隔离 `home\bare-<key>-h18725`。
  - `tools\compat-new-engines2\json-probe\{json-probe.csproj,Program.cs,lib\GTBox.Core.dll}`：独立只读尾逗号容错与 `GenericTextFilter` 统计探针（引用 `src\GTBox.Core\bin\Release\net10.0\GTBox.Core.dll` 23:26 构建副本；不改源码）。
- 隔离根 `E:\Downloads\DeepSeek\gtbox-compat-20261221\new-engines2\`：`games\{netoria,rux,hent,kagachi,wifes}` 从原件独立复制（或从只读旧隔离副本原样复制的未改内容，文件 mtime 保留）；`data|home\{key}-h18725`、`data\cli-wifes`、`home\bare-rux-h18725`；证据全部在 `evidence\`：
  - `netoria-h18725\{result.json,timeline.txt,00-main.png,00-runtime-process.json,03-t10..t52.png,03-t10..t52.zh/en.ocr.txt,03-t*.geometry.json,gtbox-before-close.log,gtbox-final.log}` + `run-netoria-h18725.log`
  - `rux-h18725\`（=禁注入对照）`result.json,03-t10.png,03-t10-game.png,03-t10-game.zh.ocr.txt,03-t20...`；`run-rux-noinject-h18725.log`；默认注入首轮 `run-rux-default-first-h18725.log`；`rux-h18725-default-rerun-aborted\`（撞进程中止，无证据价值）；`bare-rux-h18725\{timeline.txt,shot-001..004.png,shot-*.zh/en.ocr.txt}` + `bare-rux-run.log`
  - `hent-h18725\{result.json,timeline.txt,03-t12..t55*.png/ocr.txt,game.png/ocr}` + `run-hent-h18725.log`
  - `kagachi-h18725\{result.json,timeline.txt,03-t10..t86*.png,03-t*-game.png,03-t*-game.zh.ocr.txt,actions,gtbox-final.log}` + `run-kagachi-h18725.log`
  - `cli-info-wifes.txt`、`cli-extract-wifes.txt`、`json-probe.txt`
- 复核时间线（H 串行，仅隔离）：netoria 00:09:37–00:10:48；rux 默认 00:14:30–00:15:47（期间裸 rux 00:18:49–00:19:28、复测 00:22:40–00:23:19）；hent 00:25:16–00:26:31；kagachi 00:33:26–00:35:06；rux 禁注入 00:37:34–00:38:14。wifes CLI/探针在间隙只读原目录/隔离副本，不占桌面。
- 约束遵守：无共享产品源码修改（`git status` 中 `src/GTBox.*`、`experimental/*`、其他工具改动均为其他代理并行产物）；未启动/写入 H 真实数据；未动原件；未 commit/push/Release/签名；未联网；未改版本号。

## 4. 未验清单（如实）
1. rux 黑屏根因未做插桩定位到 injector 的 attach/load 与 Eval 具体阶段；默认注入首轮只有 stdout 日志（原始 JSON 目录被对照跑覆盖），未成功重跑第二次；也未测试其它 VX Ace 游戏是否普遍受影响（hent 默认正常）。修复方案未实施/未回归。
2. Netoria 仅到标题，未真实点击 New Game/Continue 进入游戏正文、存档与更长时间稳定性；无独立子窗裁切 OCR（宿主 OCR 已取到标题/菜单）。
3. HeNTeRia 仅到标题（t25–55），未点 Start 进正文/地图，未测 t12 暗画面根因、存档/作弊注入/F8。
4. Kagachi 已推进至标题但未取得可读菜单项/语言/正文 OCR；wheel 是否被游戏消费未证实；未做图像放大/日文 OCR 精修、未验证开始新游戏后的正文与存读档。
5. wifes_bedroom 未做 H/裸启动真机运行，未实际修改 GenericAdapter 或跑全套测试，未验证 GameMaker 运行时读取被改写的 dialogue JSON；data.win 内 UI/文本仍不支持。
6. HoleDweller 等其它清单外样本不在本任务范围，未重测。
