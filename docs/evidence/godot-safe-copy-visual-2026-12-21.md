# Godot 安全副本实际画面验证与扩展样本 — 证据报告（2026-12-21，task-79）

范围：在独立隔离目录验证 `GodotRunCopy` 安全副本的真实画面/输入/OCR，并扩展 Sachiko、Interdimensional、Zombie Survival、魅魔庄园样本。
只读原始样本与主工作副本；写入仅发生在 `E:\Downloads\DeepSeek\gtbox-compat-20261221\godot-visual\`、`tools\compat-godot-visual\`、`docs\evidence\godot-safe-copy-visual*\`。未改产品源码/版本，未 commit/push/Release/签名，未联网上传，未使用 H 真实数据。仓库基线 main `21a1875`（v1.87.21）。

## 0. 结论速览（未验证如实标）

| 样本 | 引擎/包 | 安全文本写入 | 副本短时启动 / 真实画面与 OCR |
|---|---|---|---|
| **pone-pinkie**（pone.exe） | Godot 4.6.0，pck v3，禁用 path overrides | ✅ 6 个 JSON、**381 处**；整组跳过 11 个二进制资源（.gdc/.scn/.res）**29 条**；meta `SafeTextOnly=true, ValuesChanged=381, FilesChanged=6, ChangedPaths=[pone.pck]` | ✅ 副本多次真实启动、窗口 `Pone`/Engine 1040×615 存活 5–29 s；真实点击打开设置菜单，英文 OCR 读到 9 项设置标签。❌ **未进入对白**：任何实测截图/OCR 均未读到 JSON 里的中文译文；**中文对白画面未验证**。 |
| **Sachiko's Theory of Happiness**（单 exe） | Godot 4.7.0，pck v4（内嵌） | ✅ 8 个纯文本文件、**657 处**；跳过 7 个二进制资源 **27 条**；重打包副本内嵌 pck（meta `ValuesChanged=657, FilesChanged=8, ChangedPaths=[SachikoNoKoufukuron.exe]`） | ✅ 约 20.4 s 出现副本 Engine 窗口 1360×795，到 24.6 s 存活、foreground=True、stderr 0。**真实截图 zh OCR 在窗口标题栏读到 `[ 中 ] 汉 化 测 文 本 ： 幸 子 幸 福 論`（对应译文标记“【中】汉化测试文本：…”）**。这是标题栏文本，不是剧情对白。 |
| **InterdimensionalTFRogueWIN**（单 exe） | Godot 4.6.3，pck v3（内嵌） | ❌ 提取 966 条，**全部 966 条都在 119 个二进制资源**；安全文本可写 0 条，未生成副本 | — 无可启动的可用副本。`--run-copy` 失败后在隔离 `godot-run\46d3…` 留下仅 exe、无 meta 的残余目录。 |
| **ZombieSurvivalGame** | Godot（PCK 文件表加密，flags 0x3） | — 提取 0 条：提示没有密钥、读不了文件表，未写入项目文件 | — 未生成副本，未启动。 |
| **魅魔庄园**（Succ.exe + Succ.pck） | Godot 3.3.2，pck v1，外置 pck | ❌ 提取 4611 条，**全部在 17 个二进制资源**；安全文本可写 0 条，未生成副本 | — 无可启动的可用副本。失败后隔离 `godot-run\be0f…` 残留 exe+pck、无 meta。 |

最关键的诚实边界：**pone 的中文对白 OCR 没有取得**；本轮唯一由真实安全副本窗口 OCR 读出的中文译文标记来自 **Sachiko 的窗口标题**（见 §3.1）。pone 只读 `Label::set_text` 诊断捕获 181 条**全部是英文/ASCII、0 条中文**（见 §2.3），不能拿“pck 里含 381 处中文标记”或只读捕获里那句英文对白来冒充中文画面。

## 1. 隔离环境与安全副本

| 项 | 值 |
|---|---|
| 验证根目录 | `E:\Downloads\DeepSeek\gtbox-compat-20261221\godot-visual\` |
| 自有 pone 副本 | `godot-visual\work\pone-runcopy\{pone.exe, pone.pck, gtbox-run-copy.json}`，由 `main-gui-godot\data\godot-run\661cf2e5d3e0c701fb960fe09d6e1469\` **复制**而来（未从该正在使用的位置运行、未改其字节） |
| pone.exe SHA-256 | `5DC964CB67814202519041CBFD833AFCFD1D6DFEB815DC824876D9891F718BB8`（副本与 `godot\work\pone-pristine\pone.exe` 相同） |
| pone.pck SHA-256 | `098947F4D47FF52680EE042A288CB9C5DED6850A2F7797A632979F3855DD6BE4`（自有副本与 `main-gui-godot\data\godot-run\661cf…\pone.pck` 相同；原始未补 pck 为 `ACF7B01E…`，见 task-73 报告） |
| ✓ 副本 pck 内中文标记 | 原始字节搜索“汉化测试文本”UTF-8 命中 **381** 次，`【中】` 命中 **381** 次；6 个 JSON 中的 `【中】汉化测试文本：`由 task-73 的 `patch_project.py json-only` 生成，属确定性中文测试前缀+英文原文截断，不是真实人工译文 |
| 隔离 APPDATA | 每次实验用 `godot-visual\runtime\appdata-*`；`launch-interact.ps1` 与 `drive_scan.py` 均把 APPDATA/LOCALAPPDATA 指向隔离目录；未向 H 真实用户数据写入 |
| OCR | `E:\Downloads\DeepSeek\gtbox-compat-20261221\other\tools\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe`（Windows.Media.Ocr，带每行 BOX 坐标）。注意：`tools\ui-lifecycle-regression\ocr-read\bin\Release\...\OcrRead.exe` 在本次快照中不存在，未重建 |
| 交互工具 | task-73 的 `tools\compat-godot\launch-interact.ps1`（真实键鼠 + CopyFromScreen）＋本轮新增 `tools\compat-godot-visual\drive_scan.py`（真实键鼠 + ImageGrab，逐帧） |

## 2. pone 安全副本真实画面验证

### 2.1 启动与窗口事实
- 多次启动：`--windowed --resolution 1024x576`，隔离 APPDATA，自有副本路径。
- `interact-a`：t=5–29 s 存活；`interact-b`：t=5–31 s 存活；窗口均为 `class=Engine, title=Pone, rect=440,221,1480,836`（1040×615），交互日志每一步 `focus fg=0x… target=0x…` 相同即目标为前台；截图为该 pid 的 `Engine` 顶层窗口。强制结束时 harness `taskkill`，游戏进程按预期退出。
- 全新隔离 appdata 下约 5 s **直接**进入蓝红色主界面（不在标题停留）：把它与英文原版 `godot-native\evidence\m2f\2-after-enter.png` 逐像素比较，>12 灰度差仅 4682 px、平均差 0.38；到 `m2f\1-base.png`（标题 MARES…）则差 592322 px。说明这个主界面是游戏主 GUI 画面。

### 2.2 实试的真实输入与 OCR（均保存截图；原文见证据）
1. `interact-a`：t=6 抓基准（蓝红主界面）→ Enter → Space → 点击窗口内 (170,565) → 点击 (520,300) → Esc → Tab；每步间隔 1.5 s。各帧与基准仅 0–356 px 变化（仅光标/动画），无画面切换，zh/en OCR 只读到标题栏 `Pone` 或把图标读成 `〔 0 这 〕`。
2. `interact-b`（依 README 所记原生捕获顺序）：Enter → Space → Enter → 点击 (520,340) → Space → Enter → 再 Enter/Space → Enter；共 11 张截图。帧间仅在 x≤325、y=130..615 左侧角色动画区域变化 ~1.4–3.4k px，仍是同一主界面，无对白气泡；zh/en OCR 无正文。
3. `scan1-leftpanel`（`drive_scan.py` 真实网格点击）：在左下 30 个点（x=30/58/86/114/140，y=480/502/524/546/568/590，步进 0.55 s）逐点真实点击并逐帧抓屏。**t≈13.4 s 点击 (30,502) 真的打开设置菜单**，en OCR 在设置面板位置读出：
   `Fullscreen`、`Ask Pen Type`、`Tooltips`、`Monoc. NPCs`、`Npc Opacity`、`Master Volume`、`BGM Volume`、`SFX Volume`、`Voice Volume`（各自带 BOX，en 文本完整；zh OCR 将 Fullscreen→rullscreen、SFX→SPX 等，属识别噪声）。
   **这些是设置/提示文字，不是对白中文**；这些标签位于二进制 `.scn/.gdc` 资源（不是 JSON），而安全副本只改 JSON，故显示英文符合预期。后续网格点能开关面板/把界面切回（(58,502) 等后回主界面；(30,546)/(58,546) 后出现 `hide`/`Hide` 相关文字），但仍未出现对话画面。
4. **误识别排除**：zh OCR 多次对整图报 `TEXT=〔 0 这 〕 BOX 30 483 102 47`。按该 BOX 裁剪 (12,455,168,150) 放大 5× 后 zh OCR 只报 `0`，en 为空；再裁 (0,420,520,195) 放大 3× 也只报 `0`。该位置是左下彩色图像/图标块而非游戏正文，**不作为中文对白证据**。`interact-b` 的每帧 OCR 亦复现该误读波动。
5. 期间真实窗口一直响应（设置菜单开合、`Hide` 文字出现），因此输入链路本身有效；未定位到进入对白的正确按钮/拖拽交互。

### 2.3 只读 `Label::set_text` 诊断（非画面证明，仅用于判断游戏是否把中文送进 Label）
- 用已有只读注入器 `experimental\godot_bridge\out\gtbox_inject64.exe` + `gtbox_godot_bridge.dll`（哈希见证据），以 `--early-inject --graceful-unload --observe-ms 40000` 启动**同一安全副本 exe**（自有 `work\pone-runcopy\pone.exe`，APPDATA=`runtime\appdata-obs`），并由 `native_observe.py` 发 Enter/Space/点击(520,340)/Space/Enter 等真实输入、截图（`out\native-obs1`）。
- `injector` exit 0；`inputs.jsonl` 记录 10 张截图均 `fg=true`；`capture.jsonl` 共 **181 条 `text_captured`**（`channel=shm_ring`，hook=`Label::set_text`）。逐字符检查：**non-ASCII = 0，中文 = 0**。其中非 `hide` 45 条、唯一 43 条（`capture-unique.txt`）。
- 捕获内容：空串/`hide` + 设置/状态标签（`Auto`, `Back`, `Slow`, `Master Volume`, …, `Pregnant: Yes - not yours…`）+ 一句 **英文** `Ah, I do hope you saved some energy for round two, dear!`（seq 133）。其调用序号/顺序与英文原版 `tools\compat-godot-native\evidence\final-capture\capture.jsonl`（182 条，call 134）一致。
- 该英文句同时原样存在于**原始未改 `gui.scn`** 某 Label 的 `text` 属性（原始解包 `.godot\exported\133200997\export-…-gui.scn` 偏移 ≈13541 上下文）。而 `pinkie/aj/rarity` 的实际动态对白句子（例如 “cupcakes”/“stretching me”）在原始 `.gdc/.scn/.res` 中都搜不到（只在各 JSON 里），故对白运行时本应来自 JSON；本轮捕获到的那一句**更像场景默认/占位文本被 set_text 重置**，不能当作实际对白画面已显示的证据。其余设置/状态 Label 本来就在二进制资源中，不是安全副本的翻译目标。
- 结论（限于本轮实测）：安全副本的 pck 确含 381 处中文标记，但**未观察到游戏把任何中文送进 `Label::set_text`，也未在真实画面 OCR 出任何中文对白**。原因尚未定位（未触发真正对白？该英文句是隐藏 Label 的默认占位？或另有读取路径），不推断“JSON 翻译运行时完全无效”，也不能宣称中文对话已验证。只读 hook 只用于诊断，裸安全副本（不注入）同样停在该主界面且设置菜单为英文。

## 3. 扩展样本：隔离提取 → 全量测试译文 → `godotoverlay --run-copy`

隔离数据目录：`godot-visual\data-ext`（`GTBOX_DATA_DIR`）；APPDATA/LOCALAPPDATA 隔离；样本来自只读 `godot\samples\*`。CLI=`GTBox\src\GTBox.Cli\bin\Debug\net10.0\gtbox-cli.exe`（不重新构建）。每个样本 `extract --from en` 后用 task-73 `patch_project.py … all` 给**所有**已提取条目填 `【中】汉化测试文本：<原文前40字符>`，再 `godotoverlay --game … --run-copy`，制造“项目里二进制也有译文”的条件检查跳过数。机器可读汇总：`godot-safe-copy-visual\samples-summary.json`。

### 3.1 Sachiko's Theory of Happiness（成功生成并可启动）
- `extract --from en`（`extract-sachiko.log`）：Godot **4.7.0**，pck v4，内嵌单 exe，扫描 38 个资源（pck 共 898 文件），**提取 1179 条**；警告 `data/stages.json：An item with the same key has already been added. Key: possessed`（提取仍成功）。
- 全量填译文后 `--run-copy`（`sachiko-godot-run-copy.log`）：输出“项目 1179 条，已翻译 1179”；`安全文本模式：已跳过 7 个二进制资源（.gdc/.scn/.res）共 27 条译文`；写出 `data/art_list.json(192处) endings.json(4) gallery.json(33) game.json(10) horror.json(5) opening.json(3) stages.json(81) story.json(329)` 共 **8 个纯文本文件、657 处**；重打包副本 exe（内嵌 pck；原 exe 199,103,448 B → 副本 199,136,516 B，原样本未改）。耗时 4.4 s。
- 生成 `data-ext\godot-run\986ec39d1ea81ded96952ee4f29d16b0\`：`SachikoNoKoufukuron.exe` + `gtbox-run-copy.json`：`ValuesChanged=657, FilesChanged=8, ChangedPaths=[SachikoNoKoufukuron.exe], Copied=[SachikoNoKoufukuron.exe], SafeTextOnly=true`。
- 短时启动（自有隔离 `runtime\appdata-sachiko`，`--windowed --resolution 1024x576`）：
  - t≈8 s 探测：`drive_scan.py` 报 `no window for pid 24772`（进程当时尚未退出、无可枚举的可见 Engine 窗口；随后脚本清理）。记录 `out\runcheck-sachiko\`。
  - 延长至 20 s：t≈20.4 s 出现可见窗口，`class=Engine, title=非 ASCII 标题, rect=(280,131,1640,926)` 即 **1360×795**，`foreground=True`；到 t≈24.6 s 仍在运行；stdout=`Godot Engine v4.7.stable.official.5b4e0cb0f - https://godotengine.org` / `OpenGL API 3.3.0 NVIDIA 539.56 - Compatibility - Using Device: NVIDIA - Tesla P4`；stderr 0 B；隔离 userdata 的 `godot.log` 为空。截图 `sachiko-title-t20.4.png`。
  - **真实画面 zh OCR（`sachiko-title-ocr-zh.txt` 原文）**：`ENGINE=zh-Hans-CN / TEXT=£ [ 中 ] 汉 化 测 文 本 ： 幸 子 幸 福 論 隸 C 趵 力 、 島 芊 十 夕 丿 一 設 定 終 了`，其中 `BOX 18 9 206 14` 对应窗口**标题栏**的 `£ [ 中 ] 汉 化 测 文 本 ： 幸 子 幸 福 論`；画面右下还有 `BOX 659 556 42 21 設 定`、`BOX 659 614 42 21 終 了`（日文原菜单，非中文译文）。en OCR 为空。
  - 判读：标题栏 OCR 的 `中 汉 化 测 文 本` 对应注入的确定性标记“【中】汉化测试文本：幸子幸福論…”，**证明安全副本的标题文本实际显示中文测试译文**；这是标题栏/窗口标题，不是剧情正文或对白 OCR，不宣称对白已显示。其余 OCR 行不可靠（乱码/日文菜单混合）。

