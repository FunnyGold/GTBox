# MZ 回归复核报告（H 1.87.24，2026-12-21 晚）

任务：task-100（owner `mz-nw-finish-dev`，已 claim/completed）。对象：1.87.23 回归中 **Mogitate 整窗 OCR 为空**是否为新 stretch shim 导致的画面回归；并顺带用 **真实 H 安装版 1.87.24** 复测 NTR Hunter、连公主、PokeBreeder。  
范围：只读隔离副本与 H 实际安装文件；不改产品代码/版本/其它引擎；不 commit/push/Release/签名；不联网；不碰原件与 H 真实数据。**结论：未发现需修复的回归，产品代码本轮零改动。**

## 1. 被验可执行文件（真实 H，非 Debug 重建）

- 路径：`H:\Game\Other\GTBox\GTBox.exe`（真实运行进程 `00-runtime-process.json` 的 path/sha256 与 H 一致，`pathIsHInstall=True, hashMatchesH=True`）
- 大小 72,086,731 B，mtime 2026-12-21 21:28:46，`ProductVersion=1.87.24+6de8e2ea126e2d695fd43af3ceb495f4066c4f31`，`FileVersion=1.87.24.0`
- SHA-256：`1EB823F101C6D1BA7AD97731057012D53FC22CF554EA9099BBD1517FF8635CDE`
- 运行方式：真实 GTBox 主窗 UIA 点「注入运行」→ 宿主窗口按计划秒点多帧截图/OCR/几何/像素 → UIA 关闭宿主 → 主窗回前/残留检查；独立 `GTBOX_DATA_DIR`/`APPDATA`/`TEMP`/WebView2 UDF 位于 `E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\mzrecheck`（仓库外）。游戏副本只读。本轮未另建 Debug，全部数据来自 H1.87.24 真机。
- 隔离副本：Mogitate/MV nursery/Twine 复用原有 `triage\games\`；本轮从 `E:\Other\Game\...` 只读复制 NTR Hunter、连公主、PokeBreeder 到 `triage\games\ntrhunter|princess|pokebreeder`（均在仓库外、未改原件、未把大副本放入仓库）。

## 2. 结论先行：Mogitate OCR 为空不是画面/布局回归，是新等比画布下**整窗 OCR 漏识别**

1. **1.87.22 基线（隔离 Debug 1.87.22 的标题帧，`tools\compat-mz\evidence\after-final`）**：Canvas **816×624** 居中于 1264×822 客户区（客户区列 224..1039、行 99..722），四周黑边；canvas 内平均亮度 ≈ **181.8**，整窗 meanLuma **92.97**、colors 1112；整窗 zh OCR：`Mogitate Bearing Fruit v 1 刀 1 重 新 开 始 继 续 游 戏 选 项 回 想 模 式 阅 读 我`。
2. **1.87.23 首次回归帧（隔离 Debug，`tools\compat-mz-nw\evidence\mogitate\03-host.png`）**：Canvas 变为 **1074×822**，铺满客户区高度、水平居中（客户区列 95..1168、行 0..821，中心 x=631.5=客户区中心），左右黑边各约 95px。816×1.3173≈1074.9、624×1.3173≈822，即设计 816×624 按 `min(1264/816, 822/624)=1.3173` 等比放大。**canvas 内平均亮度仍 ≈181.8**（与旧帧相同），整窗 luma 因画布面积由 49% 升到 85% 而升高至 155.38/1536 色。整窗 OCR 空，但对该帧**直接裁剪菜单区**（整窗 x=900..1100,y=465..770，未缩放）OCR 即得到 `重 新 开 始 继 续 游 戏 选 项 回 想 模 式 阅 读 我`；`canvas_2x` 也得到全部菜单。→ 文字实际存在且可读，空只是整窗 OCR 对放大后布局的漏识别。
3. **H 1.87.24 真机多帧（本轮，`mogitate-h18724`）**：在宿主出现后计划 30/45/60/75s 截图（实际完成时间 t+37.24/54.21/65.75/80.77s，含截图/OCR耗时）。四帧像素、几何、OCR 如下：

| 帧（计划） | 整窗 meanLuma / std / darkRatio / colors | 客户区(1264×822)内 canvas 实测 | canvas 平均亮度 | 整窗 zh OCR | 菜单裁剪(200×305, native) zh OCR |
|---|---|---|---|---|---|
| t30 | **155.34** / 84.70 / 0.135 / **1530** | 列 95..1168 **宽1074**；行 0..821 **高822**；中心 631.5 | **181.56** | `Mogitate Bearing Fruit VI 刀 1 继 续 游 戏 i 选 项 回 想 模 式 阅 读 我`（漏「重新开始」） | `重 新 开 始 继 续 游 戏 选 项 回 想 模 式 阅 读 我` |
| t45 | **155.32** / 84.72 / 0.135 / **1526** | 列 95..1168 宽1074；行 0..821 高822；中心 631.5 | **181.53** | **空** | `重 新 开 始 继 续 游 戏 选 项 回 想 模 式 阅 读 我` |
| t60 | **155.45** / 84.63 / 0.135 / **1539** | 列 95..1168 宽1074；行 0..821 高822；中心 631.5 | **181.68** | **空** | `重 新 开 始 继 续 游 戏 选 项 回 想 模 式 阅 读 我` |
| t75 | **155.47** / 84.59 / 0.135 / **1535** | 列 95..1168 宽1074；行 0..821 高822；中心 631.5 | **181.59** | **空** | `重 新 开 始 继 续 游 戏 选 项 回 想 模 式 阅 读 我` |

- 四帧整窗 OCR 的英文也只 t30 有 `Mogitate Bearing Fruit vl.01`，t45/60/75 空；但**菜单裁剪 native 四帧全部稳定识别全部五项中文菜单**（`菜单_2x` 也基本全中；`canvas_2x` 在 t30/60/75 全中、t45 漏首项；缩回 816×624 四帧稳定识别 5 项中的主要项）。裁剪图 `tNN_menu_native.png`、原始整窗 `03-tNN.png`、逐帧 `03-tNN.zh.ocr.txt`/`.en.ocr.txt` 已归档。
- 因此：**stretch shim 确实作用于 Mogitate**（`Graphics._defaultStretchMode` 原始实现返回 false → shim 置 true → RMMZ 自身 `_realScale=822/624=1.317307…`，canvas 1074×822），但这是**按设计等比放大并居中**，不是拉伸/裁切/错位/黑屏；文字/菜单完整存在，画面亮度与旧帧 canvas 内亮度一致（约181.5–181.8）。t45–75 整窗 OCR 空是识别问题（同一静止画面 t30 能部分识别、裁剪每帧皆全中），不是等待晚或场景切换；四帧黑边/尺寸/亮度稳定，无闪烁/崩溃。**无需修改或回退 shim。**

## 3. H1.87.24 顺带复测（全部真实 H，同一 SHA）

### 3.1 NTR Hunter 1.4.0（P0 修复未回归）

- host 出现 t+1.03s；t30/t45/t60 计划帧实测 atSec 31.54/47.37/61.35。
- **t30/t45（干净帧）**：整窗 meanLuma **100.76 / 100.23**、std 62.46/61.82、dark .1271/.1271、colors **944/927**；zh OCR 均 `NTR Hunter•I.4.O New Game [Confinuei Options`，en 均 `NTR Hunter-1.4.0 New Game [Confinue) Options`（New Game/Continue/Options 可辨，OCR 未识别 Quit Game 与之前一致）。画面亮标题菜单，非黑屏。
- **t60 受并发干扰**：当时桌面另有其他任务置顶窗口（OCR 混入 `Sunmeadow Ranch-win32-x64` 等无关文字，luma 112.64/colors906）；该帧不作干净标题判据，仅证明仍无崩溃。
- `hosttrace.live`：**0 处 `ReferenceError` / `process is not defined`**；有 1 条 `level:"error"` 为既有的 `Permissions policy violation: unload is not allowed in this document`（rmmz_managers.js 卸载监听，非 JS 异常）。
- 几何：t30/t45 客户区内容列铺满 0..1263(1264px)、行 51..770(720px 高，上下各51px空白)，与1.87.23 一致——**NTR 仍为原生 1280×720 居中、左右各约8px裁切的已知残留**（VisuMZ 已自定义 `_defaultStretchMode`，shim 按设计未覆盖），非新回归。
- 关闭：gameGone **827ms**、hostGone **830ms**、主窗前台 **830ms**，`returnedToMain=True`、残留游戏进程 0、主窗仍存活且按钮 18。较 1.87.22 隔离环境 406–408ms 慢，当轮桌面有其他 GTBox/应用并发，仍 <1s 且返回/无残留正常。

### 3.2 连公主（1200×960）：等比画面三帧稳定

- host 出现 t+1.63s；t30/t42/t55 实测 atSec 39.03/58.32/88.67（并发环境下截图/OCR较慢，但三帧独立完成）。
- 像素：整窗 meanLuma **144.71 / 144.16 / 144.77**，std 90.21/90.52/90.20，dark .176/.176/.176，nearWhite .1347，colors **1767/1752/1774**。
- 几何（客户区坐标）：三帧均 **列 118..1145 → 宽 1028px，行 0..821 → 高 822px，中心 x=631.5=客户区中心**。即整窗 x=126..1153，左右黑边各 118px；1200×960×0.85625=1027.5×822 → 1028×822 居中，比例 1.2506≈1.25，**完整等比、无上下裁切、无二次缩放**；与 1.87.23 结果一致，未回归。
- OCR：三帧 zh 均 len=77，仅辨出 `[RPG.AI}R 化 ] 连 公 主 大 人 也 能 到 ...` 等片段，标题/菜单其余乱码（en len=8 无效）；本项只证明画面几何，不宣称 OCR 通过。
- 关闭：gameGone **1713ms**、host 1717ms、主窗前台 1717ms，returned=True、残留 0、主窗存活、按钮 18；较上轮445ms慢，并发负载下仍正常返回无残留。trace 0 RefError/process；1 条既有 policy violation error。

### 3.3 PokeBreeder（游戏自定义 stretch，未二次缩放）

- host 出现 t+3.13s；t20/t30/t40 实测 atSec 23.36/33.46/43.65。
- 像素：整窗 meanLuma **93.33 / 90.59 / 93.33**，dark .0033/.0034/.0033，colors **2192/2190/2192**；t20/t40 为 PRESS START 亮帧，t30 为同场景无 PRESS START 的闪烁帧（仍正常标题画面）。
- OCR：t20/t40 en `PokeBreeder BREEDER. Tech Demo Update I PRESS START Patreon All characters in this game are 18+. Discord`（zh同含 PokeBreeder/PRESS STRRT/Patreon/Discord）；t30 OCR 标题/Patreon/Discord 无 PRESS START，与闪烁帧一致。
- **t40 截图 SHA-256 前16位 `A25657AE9B8C7854` 与修前 H1.87.22 证据 `tools\compat-new-unity-rpg\evidence\pokebreeder-h18722\03-observed.png` 及隔离 Debug1.87.22 上一轮 `A25657AE9B8C…` 完整一致**（逐字节相同帧），直接证明游戏自定义 stretch 逻辑未被 shim 触碰、无二次缩放/画面变化。
- 关闭：gameGone **668ms**、host **670ms**、主窗前台 670ms，returned=True、残留 0、主窗存活、按钮 18；trace 0 RefError/process；1 条既有 policy violation error。

## 4. 未验 / 说明

- 本轮未重跑 Abyssal、MV nursery、Twine Ashfall（1.87.23 已验正常；本轮时间集中 Mogitate 多帧与 NTR/连公主/PokeBreeder 真机）。未重跑 `rj01534777` 等其它 MZ，未做 selftest（非本复核范围，无产品代码变化）。
- 仅在 H1.87.24 真机上验证；未做人工目视，判断依据像素统计/画布边界/OCR 原文/窗口进程数据。
- 并发环境：测试期间桌面有其他任务的 GTBox/窗口进程。NTR t60 明确被无关窗口文字污染，已剔除；Mogitate 四帧几何/亮度稳定且 OCR 无无关文字，连公主三帧指标一致、PokeBreeder t40 与旧证据哈希一致，均可用。`run-multi.ps1 -AllowOtherGtbox` 仅解除“已有 GTBox.exe 即中止”的防串扰检查，不改变被测逻辑。
- H1.87.24 中 Mogitate 用设计 816×624 的游戏在 1264×822 宿主等比放大到 1074×822（1.3173倍，左右各约95px黑边），属于预期的等比 contain/letterbox 显示，不是非线性拉伸；若未来需要“小画布不放大”视觉策略是产品选择，不是本次回归 bug。

## 5. 工具与证据（均在仓库内，只写本任务作用域）

- 脚本/说明：`tools\compat-mz-recheck\run-multi.ps1`（多帧截图/OCR/几何/关闭回归；源自 task-91 脚本改造，UTF-8 BOM）、`analyze-mogitate.py`（测量画布与生成菜单裁剪）、`README.md`。
- 归档 `tools\compat-mz-recheck\evidence\`：
  - `mogitate-h18724\`：H1.87.24 四帧 PNG、逐帧 OCR txt、geometry、hosttrace、timeline、result，及 `ocr-crops\t30|45|60|75_menu_native.png`；
  - `mogitate-18722-baseline\`：1.87.22 隔离 Debug 标题帧证据；`mogitate-18723-before\`：1.87.23 空 OCR 原帧证据；`mogitate-18723-analysis\`：该帧整窗/画布2x/回缩816×624/菜单裁剪等9张；`mogitate-ocr-matrix.txt`：整窗 vs 裁剪 OCR 对照；
  - `ntrhunter-h18724\`、`princess-h18724\`、`pokebreeder-h18724\`：三样本 H1.87.24 各帧 PNG、OCR、geometry、result、timeline、hosttrace.live、关闭前后截图/按钮等。
- 原始隔离运行目录（仓库外）：`E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\mzrecheck\`（evidence/logs/data/home/analysis）；旧 1.87.23 证据 `tools\compat-mz-nw\evidence\mogitate\` 仅读取复制、未改动。
