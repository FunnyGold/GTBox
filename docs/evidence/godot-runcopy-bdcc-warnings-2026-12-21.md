# Godot 安全运行副本收尾：BDCC(3.6.2) 启动根因、如实告警与大包回归（2026-12-21/22）

> 子任务 task-105。简体中文报告；代码/标识符/日志原文保持原样。**未 commit / push / Release / 签名 / 不联网**；原始游戏样本只读未改；所有副本/数据/日志均在外部隔离根：
> `WORK = E:\Downloads\DeepSeek\gtbox-compat-20261221\new-godot-runcopy\`
> 仓库写作用域仅：`src\GTBox.Core\Engines\GodotAdapter.cs`、`GodotRunCopy.cs`、`src\GTBox.Core\CommandLine\GodotOverlayCommand.cs`、`tools\compat-godot-runcopy\`、本报告。未改其它引擎/版本/真实数据。

## 0. 结论速览

| 项目 | 结论 |
|---|---|
| BDCC（Godot 3.6.2，外置 121 MB pck）run-copy 启动 | **实测成功**：新 Debug CLI 重建副本 exit 0（CLI 总 13.0 s，构建 7.9 s），真实启动 Popen **0.23 s**、**1.61 s** 出现可见 `Engine` 窗口、**7.92 s** 标题就绪 `BDCC (DEBUG)`，截图 OCR 出游戏标题/菜单；WM_CLOSE 后 **自然 exit 0**（6.21 s）。与纯净副本、旧 run-copy 行为一致。 |
| 旧记录「Popen 30.43 s、34 s 无可见窗口」根因 | **不是副本/重打包缺陷，已确认是旧观察方法的假阴性**：旧 `observe_i18n.py` 只认「可见且标题非空」的窗口，且固定采样到 t=34 s 后立刻 taskkill，窗口恰在 t=34 s 首次被记录为可见（标题为空）、随即被杀。旧 30.43 s Popen 阻塞本轮未复现（同机当前 0.17~0.23 s），属当时主机瞬时慢；旧摘要里进程存活、stdout 已有 Godot 3.6.2 启动日志。 |
| GodotRunCopy 是否需拒绝 3.6.2 | **不需要**。未加版本拒绝分支，3.6.2 外置 pck 重打包副本经真实窗口启动 + OCR + 自然退出验证；仅在构建成功文案中声明「exit 0 只代表落盘，启动兼容性以真实启动验证为准」。 |
| 如实告警 | 已实现：Adapter 新增 `GodotPatchStats` 对账 + 安全模式覆盖告警（已填 N / 实际写入 M / 跳过未匹配 K，按原因、按扩展名）；RunCopy 元数据落盘这些计数；仅 `stats.Committed`（临时包校验并 `File.Move` 成功）才报告成功。 |
| 关键实测数字 | **Mobhent**：已填 8693 → 实际写入 **7987**，**未写入 706** 全部是白名单 `.json` 未按 JSON 字面量匹配到（不再静默）。**BDCC**：46801 = `.tscn 40840` + `.txt 4534` + `.tres 1217` + `.json 210`；已填 210 / 写 210 / 未写 0；其余 46591 未翻译，其中非白名单 42057（`.tscn+.tres`，文本场景/资源≠二进制）、白名单 `.txt` 4534 待译。**Sachiko**：1179 / 657 / 522（非白名单 27：`.gdc 24 + .res 3`；白名单未匹配 495）。 |
| 回归 | Debug CLI 重建 BDCC/Mobhent/Sachiko 副本全部 exit 0 并真实启动到窗口；复用既有副本确认 GoingFlat、Byte(round27 完整副本) 启动到标题窗口并自然退出。Debug App `--selftest`：**通过 1443 / 1443 全部通过**（当前并行工作区实测；本任务未改任何 SelfTest，详见 §3.3）。 |

---

## 1. BDCC（Godot 3.6.2）启动根因与真机验证

### 1.1 原样本与目录旁置文件（只读核对）

原始样本目录 `E:\Other\Game\F95Zon\未玩\Broken_Dreams_CorrectionalC-v0.4.2-windows\` 只有两个文件，无旁置 DLL / data_* 目录 / 子目录：

| 文件 | 大小(B) | SHA-256 |
|---|---:|---|
| `BDCC.exe` | 34,263,552 | `10F80F252EC416286A2D3F6E7144068929B7FE5A9B82C47FD7124C570C754366` |
| `BDCC.pck` | 121,481,760 | `EB6168A3D4D041DEF0465A05767174B95236338B7E922839A8072B00CA09CC8C` |

- 为对照，把原件只读复制到 `WORK\pristine-bdcc\`（SHA-256 与原件逐字节一致，上表两文件哈希即为原样副本与原件相同的实测值）；**原目录从未启动、从未写入**。
- 旧 run-copy 副本（上一轮生成）复制到 `WORK\prior-runcopy-bdcc\`：`BDCC.exe` 哈希与原件相同；`BDCC.pck` 121,488,064 B（重打包比原件 +6,304 B），SHA-256 `119C51B8537F0DC95278C4D6891F13898593EE08CAF165E6D8AACB9932281F1F`。
- 新 Debug CLI 重建到 `WORK\data-bdcc\godot-run\4824731fdbe85ec009f185f414b13e98\`：exe+pck 大小同上，新 pck SHA-256 **与旧 run-copy 完全相同** `119C51B8…281F1F`（说明重打包确定性一致、旧副本字节层面没有问题）。

### 1.2 旧观察为何假阴性（对照旧脚本源码与旧摘要）

旧证据 `docs\evidence\godot-i18n-goingflat-verify-2026-12-21.md` 记录：Popen 返回耗 30.43 s；之后 34 s 内无可见窗口，被 harness 终止。复核旧 `tools\compat-godot-i18n\observe_i18n.py` 与旧摘要 `new-godot-i18n-verify\screenshots\bdcc-verify\observe-summary.json`：

1. `pick_window()` 要求 `w["visible"] and w["title"]`——**标题为空的可见 `Engine` 窗口被当作没有窗口**；旧摘要在 t=34.0 s 的 `windows` 里其实已经记录了 `{"cls":"Engine","title":"","visible":true}`，但 `window` 为 `null` 因而没有截图/OCR，且未被视为就绪。
2. 旧脚本时间轴以 **Popen 返回之后**为 t=0，固定 `--times` 最后一点 34 s；最后一点采完立即 `taskkill /T /F`（`killedByHarness=true`）。所以它只给了进程约 3.6 s 的窗口展示时间，恰好卡在首次可见窗口出现时被杀。
3. 旧记录 Popen 30.43 s 本身本轮无法复现（同机连续 4 次启动：0.10~0.23 s）；当时 stdout 已写出 `Godot Engine v3.6.2.stable.official.3cd3caab6`、`OpenGL ES 3.0 Renderer: Tesla P4/PCIe/SSE2`，stderr 为空，进程存活——说明是在慢启动而不是启动失败。30 s 的系统层具体占用原因事后无法确证（当时主机有多 agent 重负载；本轮不臆断为某一具体原因）。

### 1.3 新观察器（`tools\compat-godot-runcopy\observe_godot_run.py`）

- Popen 放后台线程计时：即使 CreateProcess 阻塞，主线程仍每 0.5 s 采样同名进程树（PID/PPID/线程/CPU/工作集）与窗口；
- 记录所有顶层 `class=Engine` 窗口（含标题为空/不可见），可见即 `PrintWindow(PW_RENDERFULLCONTENT)` 截图 + zh/en OCR（标题为空也截），标题就绪/变化立即补截；
- 最长默认 150 s；首次出现「可见且标题非空」后仍跑 `--settle` 秒才发 WM_CLOSE，等待自然退出；只清理自己启动的 PID 树；
- APPDATA/LOCALAPPDATA/TEMP 指向 `WORK\runtime\<label>\` 隔离；cwd=副本目录；不操作原件。

### 1.4 三组对照实测（同一观察器，参数 `--args=--windowed --duration 150 --settle 10 --close --ocr-every 20`）

| 组别 | 副本 exe | Popen 返回 | 首次可见 Engine 窗 | 标题就绪 | 窗口标题/尺寸 | 像素/OCR 摘要 | 关闭结果 |
|---|---|---:|---:|---:|---|---|---|
| A 纯净对照 | `WORK\pristine-bdcc\BDCC.exe` | **0.17 s** | **1.59 s**（标题空，已渲染画面） | **5.83 s** | `BDCC (DEBUG)` 1296×759 | meanLuma≈47.7，quantColors 111→118；OCR en: `BDCC (DEBUG) SROXEN DREAMS CORREC+iOi' A Events`，zh OCR 含 `BROKEN DREAMS`/`ENTER` | WM_CLOSE t=16.02 → **exit 0**（等 3.81 s） |
| B 旧 run-copy | `WORK\prior-runcopy-bdcc\BDCC.exe` | **0.22 s** | **2.15 s** | **7.51 s** | `BDCC (DEBUG)` 1296×759 | meanLuma≈47.7→47.9，quantColors 111→118；OCR en: `BDCC (DEBUG) SROXEN DREAMS CORREC+iOi' A Events` | WM_CLOSE t=17.83 → **exit 0**（等 6.21 s） |
| C 新 Debug CLI run-copy | `WORK\data-bdcc\godot-run\4824…\BDCC.exe` | **0.23 s** | **1.61 s** | **7.92 s** | `BDCC (DEBUG)` 1296×759 | meanLuma≈47.7→47.84，quantColors 104→119；OCR en: `BDCC (DEBUG) SROXEN DREAMS CORREC+iOi' A Characters`；zh OCR 含 `ENTER Characters` 等 | WM_CLOSE t=18.48 → **exit 0**（等 6.21 s） |