### 3.2 InterdimensionalTFRogueWIN（纯二进制文本，无可用副本）
- `extract --from en`（`interdimensional-extract.log`）：Godot **4.6.3**，pck v3，内嵌单 exe，扫描 220 个二进制资源（pck 共 5461 文件），**提取 966 条，全部来自二进制**（0 个文本文件）。
- 手工确认项目 `46d3e98767ddd6d158589b88c0fda40a.project.json` 后 `patch_project.py … all`：966 条全部标为译文（`interdimensional-patch.log`）。
- `--run-copy`（`interdimensional-godot-run-copy.log`）：`安全文本模式：没有可写入的纯文本译文（已跳过 119 个二进制资源共 966 条，不改 .gdc/.scn/.res）` → `安全文本写回没有产生任何改动…` 失败；**0 文件/0 处**，无 meta。`godot-run\46d3…` 留下仅 `InterdimensionalTFRogueWIN.exe` 的残余（无 `gtbox-run-copy.json`，`IsInstalled` 为 false）。未启动（无可用副本）。

### 3.3 ZombieSurvivalGame（PCK 加密，无法提取、无副本）
- `info` 识别 Godot、可提取=True；但 `extract --from en`（`zombie-survival.log`）报：`找到了 Godot 数据包，但读不了：ZombieSurvivalGame.exe：这个 pck 的文件表是加密的（导出时用了加密密钥）。GTBox 没有密钥…`；`没有提取到文本：未写入项目文件`。无项目、未运行 `--run-copy`、无副本。

