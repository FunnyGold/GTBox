# GTBox 1.87.26 最终安装版定向真机验收（2026-12-22）

> 子任务 task-112（release-18726-verifier）。对象：真实 H 安装版 `H:\Game\Other\GTBox\GTBox.exe`，只读，不启动 Debug/开发构建替代。全程简体中文记录；未改产品源码/版本/打包，未 commit/push/Release/签名，未联网，未触碰原件或 H 真实数据。

## 0. 结论

| 验收项 | 结论 | 关键证据 |
|---|---|---|
| ① VX Ace 鲁克斯利亚遗迹，H1.87.26 默认不设 `GTBOX_RGSS_INJECT` | **PASS（两轮默认路径均亮起，无探针，关闭回主窗无残留）** | r2 默认 run：子窗 `RGSS Player` 1096×822；t10/22/35/40 luma **126.47/126.66/126.67/126.64**、colors **2570/2580/2581/2583**；各阶段 tmp 空、游戏模块 7 个中 `GTBoxRgssProbe`=0；关闭 game/host/main 350/352/352ms、残留 0 |
| ② MZ Mogitate quick，真实 H1.87.26 | **亮屏/嵌入/存活/关闭未回归（PASS）；OCR 本次不作为正证** | H 子孙树内 `Chrome_WidgetWin_1` 标题「春花结实好时光 v1.01」1264×822；t12/t24 luma **153.62/153.54**、colors **1590/1588**（与 1.87.25 实测 153.61/1589 同量级）；关闭 432/434/434ms、残留 0 |
| ③ H CLI 文案/告警抽查 | **PASS（XUnity usage + 已装/新装分支；godotoverlay run-copy 对已有小项目输出新告警）** | XUnity 已装「已装，跳过（--force 可重装）」、全新「已随 BepInEx 一并复制安装完成」；BDCC run-copy exit 0，stdout 明示按扩展名的白名单/未写入计数，元数据 Written=210/Skipped=0 |

H 身份：`ProductVersion=1.87.26+70a21a351fe58d794853a83609ffab0ffdb6f2a3`；`GTBox.exe` SHA-256 `123FA2FB5F2039170810E0C9685084C024DF1CBCFAD6E13C38F96286674D31CB`，大小 72,100,891 B；`build-info.json` 版本 1.87.26、sourceCommit 70a21a35…、Release/win-x64。`gtbox-cli.exe` ProductVersion 同为 `1.87.26+70a21a3…`。验收前后 H exe 哈希相同。

## 1. 隔离与工具