- C 组 stdout（`WORK\screenshots\new-runcopy-bdcc\stdout.txt`）：`Godot Engine v3.6.2.stable.official.3cd3caab6`、`OpenGL ES 3.0 Renderer: Tesla P4/PCIe/SSE2`、`MODULES pre-initialized in: 0.729068 seconds`、`SCENES initialized in: 1.756344 seconds`、`STAGE SCENES initialized in: 6.940116 seconds`、`Registered quest: res://Quests/Quest/EscapeQuest.gd` 等，与纯净组/旧副本同构。
- 三组 stderr 均为退出期 teardown 日志（`Condition "_first != nullptr" is true`、`ObjectDB instances leaked at exit`、`Resources still in use at exit`），A 组同样存在，属 Godot 3.6.2 该游戏原生退出噪音，非副本/重打包引入，不影响自然退出码 0。
- 原始证据：`WORK\screenshots\{pristine-bdcc,prior-runcopy-bdcc,new-runcopy-bdcc}\observe-summary.json`、`stdout.txt`、`stderr.txt`、`shot-*.png`、`shot-*.ocr-{en-US,zh-Hans-CN}.txt`；控制台摘要 `WORK\logs\{pristine-bdcc,prior-runcopy-bdcc,new-runcopy-bdcc}.observe.log`。
- 结论：**BDCC 3.6.2 安全副本构建与真实启动均验证成功**（到可见标题窗口、渲染画面 OCR、WM_CLOSE 自然 exit 0）。截图见 `WORK\screenshots\new-runcopy-bdcc\shot-02-t007.9.png`（OCR 同名前缀 `.ocr-*.txt`；本会话模型不支持图像输入，未用视觉模型主观复看，结论依据脚本像素统计+Windows OCR+窗口标题+退出码）。
- 局限如实：BDCC 仅 `DonationInfo.json` 210 条被写回，主剧情在 `.tscn/.tres` 等未改写，所以游戏标题/主菜单仍为英文原文（OCR 为证）；本轮证明的是「可启动、可关闭、写入可回读」，**不是 BDCC 全中文界面验收**。