### 3.4 魅魔庄园（Godot 3.3.2 / pck v1，纯二进制文本，无可用副本）
- `extract --from en`（`succubus-manor-godot-run-copy.log`）：Godot **3.3.2**，pck v1，`Succ.pck` 外置+`Succ.exe`，扫描 160 个资源（pck 共 669 文件），**提取 4611 条**。`patch_project.py be0f01c7330c6c6efca9cdbc08226959.project.json all` 填满 4611 条。
- `--run-copy`：`安全文本模式：没有可写入的纯文本译文（已跳过 17 个二进制资源共 4611 条，不改 .gdc/.scn/.res）` → 0 文件/0 处失败，无 meta；`godot-run\be0f…` 残留 `Succ.exe`+`Succ.pck`（无 meta）。未启动（无可用副本）。

## 4. 发现的安全副本可改进点（未改产品源码，供 lead 决策）
1. **【低风险 bug·失败后残留副本目录】** `GodotRunCopy.Build` 先创建 `data\godot-run\<id>\` 并复制 exe/pck，随后安全文本写入 0 处时直接返回 `(false, …)`，**没有删除刚创建的目录**。本轮 Interdimensional（仅 exe，约 204 MB）与魅魔（exe+pck 约 82 MB）均留下无 `gtbox-run-copy.json` 的残余目录；`IsInstalled` 会因缺 meta 判未安装，但磁盘被占、重复失败继续重建复制。建议在 0 改动/异常失败路径中清理本次新建的 `dir`（仍严格限制在 `godot-run\` 子目录），或先在临时子目录写入成功后再原子改名。**未修复原因**：本轮写入作用域仅 `tools\compat-godot-visual` / `docs\evidence\…`，且 lead 正在管理交付前版本，避免改动产品源码影响其他 agent 的构建；建议由 lead 或授权后最小改 `GodotRunCopy.cs` 并按本轮日志复验（跑上述两样本应变为无残余目录且 `--check` 显示未生成）。
2. **可读性/预期管理（非 bug）**：失败信息已明确指出“没有可写入的纯文本译文（已跳过 N 个二进制资源共 M 条）”；建议 UI/CLI `--check` 同步显示“纯文本可翻 X 条 / 仅二进制保留 Y 条”，避免用户以为点生成便有副本。对 5 个扩展样本，纯文本正文可用的只有 Sachiko 与 pone；Interdimensional/魅魔/Zombie 无安全纯文本路线。
3. **Sachiko 冷启动较慢**：本机实测 ~8 s 时仍无可见窗口（进程未退出），~20.4 s 才见到 Engine 窗口。宿主启动/自动化等待/用户进度提示建议留足（≥20–30 s），先把“进程存活”与“窗口出现”分开判断；本轮仅实测一次，属观测提示而非确定性能门槛。
4. 工具 `collect_samples.ps1` 的“取最新项目 JSON”归属推断不可靠：首轮把 Sachiko 项目误用于 Interdimensional/Zombie，随后已按项目 ID 手工重跑并取手工结果为准（见 README 已知限制）；交付数据 `samples-summary.json` 已经是修正后的结果。这只影响本轮采集草稿脚本，不涉及产品代码。

## 5. 未验证 / 未完成（明确不声称）
- **pone 中文对白实际画面：未验证**。真窗口截屏+zh/en OCR 未读到 JSON 中文；只读 `Label::set_text` 诊断也为全英文。可能需真正选择角色/拖动触发对白，或存在别的文本读取路径，根因未确定。
- **未修改/未重新构建任何产品源码或二进制**；未改 `GodotRunCopy.cs` 等；未 commit/push/Release/签名；未联网。
- 只对每个扩展样本做一次短时启动/提取；未测试多轮交互、长译文换行、字体缺字、存档读写兼容、卸载清理；Sachiko 只确认标题栏中文 OCR，未进入游戏正文；Zombie/Interdimensional/魅魔 无可用安全副本可测画面。
- `native_observe.py` 的 Label 捕获属只读观测诊断，不修改游戏文本，不证明画面已显示中文；依据规则不当作最终画面证据。
- 未取得 pone 原生“标题→Enter→主界面”的首次冷启窗口时间点逐帧；本次多个全新 appdata 运行在首次取样 ~5 s 已是主界面。

## 6. 证据与复现索引

仓库内证据：`docs\evidence\godot-safe-copy-visual\`（24 个文件；`SHA256SUMS.txt` 为清单）
- pone 画面：`pone-main-t6.png`（安全副本真实窗口主界面截图 1040×615）；`pone-settings-open-s006-t13.4.png`（真实点击 (30,502) 后设置界面）；`pone-scan1-key-ocr.txt`（含 en/zh 的 BOX OCR 原文及误识别对照说明）；`samples-summary.json`（机器可读汇总）。
- pone 只读诊断：`pone-runtime-capture-181.jsonl`、`pone-runtime-capture-unique.txt`、`pone-runtime-injection.json`、`pone-runtime-injector.out`、`pone-runtime-inputs.jsonl`。
- pone meta：`pone-run-copy-meta.json`。
- Sachiko：`sachiko-title-t20.4.png`、`sachiko-title-ocr-zh.txt`、`sachiko-title-ocr-en.txt`、`sachiko-visual-capture-log.jsonl`、`sachiko-stdout.txt`、`sachiko-run-copy-meta.json`、`sachiko-godot-run-copy.log`、`extract-sachiko.log`。
- 其它样本日志：`interdimensional-extract.log`、`interdimensional-patch.log`、`interdimensional-godot-run-copy.log`、`succubus-manor-godot-run-copy.log`、`zombie-survival.log`。

工具：`tools\compat-godot-visual\`：`README.md`、`drive_scan.py`、`analyze_shots.py`、`native_observe.py`、`collect_samples.ps1`（草稿，已知项目匹配限制）。
隔离原始输出（不大包入库）：`E:\Downloads\DeepSeek\gtbox-compat-20261221\godot-visual\out\`：`interact-a`、`interact-b`（每一步 PNG＋launch-interact 日志）、`scan1-leftpanel`（31 PNG＋`capture-log.jsonl`＋`analysis.json`＋`ocr/`）、`native-obs1`、`runcheck-sachiko-20s`；`godot-visual\data-ext\godot-run\` 保存本轮生成/残留的运行副本供复核（Sachiko 可用，另两个失败残留应清理）；`godot-visual\out\cli\*.log` 原始 CLI 输出。