- 所有运行数据在外部自有隔离根 `E:\Downloads\DeepSeek\gtbox-compat-20261221\release-18726-verify\`：`games\` 为重新复制的 rux（494.7 MB）与 mogitate（679.4 MB）；每次 run 由 harness 重建 `data\<key>-h18726-<Tag>\`、`home\...\AppData\{Roaming,Local}`、`Temp`，不进入仓库、不使用 H 数据或原件。
- 复用的真机 harness 源：`tools\compat-vxace-black\run-host.ps1`；复制为 `tools\compat-verify-18726\run-host.ps1`，仅改：自有 runnerRoot/命名/verifier、并发保护（只拒绝同为 H 安装 exe 的已运行实例，记录其他 GA 进程）、默认子进程移除 `GTBOX_RGSS_INJECT`、每阶段新增探针观测（隔离 data\tmp 列表、游戏进程已加载模块枚举）、记录关闭前 tmp。未改产品文件。
- harness 以 `ProcessStartInfo` 直接启动真实 H，`WorkingDirectory=H 安装目录`，设 `GTBOX_DATA_DIR`/`APPDATA`/`LOCALAPPDATA`/`TEMP`/`TMP`/`USERPROFILE`；实跑 runtime exe 路径/哈希与 H 比对一致。UIA 对真实主窗点「注入运行」/「关闭」；子窗像素取自宿主内嵌子窗口裁图，OCR 为 OcrRead（zh-Hans-CN/en-US）。
- 所有本轮 H 宿主 PID（rux r1、rux r2、mogitate）与隔离游戏进程在收尾时均已不存在；03:03 出现的 `GTBox.exe`（PID 30636，路径为仓库 `src\...\bin\Debug\...`）是其他并行 agent 的 Debug 进程，不属于本轮真机验收。

## 2. VX Ace 鲁克斯利亚遗迹（真实 H1.87.26 默认路径）

### 2.1 主证 r2：`Tag=H18726-default-r2`

`requestedInject=''`（不传 `-Inject`，子进程显式删除该环境变量）；H 启动 PID 18216；隔离游戏 `PID=30260`（来自自有 `games\rux` 副本）。嵌入子窗：类 `RGSS Player`、标题 `鲁克斯利亚遗迹1.4  —CT汉化`、屏幕 rect `412,140,1096,822`、客户区 `1096×822`（窗口比例 1.269 是含边框；客户区 1.333 原生等比）。

| 采样（click 后经过秒） | 子窗 meanLuma | stdLuma | distinct colors | 子窗 OCR（原样） | 整宿主窗 OCR 关键项 | 探针检查 |
|---|---:|---:|---:|---|---|---|
| t10（11.62s） | 126.47 | 59.11 | 2570 | `· 退 出 游 戏` | 「新 的 游 戏 - 退 出 游 戏」 | tmp 文件 0、探针 DLL 0；游戏模块 total=7、匹配 0 |
| t22（23.46s） | 126.66 | 58.96 | 2580 | `白 的 鲁 克 ， 亚 遗 迹 新 的 游 戏` | 「新 的 游 戏…退 出 游 戏」 | 同上 |
| t35（36.20s） | 126.67 | 58.96 | 2581 | `的 鲁 克 ， 亚 遗 迹 一 0`（本次 OCR 漏读菜单下半） | 「新 的 游 戏 - 退 出 游 戏」 | 同上 |
| t40（41.50s，补采） | 126.64 | 58.97 | 2583 | `白 的 鲁 克 ， 亚 遗 迹 新 的 游 戏` | 「新 的 游 戏 - 退 出 游 戏」 | 同上 |

- **亮起**：四个时点子窗 meanLuma 126.47–126.67、colors 2570–2583，与 H1.87.25 正常亮屏/禁注入对照（126.46–126.66 / 2570–2580）同量级，远离历史黑屏 5.51/8 色。整宿主窗三目标时点均 OCR 到「新的游戏/退出游戏」；子窗 t10 读到「退出游戏」、t22/t40 读到「新的游戏」，t35 明亮且仍有标题但子窗 OCR 漏读两菜单项，需如实标注（不是黑屏或空画面）。
- **无探针**：t10/t22/t35/t40 每阶段 `data\rux-h18726-H18726-default-r2\tmp\` 全部为空（0 文件，探针 DLL 0）；同时用 `Get-Process -Module` 枚举游戏进程成功（totalModules=7，匹配 `GTBoxRgssProbe` 的模块为 `[]`）；关闭前 tmp 列表 `[]`；收尾递归扫描本 run 隔离 data，0 个名称含 `RgssProbe` 的产物。隔离日志仅有接管检查/启动器追踪/嵌入比例几行，无 RGSS/探针注入或等待记录。**默认路径未加载探针**由文件与进程模块两路正证，而非仅凭日志缺行。
- **关闭回前**：UIA「关闭」命中；gameGoneMs=350、hostGoneMs=352、mainForegroundMs=352；`residualGamePids=[]`，旧宿主窗口不存活，主窗 visible=true/iconic=false/isForeground=true（rect 320,110,1280,860），前景进程 GTBox，标题「GTBox — 游戏翻译工作台」。宿主仍留在主窗（appAlive=true）；harness finally 收起本次 H 后，全机无本轮残留。

### 2.2 首轮 r1：`Tag=H18726-default`（同样默认、未黑，但子窗被翻译浮层遮盖，单独如实记录）

H PID 52280，RGSS Player 1096×822 rect `412,140,1096,822`。

| 采样 | 子窗 meanLuma/std/colors | 观测 |
|---|---|---|
| t10（11.33s） | 39.60 / 29.99 / 74 | 子窗区域拍到 GTBox 的 `[GT 译] Attention! This game is intended FOR ADULTS ONLY! …` 翻译浮层（暗底白字，非黑屏）；整窗 OCR 仍读到「新的游戏 - 退出游戏」 |
| t22（23.04s） | 39.60 / 29.99 / 74 | 同上 |
| t35（36.03s） | 126.55 / 59.03 / 2572 | 浮层消失，子窗真实标题画面；子窗本次 OCR 空，整窗仍读到「新的游戏 - 退出游戏」 |

r1 各阶段 probeCheck tmpProbeDlls=0、tmpAll=0、游戏探针模块 0；收尾隔离 data 递归 0 个 RgssProbe；关闭 game/host/main 345/346/346ms、残留 0、主窗回前。**r1 的 39.6/74 不能当作普通标题像素，也不能当作黑屏**：整窗 OCR 从 t10 起有中文标题菜单，t35 去除覆盖后子窗恢复典型 126.55/2572；历史 H1.87.25 也发生过共享桌面浮层/截屏干扰，r2 已提供无浮层的干净主证。两轮都未复现黑屏，仍不据此给黑屏概率的统计结论。

## 3. MZ Mogitate quick（真实 H1.87.26）

`Tag=H18726-default`，H PID 12840；使用自有 `games\mogitate` 隔离复制。宿主子孙树可见 pid=21032 的 `Chrome_WidgetWin_1`，窗口标题 **「春花结实好时光 v1.01」**，rect `328,140,1264,822`、客户区 `1264×822`；宿主另有对应 Static/Chrome_WidgetWin_0/Chrome_RenderWidgetHostHWND 子窗（同一区域）。harness 自动选最大游戏子窗记录为 `Intermediate D3D Window`（D3D 中间层无标题，历史同 harness 亦如此）。

| 采样 | 子窗 luma/std/colors | 观测 |
|---|---|---|
| t12（click 后约 13s） | 153.62 / 85.80 / 1590 | 宿主内 MZ 子窗存在并可见；子窗 OCR 仅噪声 `u 2 ^ 0`，整窗 zh/en OCR 本次为空 |
| t24（约 25s） | 153.54 / 85.85 / 1588 | 同上；进程存活、画面帧非黑 |

与 H1.87.25 修复后实测 MZ（luma 153.61/153.57、colors 1589/1592，且同样子窗 OCR `u 2 ^ 0`）以及 1.87.22 已验证的 MZ 标题量级一致。**判定**：嵌入几何、亮屏、存活、关闭均未回归；**限制**：本次整窗 OCR 没读出菜单，不以未取得的 OCR 文本声称「菜单 OCR 正证」，也不能仅凭均值完全排除内容变化。关闭 UIA 命中后 game/host/main **432/434/434ms**，残留 0、主窗 visible/foreground 返回；收尾无本轮残留。

## 4. H CLI 文案/告警抽查（只读/隔离夹具）

CLI 为真实安装 `H:\Game\Other\GTBox\gtbox-cli.exe`，每次设自有 `GTBOX_DATA_DIR`、`APPDATA`、`LOCALAPPDATA`、`TEMP/TMP`。

### 4.1 XUnity 安装文案（离线 `--from`，不联网）

- 无 `--game`：`H gtbox-cli --cli xunity --install` exit 1，按预期输出用法和说明：`用法：xunity --install --game <游戏目录> [--port 8731] [--from <BepInEx目录>] …`；字体仅认系统已装字体族；装什么=BepInEx（注入框架）+XUnity.AutoTranslator；第三方 dll 不在 GTBox 分发，默认官方 Release 或 `--from` 本地；安装后自动写 `AutoTranslatorConfig.ini（Endpoint=CustomTranslate，指向 xunity-serve）`。
- 夹具：将既有 `main-gui-godot\xunity\game`（A Small Village，27.1 MB）复制到自有 `fixtures\xunity-game`，只改该副本。离线源 `gtbox-compat-20261221\other\offline\xunity-bepinex5`（含 BepInEx）。
- **已装分支** exit 0：`游戏：…\fixtures\xunity-game`、`构建：Mono`、`BepInEx：已装，跳过（--force 可重装）`、`XUnity：已装，跳过（--force 可重装）`、`字体：使用系统字体族 Microsoft YaHei（OverrideFont/FallbackFont）`、`配置：已更新 …\AutoTranslatorConfig.ini`；末尾给出抽文本/起 `xunity-serve`/卸载说明。
- **新装分支**：仅删除自有副本中的 `BepInEx`、`winhttp.dll`、`doorstop_config.ini`、`.doorstop_version`，再跑 `--cli xunity --install --game <自有副本> --from <离线源> --port 18731` exit 0：`BepInEx：从本地复制 4 项（…\xunity-bepinex5）`、**`XUnity：已随 BepInEx 一并复制安装完成`**、字体 Microsoft YaHei、`配置：已新建 …\AutoTranslatorConfig.ini`。落盘配置实测 `[Service] Endpoint=CustomTranslate`、`Language=zh`、`FromLanguage=en`、`OverrideFont=Microsoft YaHei`、`FallbackFont=Microsoft YaHei`。未启动该 Unity 游戏/未验证实际翻译显示，不声称运行时验收。

### 4.2 Godot 安全副本对已有项目输出新覆盖告警

- 隔离准备：把既有 BDCC 小项目元数据/旧副本复制到自有 `data\cli-godot`，删除自有目录下旧 `godot-run`；项目 JSON 的 `GameId=4824…` 对应旧路径，H CLI 当前解析 pristine 副本 `BDCC.exe` 的 `LibraryStore.ComputeId`=`7e990f965d2d63f06fdcc0b37d5e0598`，因此把复制的 project JSON 另存为匹配 ID（`project.before.json` 的副本）以令 H 能加载已有 46,801 条项目；未改原件/原夹具/仓库数据。首次未匹配时 H 如实返回 exit 2「还没有译文：先跑 extract + translate。」，不计为告警证据。
- 命令：`H:\Game\Other\GTBox\gtbox-cli.exe --cli godotoverlay --game <gtbox-compat-20261221\new-godot-runcopy\pristine-bdcc> --run-copy`；H CLI **exit 0、总耗时 6.7s（构建自报 3.8s）**，只写自有 `data\cli-godot\godot-run\7e990f…\`，未启动副本 exe（本项只验CLI输出，不冒称真跑）。
- **stdout 实测新告警**：
  - `res://DonationInfo.json：210 处`、`! 已重打包 BDCC.pck，改了 1 个文本文件。`
  - `! 安全文本模式项目条目按扩展名（全部 46801 条）：.tscn 40840 条、.txt 4534 条、.tres 1217 条、.json 210 条。`
  - `! 非安全写回白名单的条目共 42057 条：文本场景 .tscn…40840 条（其中已填译文 0 条，本次不写入、保持原文）、文本资源 .tres…1217 条（其中已填译文 0 条，本次不写入、保持原文）。安全文本白名单只含 .json/.csv/.txt/.tsv/.po/.pot 等纯文本与 i18n 表；.tscn/.tres 是文本场景/资源格式（不是二进制 .gdc/.scn/.res，但需要 Godot 资源系统重建，安全副本不改写）；.gdc/.scn/.res 是编译脚本/二进制场景/二进制资源，同样不改写、不重压缩。`
  - `! 项目共 46801 条，只有 210 条已填译文，其余 46591 条尚未翻译（不写入）：其中非白名单类型 42057 条（安全副本不会写回，即使以后翻译也需原生桥/专用方案）、白名单或 i18n 共 4534 条（可安全写回，待翻译）。`
  - `! 已填译文 210 条：实际写入 210 条，跳过/未匹配 0 条。`
  - 收尾复述改了 1 个白名单纯文本文件/210 处、未改非白名单、**「启动兼容性以真实启动验证为准」**。元数据 `gtbox-run-copy.json` 实测 `FilledTranslations=210`、`WrittenTranslations=210`、`SkippedOrUnmatched=0`、`ProjectEntriesTotal=46801`、`ProjectEntriesByExt={".json":210,".tres":1217,".tscn":40840,".txt":4534}`、`UnwrittenByReason={}`。新告警在 stdout 已正证；本轮未复验 run-copy 的实际启动/画面。