---

## 2. 告警如实：改动内容与真实项目对账

### 2.1 代码改动

**`src\GTBox.Core\Engines\GodotAdapter.cs`**
- 新增 `GodotPatchStats`：`FilledTotal`（已填译文=HasTranslation）、`Written`（实际写入=ValuesChanged）、`SameAsOriginal`、`NonPckFilled`、`I18nFilled/I18nWritten`、`Committed`（仅临时文件重读校验通过且 `File.Move` 成功后置 true），以及 `AllByExt / FilledByExt / WrittenByExt / UnwrittenByReason / UnsafeAllByExt / UnsafeFilledByExt`。
- `ApplyCore(..., bool safeTextOnly=false, GodotPatchStats? statsArg=null)`：原调用点全部兼容；开始处遍历项目全部条目填充分布（不仅是有译文的 pck 组）；在二进制定长、文本替换、JSON 合法性、i18n 合并/新建、CompiledOnly 跳过等所有分支记录「写入 / 未写入原因」。
- 新增 `AddCoverageWarnings()`（只在 `safeTextOnly` 模式追加，不改旧全量写回模式日志/测试口径）输出：
  1. `已填译文 N 条：实际写入 M 条，跳过/未匹配 K 条（原因 条数 …）。`
  2. `安全文本模式项目条目按扩展名（全部 T 条）：.tscn …、.txt …、.tres …、.json …。`
  3. 非白名单条目按扩展名分报，且明确分类措辞：`.tscn`=`文本场景 .tscn（文本格式，非 .gdc/.scn/.res，但需 Godot 资源系统重建）`；`.tres`=`文本资源 .tres（同上）`；`.gdc`=`二进制编译脚本`；`.scn`=`二进制场景`；`.res`=`二进制资源`；`.gd/.translation/.remap` 等各自单独命名。不再把 `.tscn/.tres` 统称二进制资源。
  4. 项目总量与已填量差异：`项目共 T 条，只有 N 条已填译文，其余 U 条尚未翻译（不写入）：其中非白名单类型 X 条（安全副本不会写回…）、白名单或 i18n 共 Y 条（可安全写回，待翻译）。`
- 未把 `.tscn/.tres` 纳入安全写回白名单（按任务判断风险高，不做）；白名单仍为 `.json/.csv/.txt/.tsv/.po/.pot` + i18n 表。
- 写入失败路径：`stats.Written=0`、`Committed=false`（成功后 `Committed=true`），保证「未落盘」不会按 ValuesChanged>0 假报成功。

**`src\GTBox.Core\Engines\GodotRunCopy.cs`**
- `Build()` 传入 `GodotPatchStats`；成功条件加入 `!stats.Committed` 兜底；原值 `patch.ValuesChanged==0 || ChangedPaths.Count==0` 保留。
- 元数据 `gtbox-run-copy.json` 新增：`FilledTranslations / WrittenTranslations / SkippedOrUnmatched / ProjectEntriesTotal / ProjectEntriesByExt / UnwrittenByReason`。
- 返回文案追加 `已填译文 N 条、实际写入 M 条、跳过/未匹配 K 条`；把「未改动 .gdc/.scn/.res 二进制」改为「未改动非白名单条目（.tscn/.tres 场景/资源需资源系统重建；.gdc/.scn/.res 二进制未改写未重压缩）」；末尾注明「启动兼容性以真实启动验证为准」。
- 开头「没有可写入的纯文本译文」拒绝文案改为准确列出：非白名单 `.tscn/.tres` 场景/资源或 `.gdc/.scn/.res` 二进制、白名单内尚未翻译等，不再说译文都在二进制资源里。
- 说明：旁置运行文件复制逻辑沿用 HEAD（未改）；本轮核查 BDCC 原件目录确认无旁置文件。

**`src\GTBox.Core\CommandLine\GodotOverlayCommand.cs`**
- usage、`--check` 状态、`--run-copy` 启动行文案同步：只写白名单纯文本+i18n；`.tscn/.tres` 与 `.gdc/.scn/.res` 分别说明；`exit 0 只代表构建落盘，不代表已证实可启动`；`--check` 已生成状态注明「启动兼容性需实跑确认」。