## 5. 限制与未验

1. rux 只跑两轮默认日期样本，两轮都亮，不能量化历史偶发黑屏概率；本轮未设 `GTBOX_RGSS_INJECT=1` 回归 opt-in/探针、F8、作弊脚本安装等路径。
2. r1 子窗被 GTBox 翻译浮层盖住；r2 干净主证的 t35 子窗 OCR 漏读菜单两项，但整窗三个目标时点均有菜单 OCR、t10/t22/t40 子窗 OCR 有标题/菜单项，且几何/像素稳定；没有把 r1 的浮层误判成黑屏或标题像素。
3. MZ quick 本次 OCR 未读出菜单文本（历史旧 Debug 本次子窗同噪声）；只对亮屏/嵌入/存活/关闭给出未回归判断，内容 OCR 不作正证。
4. CLI 抽查是 H 安装 `gtbox-cli.exe` 的用法/离线安装/已有项目告警文本与配置落盘，不等同于重新安装 H、不重建大包、不启动 Unity/Godot 实跑，不覆盖 XUnity 富文本转义新逻辑的运行时验收。
5. 验收期间其他 agent 并行改仓库/跑开发构建；本任务未触碰、未清理其变更或进程。本轮仅新增 `tools\compat-verify-18726\` 与本报告。

## 6. 证据与复跑

- 工具：`tools\compat-verify-18726\run-host.ps1`（用法：`-Key rux|mogitate -Tag <唯一Tag> -WaitSec 70 -SampleOffsets "10,22,35"`；默认不传 Inject；`-ExePath` 默认真实 H）。隔离输出在外部 `E:\Downloads\DeepSeek\gtbox-compat-20261221\release-18726-verify\evidence\`，完整原始 PNG/日志/result 保存在外部根（避免大副本入库）；小而可移植的核心证据已收进仓库 `tools\compat-verify-18726\evidence\`。
- 仓库内证据：`evidence\rux-r2\{result.json,timeline.txt,gtbox-before-close.log,03-t*-game.zh.ocr.txt,03-t*.zh.ocr.txt,03-t35-game.png,…}`（主证）；`evidence\rux-r1\…`（首轮浮层）；`evidence\mogitate\…`；`evidence\cli-xunity\{usage.out.txt,already-installed.out.txt,fresh-install.out.txt,AutoTranslatorConfig.fresh.ini}`；`evidence\cli-godot-runcopy\{run-copy.out.txt,gtbox-run-copy.json}`。
- 外部原始主证目录：`release-18726-verify\evidence\rux-h18726-H18726-default-r2\`、`…\rux-h18726-H18726-default\`、`…\mogitate-h18726-H18726-default\`；隔离 data/logs/tmp 对应 `release-18726-verify\data\...`。
- 验后完整性：H exe SHA-256 未变；本轮无 H/隔离进程残留；产品/版本/打包未改，未 commit/push/Release/签名，未联网。