**`tools\compat-godot-runcopy\`**（新增，外部工作脚本）
- `observe_godot_run.py`：见 §1.3；`analyze_projects.py`：只读统计隔离项目已填译文的扩展名/类型分布（核对告警口径，未写项目）。

### 2.2 新 Debug CLI 真实运行日志（关键行）

**BDCC**（`WORK\logs\bdcc-newdebug-run-copy.log`，exit 0，CLI wall 13.0 s，构建 7.9 s）：

```
项目 46801 条，已翻译 210；开始生成安全运行副本（只写白名单纯文本 + i18n；.tscn/.tres 场景/资源与 .gdc/.scn/.res 二进制不改写）…
  res://DonationInfo.json：210 处
    ! 已重打包 BDCC.pck，改了 1 个文本文件。
    ! 安全文本模式项目条目按扩展名（全部 46801 条）：.tscn 40840 条、.txt 4534 条、.tres 1217 条、.json 210 条。
    ! 非安全写回白名单的条目共 42057 条：文本场景 .tscn（文本格式，非 .gdc/.scn/.res，但需 Godot 资源系统重建） 40840 条（其中已填译文 0 条，本次不写入、保持原文）、文本资源 .tres（文本格式，非 .gdc/.scn/.res，但需 Godot 资源系统重建） 1217 条（其中已填译文 0 条，本次不写入、保持原文）…
    ! 项目共 46801 条，只有 210 条已填译文，其余 46591 条尚未翻译（不写入）：其中非白名单类型 42057 条（安全副本不会写回，即使以后翻译也需原生桥/专用方案）、白名单或 i18n 共 4534 条（可安全写回，待翻译）。
    ! 已填译文 210 条：实际写入 210 条，跳过/未匹配 0 条。
已生成安全运行副本…改了 1 个白名单纯文本文件、210 处译文；已填译文 210 条、实际写入 210 条、跳过/未匹配 0 条…
```

→ 直接回答「为何 46801 条只写 210」：**只有 210 条已填译文且全部写入；其余 46591 条根本没翻译**。未译里 42057 条在非白名单 `.tscn/.tres`（即便译了也不会写入），4534 条 `.txt` 在白名单内待译。`.txt` 属白名单，故「其余全在不安全集合」并不准确，已按实测分报。

**Mobhent**（`WORK\logs\mobhent-newdebug-run-copy.log`，exit 0，CLI wall 20.8 s，构建 18.6 s）：

```
    ! 已重打包 Mobhent.exe，改了 46 个文本文件。
    ! 已填译文 8693 条：实际写入 7987 条，跳过/未匹配 706 条（原文在文本中未匹配到（转义/重复/序列化写法不同） 706 条）。
    ! 安全文本模式项目条目按扩展名（全部 8849 条）：.json 8693 条、.gdc 156 条。
    ! 非安全写回白名单的条目共 156 条：二进制编译脚本 .gdc 156 条（其中已填译文 0 条，本次不写入、保持原文）…
    ! 项目共 8849 条，只有 8693 条已填译文，其余 156 条尚未翻译（不写入）：其中非白名单类型 156 条…
已生成安全运行副本…改了 46 个白名单纯文本文件、7987 处译文；已填译文 8693 条、实际写入 7987 条、跳过/未匹配 706 条…
```

- 对账：`project.DoneCount=8693`（全部 `pck|data/**.json`，`Kind=message`，无 Original==Translated）；写入 7987 与旧基线一致；706 条均落在白名单 `.json` 内、未被任何非白名单原因计入，唯一触发点是 `SerializeLiteral(seg.Original)` 在当前 JSON 文本中 `Contains` 失败（`ApplyCore` 原逻辑静默 `continue`，不写；现在逐条计数告警）。**未逐条判定 706 条具体是 `\uXXXX` 转义、换行转义、重复字面量还是其它序列化差异**；告警标签中的括号是可能原因说明，精确可证的是「原文的 `JsonSerializer.Serialize` 字面量在当前文件文本中找不到」。不再静默。
- `.gdc` 156 条是未翻译且在非白名单，不是被丢弃的已填译文。

**Sachiko**（`WORK\logs\sachiko-newdebug-run-copy.log`，exit 0，CLI wall 6.5 s，构建 5.6 s）：

```
    ! 已重打包 SachikoNoKoufukuron.exe，改了 8 个文本文件。
    ! 安全文本模式项目条目按扩展名（全部 1179 条）：.json 1152 条、.gdc 24 条、.res 3 条。
    ! 非安全写回白名单的条目共 27 条：二进制编译脚本 .gdc 24 条（其中已填译文 24 条，本次不写入、保持原文）、二进制资源 .res 3 条（其中已填译文 3 条，本次不写入、保持原文）…
    ! 已填译文 1179 条：实际写入 657 条，跳过/未匹配 522 条（原文在文本中未匹配到（转义/重复/序列化写法不同） 495 条；不在安全写回白名单（未尝试写入，保持原文） 27 条）。
已生成安全运行副本…改了 8 个白名单纯文本文件、657 处译文；已填译文 1179 条、实际写入 657 条、跳过/未匹配 522 条…
```

- 对账：1179 = 写入 657 + 非白名单未写 27（`.gdc 24 + .res 3`）+ 白名单 `.json` 未匹配 495。与旧基线 657 一致，同时把旧日志未提的 522 条差额透明化。

元数据实测（三份 `gtbox-run-copy.json`）与日志一致：BDCC `FilledTranslations=210, WrittenTranslations=210, SkippedOrUnmatched=0, ProjectEntriesTotal=46801, ProjectEntriesByExt={".json":210,".tres":1217,".tscn":40840,".txt":4534}, UnwrittenByReason={}`；Mobhent `8693/7987/706, ProjectEntriesByExt={".gdc":156,".json":8693}, UnwrittenByReason={"原文在文本中未匹配到（转义/重复/序列化写法不同）":706}`；Sachiko `1179/657/522, ProjectEntriesByExt={".gdc":24,".json":1152,".res":3}, UnwrittenByReason={未匹配:495, 非白名单:27}`。

---

## 3. 回归验证

### 3.1 重建与真实启动（新 Debug CLI：`src\GTBox.Cli\bin\Debug\net10.0\gtbox-cli.exe`，2026-12-22 00:20:13 构建，0 error）

| 样本 | run-copy 构建 | 真实启动（新 `observe_godot_run.py`，`--windowed`） |
|---|---|---|
| **BDCC** 3.6.2（新副本） | exit 0，CLI 13.0 s（构建 7.9 s）；写入 210/1 文件；pck SHA-256 与旧副本一致 | Popen 0.23 s；首可见 1.61 s；标题就绪 7.92 s `BDCC (DEBUG)` 1296×759；PrintWindow 非黑、OCR 出标题/菜单；WM_CLOSE→自然 exit 0（6.21 s） |
| **Mobhent** 4.7.2（新副本，`WORK\data-mobhent` 隔离） | exit 0，CLI 20.8 s（构建 18.6 s）；写入 7987/46 文件；告警 8693/7987/706 | Popen 1.96 s；首可见 6.72 s（1616×939）；标题就绪 17.11 s `Mobhent`；标题帧 meanLuma 111.43、quantColors 496、OCR 出 `This game contains sexual content…` 年龄门槛原文（预期在 `.gdc`）；WM_CLOSE→自然 exit 0（0.8 s）。stderr 仅旧报告已记录的 `ERROR: Couldn't open directory at path "user://saves/"`（pristine 已有、非致命） |
| **Sachiko** 4.7（新副本，`WORK\data-sachiko` 隔离） | exit 0，CLI 6.5 s（构建 5.6 s）；写入 657/8 文件；告警 1179/657/522 | Popen 0.97 s；首可见 4.45 s（1936×1100 Godot 启动画面）；标题就绪 9.37 s（1360×795）→12.9 s 变为 `【中】汉化测试文本：幸子の幸福論`；12.9 s 帧 OCR zh 中文字符 21 个、非黑 0.8219；WM_CLOSE→自然 exit 0（0.4 s），stderr 空 |
| **GoingFlat**（复用既有副本 `new-godot-triage\data\goingflat\godot-run\2666…\GoingFlat.exe`，未重建） | 不重建（按任务允许复用） | Popen 0.18 s；首可见 8.22 s（556×999）；标题就绪 19.45 s `Going Flat`（563×1011，meanLuma 18.94、quantColors 137）；OCR `Going Flat 00:28 BEFORE WE START Are you 18 or older?… Yes, I'm 18 or older No`；WM_CLOSE→自然 exit 0（0.4 s）。只确认启动/标题，不重复语言切换验收（中文切换正证见上一轮报告） |
| **Byte** 4.7.1（复用 round27 完整副本 `gtbox-audit-20261218\round27-godot-byte-data\godot-run\25bc…\Byte.exe`，含旁置 `geqo.windows.template_release.x86_64.dll` + `data_DesktopPets_windows_x86_64` 等） | 不重建（按任务允许复用；161.5 s 太慢） | Popen 0.10 s；首可见 2.11 s（1152×648，屏幕灰 77 单色）；标题就绪 4.95 s `DesktopPets`，随后帧为黑（PrintWindow 捕获时序，见旧报告「头两次全黑 t≈20 变 EULA 406×329」）；本轮 `--settle 8` 在 13.41 s 发 WM_CLOSE→自然 exit 0（1.0 s）；stderr 尾部仅 `1 ObjectDB instance was leaked at exit`。仅确认启动到有标题窗口并自然退出，不重复 EULA 文字验收。 |

**Byte 重要排障说明（如实）**：首次复用时误选了 `new-godot-triage\data\byte\godot-run\25bc…\`，该目录只有 `Byte.exe + Byte.pck + meta`（旧 triage 版，早于旁置复制修复），缺少 `geqo.windows.template_release.x86_64.dll`、`data_DesktopPets_windows_x86_64` 等旁置文件；观察 150 s 窗口一直 1152×648 单色 meanLuma=36.0、std=0、标题始终空，stderr：`ERROR: GDExtension dynamic library not found: 'res://addons/geqo/geqo.gdextension'`、`Returning: ERR_FILE_NOT_FOUND`、`Error loading extension`，最终被 harness 清理。这是**过时不完整副本 + 直接裸启动缺少旁置依赖**，不是当前 `GodotRunCopy` 回归（当前代码自 1.87.23 起已复制旁置文件；round27 完整副本实测成功即证）。记录在此以免把失败样本误当产品结论。原始输出：`WORK\screenshots\reused-byte\` vs `WORK\screenshots\reused-byte-round27\`。

### 3.2 构建

- `dotnet build src\GTBox.Cli\GTBox.Cli.csproj -c Debug --nologo -v:q`：0 个错误（00:20 完成）。
- `dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --nologo -v:q`：0 个错误（00:28:36 完成；`GTBox.exe` 195,072 B）。

### 3.3 Selftest

- 命令：`GTBox.exe --selftest`（Debug App：`src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe`），`GTBOX_DATA_DIR=WORK\selftest-data`，隔离运行；注意为 GUI 子系统程序，需等进程 PID 结束再读日志。
- 结果日志：`WORK\selftest-data\logs\selftest-20261222-002939.log`（167,811 B）：

```
结果：通过 1443 / 1443  ✔ 全部通过
· 已清理本次自测新建的 12 个项目文件
```

- **口径差异说明**：任务给出基线 1440/1440；本轮实测当前工作区总数 **1443/1443 全部通过**。本任务**没有新增或修改任何 SelfTest 文件**（写作用域不含 SelfTest；`git status` 显示 `src\GTBox.App\SelfTest.XUnity.cs` 等正被其它并行任务修改）。+3 属于并行工作区的自测增量（未逐条归因）；本任务不把 1443 冒充原 1440 基线，只报告当前树实测全绿、无失败。

---

## 4. 边界、遗留与不虚报声明

1. **BDCC 只是启动兼容性已证实 + `DonationInfo.json` 210 条写入**；主剧情文案仍在 `.tscn`（40840 提取条目）/`.tres`（1217）/未译 `.txt`（4534）/`.gdc` 等，游戏主界面仍是英文。若要中文正文需原生桥或专用 Godot 资源重建方案，本轮不做。
2. **未把 `.tscn/.tres` 加进白名单**：它们虽为文本格式，但与 `.gdc/.scn/.res` 二进制不同类，需 Godot 资源系统重建（外部资源 id/引用/格式复杂），沿用上一轮「过 risky、只准确报告」决定。
3. **Mobhent 706 条**已如实告警/计数但不写；具体逐条差异原因（转义/重复/序列化）未逐条分类，未尝试改匹配算法（可能影响正确性，超出本轮）。Sachiko 495 条同类。此前「改了 46 个文件、7987 处」本身数字正确，问题是未说明 8693 已填中有 706 未写；现已修复透明性。
4. **旧 Popen 30.43 s 的瞬时慢**无法在同机复现，具体系统层原因未定论；能确证的是新观察下纯净/旧副本/新副本均在 ~2 s 内可见窗口、~8 s 标题就绪、自然退出，旧摘要 t=34 s 已记录可见空标题 `Engine` 窗口，根因是旧观察器窗口判定+固定截断而非副本损坏。
5. 本轮只对 `GoingFlat`、`Byte` 复用既有副本周转启动；未重建它们，不覆盖其语言切换/EULA 的旧验收。Byte 首次误用不完整 triage 副本的过程已如实记录。
6. 未 commit / push / Release / 签名 / 改版本号 / 联网；原件只读校验，未启动原目录、未写原件；所有副本、日志、自测数据都在外部 `WORK`，仓库只新增小脚本与报告，未放大包进仓库。

## 5. 证据索引

| 内容 | 路径 |
|---|---|
| 新观察器 / 只读统计脚本 | `tools\compat-godot-runcopy\observe_godot_run.py`、`tools\compat-godot-runcopy\analyze_projects.py` |
| BDCC 三组观察摘要/截图/OCR/日志 | `WORK\screenshots\{pristine-bdcc,prior-runcopy-bdcc,new-runcopy-bdcc}\`、`WORK\logs\{pristine-bdcc,prior-runcopy-bdcc,new-runcopy-bdcc}.observe.log` |
| 新 Debug CLI 构建日志 | `WORK\logs\{bdcc,mobhent,sachiko}-newdebug-run-copy.log` |
| 新副本与元数据 | `WORK\data-bdcc\godot-run\4824…\`、`WORK\data-mobhent\godot-run\7449…\`、`WORK\data-sachiko\godot-run\986e…\`（各含 `gtbox-run-copy.json`） |
| 新副本真实启动摘要 | `WORK\screenshots\{new-runcopy-bdcc,new-runcopy-mobhent,new-runcopy-sachiko,reused-goingflat,reused-byte-round27,reused-byte}\observe-summary.json` 及同目录 `shot-*.png/.ocr-*.txt`、`stdout.txt`、`stderr.txt` |
| Selftest 原始日志 | `WORK\selftest-data\logs\selftest-20261222-002939.log`；控制台重定向 `WORK\logs\selftest-newdebug.log`（0 字节，因 GUI 进程由 PowerShell 后台启动，以自测自身日志为准） |
| 对照原始样本（只读） | `E:\Other\Game\F95Zon\未玩\Broken_Dreams_CorrectionalC-v0.4.2-windows\`（仍仅 2 文件） |
| 上一轮基线报告 | `docs\evidence\godot-i18n-goingflat-verify-2026-12-21.md`、`docs\evidence\new-games-godot-2026-12-21.md` |
