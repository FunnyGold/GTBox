# GodotRunCopy 旁置递归复制守卫（Round19 P2）— 2026-12-22

> task-158。**已重新加载并遵循 `ponytail` skill**：最小完整改动、先读 `GodotRunCopy` 调用方与真实样本、复用现有 `CleanupFailedDir`/排除逻辑/`SelfTest` 体系，不加配置框架；保留原有校验/reparse 防护/单测；recap 见 §6。
> 写作用域：`src\GTBox.Core\Engines\GodotRunCopy.cs`、`src\GTBox.App\SelfTest.cs`（仅注册一行）、新增 `src\GTBox.App\SelfTest.GodotRunCopyGuard.cs`、`tools\compat-godot-native\scan_runcopy_sidecars.py`、本报告。未改其它引擎/版本/真实数据/未 commit/push/Release/签名/未联网；原件只读；所有副本/日志/自测数据都在外部 `WORK = E:\Downloads\DeepSeek\gtbox-compat-20261222\new-godot-runcopy-guard\`。

## 0. 结论速览

| 项 | 结果 |
|---|---|
| 静态风险（review 发现 7） | **已修**：`GodotRunCopy.Build` 旁置复制不再无上限；只读预扫描 + 复制期双计数，上限 **2 GiB / 20,000 文件**（仅计旁置，不含 exe/pck）。 |
| 跳过策略（保守） | 顶层跳过 `screenshots/screenshot/logs/log/crashes/crashdumps/crash_dumps/crash/temp/tmp/cache/.cache/.godot` 与 `Monosnap*` 目录；任意层跳过 `*.log/*.dmp/*.mdmp/Monosnap*` 文件；**Mods/saves/Wallpapers/Licenses 不按名猜删**，计入上限。跳过项写进度警告 + `meta.SkippedCompanions`，不静默。 |
| 超限行为 | 预扫描在**删除旧副本前**完成：超限直接返回失败，列出实际数量/字节、上限与最大 5 个待复制文件；原目录与旧运行副本均保留，无半成品。复制期若文件数/字节增长再超限：抛明确错误 → 既有 `CleanupFailedDir()` 清掉半成品 → 返回失败。 |
| 必需旁置保留 | 真实 **Byte** 新守卫副本：`CompanionFiles=195`、`CompanionBytes=83,426,849`；`data_DesktopPets_windows_x86_64`（187 文件）+ `geqo.windows.template_release.x86_64.dll` + Mods/Wallpapers/Licenses 全保留，`SkippedCompanions=[]`，真机启动到 `DesktopPets` 标题并自然 exit 0。合成测试同断言。 |
| 测试 | 新增 `SelfTest.GodotRunCopyGuard.cs` **6 条断言全部 PASS**；Debug `GTBox.exe --selftest`：**通过 1490 / 1490 ✔ 全部通过**（HEAD 基线 1484 + 本任务新增 6；日志 `WORK\selftest-data\logs\selftest-20261222-203517.log`）。 |
| 真实回归（4 桶） | **Mobhent** 重建 exit0（写入 7987/46，旁置 0）→ 真机标题 `Mobhent` → 自然 exit0；**BDCC** 重建 exit0（写入 210/1，旁置 0）→ 标题 `BDCC (DEBUG)` → exit0；**Byte** 重建 exit0（写入 4/1，旁置 195 文件）→ 标题 `DesktopPets` → exit0；**GoingFlat** 重建 exit0（写入 21920/3，旁置 10 文件 131,810 B）→ 标题 `Going Flat` → exit0。 |

## 1. 风险、调用方与真实样本统计

### 1.1 review 发现与调用方
`docs\evidence\ponytail-review-18732-2026-12-22.md` 发现 7：原 `GodotRunCopy.cs` L179-248 的 `CopyCompanionDir` 递归复制 exe 同目录所有非 reparse 文件/目录，仅排除 `.pck/.lnk/.tmp/gtbox_overlay*/.git/gtbox-run*`，无总字节/文件数上限，也不排除 screenshots/logs/saves 等。每次 Build 还会先删旧 run-copy（含副本内产生的存档/缓存）。

调用方核对：`GodotOverlayCommand.Run`（`--run-copy`）、`RuntimeTranslationPrep.Prepare`（`GodotRunCopy.Build(game, project)`）、`NativeHostWindow` 只消费 `GetRunEntry`/Meta；`GodotRunCopy.Launch/Remove/IsInstalled` 未改。`Build` 只在原 4 个可选参数后追加 `long maxCompanionBytes = MaxCompanionBytes, int maxCompanionFiles = MaxCompanionFiles`，现有调用全部兼容；该参数仅用于单测用小上限验证，不是配置框架。

### 1.2 五个真实样本旁置结构（只读统计，`tools\compat-godot-native\scan_runcopy_sidecars.py`）

| 样本（原件只读） | 顶层文件/目录 | 旁置统计（不含 exe/pck） | 运行必需旁置 | 守卫处理 |
|---|---|---:|---|---|
| **pone** 4.6 (`godot\work\pone-pristine`) | `pone.exe` 104,437,248 B；`pone.pck` 26,738,624 B | 0 文件 / 0 B | 无（exe+pck 足够；旧报告已真机验证） | exe/pck 原逻辑；无旁置可复制 |
| **Mobhent** 4.7.2 | 仅 `Mobhent.exe` 477,538,104 B（内嵌 pck） | 0 / 0 | 无 | 同上 |
| **BDCC** 3.6.2 | `BDCC.exe` 34,263,552 B；`BDCC.pck` 121,481,760 B | 0 / 0 | 无 | 同上 |
| **GoingFlat** 4.4.1 | `GoingFlat.exe` 682,295,936 B；`licenses\`（7 文件）；`CHANGELOG.md`、`README.txt`、`SAVES.txt` | **10 文件 / 131,810 B**（licenses 119,853 + 7,760 + 2,698 + 1,499） | 无（仅版权/说明文本；非运行必需但极小） | 保留复制（不猜删；无跳过项） |
| **Byte** 4.7.1 mono | `Byte.exe` 109,462,736 B；`Byte.pck` 555,537,936 B；`geqo.windows.template_release.x86_64.dll`；`data_DesktopPets_windows_x86_64\`；`Licenses\`；`Wallpapers\`；`Mods\` | **195 文件 / 83,426,849 B** = data 目录 **187 文件 / 82,353,915 B** + geqo DLL 1,044,688 + Licenses 5/18,440 + Wallpapers 1/9,190 + Mods 1/616 | **geqo DLL + data_DesktopPets 目录必需**（缺则 GDExtension 找不到、窗口单色不出标题，见 §4.1 对照）；Mods/Wallpapers/Licenses 极小且可能用户可见 | 全部保留复制；`SkippedCompanions=[]` |

**统计结论（不臆测）**：五个真实原件都**没有**顶层 `screenshots/logs/saves/crashdumps/temp` 大目录，也没有单独生成的大日志文件；`pone/Mobhent/BDCC` 根本没有旁置。Byte 的 `Mods` 只有 616 B `README.txt`、`Wallpapers` 只有 9,190 B `Example_wallpaper.png`、`Licenses` 只有 18,440 B，均非大目录且可能参与运行/用户可见，因此**不按名跳过**；`saves` 可能是玩家存档（拷贝隔离可保留进度），同样不按名跳过，若真的大到超限会明确失败。GoingFlat 的 licenses/README/CHANGELOG/SAVES 共约 0.13 MB，保留与旧行为等价。

## 2. 最小安全策略与代码改动（`src\GTBox.Core\Engines\GodotRunCopy.cs`）

1. **常量与上限**：`public const long MaxCompanionBytes = 2L * 1024 * 1024 * 1024;`、`public const int MaxCompanionFiles = 20_000;`。相对 Byte 旁置约 84 MB / 196 文件，余量约 24× / 100×；上限只统计待复制旁置，不含 exe/pck/已跳过项。代码内含 ponytail 风格 `shortcut:` 注释说明为何不猜删 Mods/saves、何时升级（合法超大旁置游戏再考虑用户可选清单）。
2. **明确非运行跳过清单**：
   - 顶层目录：`screenshots, screenshot, logs, log, crashes, crashdumps, crash_dumps, crash, temp, tmp, cache, .cache, .godot`；`Monosnap*` 目录。
   - 任意层文件：`*.log`、`*.dmp`、`*.mdmp`、`Monosnap*`。
   - 保留原有排除：任意层 `*.pck`（顶层 pck 仍按原逻辑由步骤 2 单独复制，多 pck 兼容）、`*.lnk`、`*.tmp`、`gtbox_overlay*`、`MetaName`、`.git`、`gtbox-run*`；reparse point 文件与目录一律不跟随（预扫描与复制两处都判断 `FileAttributes.ReparsePoint`）。
3. **预扫描（`ScanCompanions`）**：在 `Directory.Delete(dir,true)` 与任何复制之前，对 `srcGameDir` 只读遍历，口径与实际复制一致（顶层 exe/旧排除、reparse、跳过的顶层目录不进入；`.log` 等计为跳过；其余累加 file count/bytes 并维护最大 5 文件）。超限返回 `(false, ...)`：不删除旧副本、不创建新目录、不动原件；消息例：
   `Godot 旁置运行文件超出安全上限：待复制 1 个文件 / 1.5 MB，上限 100 个 / 1.0 MB（只计旁置文件，不含 exe/pck）。…原目录与旧运行副本均未改动；最大待复制文件：data/huge-sidecar.bin 1.5 MB。…（不会静默跳过必要旁置文件）。`
   遍历本身异常（权限等）也明确返回失败，旧副本保留。
4. **复制期守卫**：`CopyCompanionDir`/顶层文件循环每复制一个旁置即用目标文件实际 `Length` 累加 `companionFiles/companionBytes`；超限抛 `InvalidOperationException("旁置运行文件复制中超出安全上限…")`，落入既有 `catch` → `CleanupFailedDir()` 删除半成品副本并返回失败（原件不动）。这样即使扫描后文件增长（TOCTOU）也不会半复制后静默启动。
5. **可观测性**：预扫描有跳过项时 `progress` 输出 `· 已跳过非运行旁置（截图/日志/崩溃转储/临时缓存，不复制、不改原目录）：…`；元数据 `gtbox-run-copy.json` 新增 `SkippedCompanions`（相对路径列表，目录带 `/`）、`CompanionFiles`、`CompanionBytes`。`Copied` 维持真实复制列表（含被保留的 Mods/Wallpapers/Licenses 等）。
6. 未改白名单写回/i18n/覆盖告警逻辑；未动 `GodotAdapter` 的重复 `InspectI18nRuntime`（review 的 Nice 项，不在 P2 范围）。

## 3. 单测 / 合成 harness

- 新增 `src\GTBox.App\SelfTest.GodotRunCopyGuard.cs`，在 `SelfTest.cs` 的 `TestGodotPatchStats(root)` 后注册一行 `TestGodotRunCopyGuard(root)`。合成 pck（`hello.json`："Hello"→"你好"）+ 假 exe + 合成旁置，走真实 `GodotRunCopy.Build` 全流程；测试结束 `Remove` 副本并清临时目录。
- 合成场景 A（Byte 式）：必需 8 文件 = `geqo.windows.template_release.x86_64.dll` 192KB + `data_DesktopPets_windows_x86_64\System.Private.CoreLib.dll` 128KB + `...\sub\runtime.dll` 32KB + `Mods\README.txt` 616B + `Wallpapers\Example_wallpaper.png` 9,100B + `Licenses\EULA.txt` 1,700B + `README.txt` 100B + `input.map` 200B；非运行大目录：`screenshots\` 2×384KB、`logs\run.log` 512KB、`crashdumps\crash.dmp` 512KB、`temp\scratch.bin` 512KB、顶层 `game.log` 512KB、`Monosnap 2026-12-22 20-00-00.png` 384KB、data 子目录 `debug.log` 512KB；旧排除 `.git/`、`gtbox-run-old/`、`gtbox_overlay.pck`、`shortcut.lnk`、`scratch.tmp`；以及 junction `linked_external` → 外部 `outside-target`（含 256KB `huge-outside.bin`）。
  - PASS 1：8 个必需旁置全部保留且字节一致，`CompanionFiles=8` 等于字节和，游戏 exe/pck 在，译文写入 1 条，消息含 `已填译文 1 条`。
  - PASS 2：所有非运行大目录/文件与 junction 均未出现在副本；进度含 `已跳过非运行旁置`；meta `SkippedCompanions=[game.log, Monosnap…png, crashdumps/, data_DesktopPets_windows_x86_64/debug.log, logs/, screenshots/, temp/]`（确认非静默）。
  - PASS 3：原排除项不复制；原件 screenshots 仍在；junction 已创建（`junctionCreated=True`）且不被跟随，外部目标文件仍在、副本无 `linked_external`。
- 合成场景 B（字节上限）：`data\huge-sidecar.bin` 1.5 MB，小上限 1 MiB/100 文件；预先在旧 run-copy 目录放 `old-copy-sentinel.txt`。PASS：`Build` 返回 false，消息含 `超出安全上限`、`1.5 MB`、`huge-sidecar.bin`；旧 sentinel 仍在，旧目录无 `game.exe`/meta（旧副本未被删、无半成品）。
- 合成场景 C（文件数上限）：`data\asset-0..4.dll` 5 个小文件，上限 3 文件；PASS：返回 false，消息 `5 个文件`/`上限 3 个`，旧 sentinel 保留，不静默丢关键文件。
- PASS 6：默认上限 `bytes=2147483648 files=20000`（>=1 GiB / >=10000 文件），相对真实 Byte 旁置余量充足。
- `tools\compat-godot-native\scan_runcopy_sidecars.py`：只读统计真实原件/副本的顶层文件与目录计数、字节、reparse 数（报告 §1.2 数据来源；不写源目录、不跟随 junction），也用于原件回归前后核对。

**Selftest 实测**：`GTBox.exe --selftest`（Debug App 2026-12-22 20:33:07 构建，195,072 B），`GTBOX_DATA_DIR=WORK\selftest-data`，耗时 79.2 s，exit 0：
`结果：通过 1490 / 1490  ✔ 全部通过`；`· 已清理本次自测新建的 12 个项目文件`。日志 `WORK\selftest-data\logs\selftest-20261222-203517.log`（178,814 B），其中 `[PASS] GodotRunCopy 守卫` 共 **6** 条。任务提示当前约 1484；本任务新增 6 条断言 → 实际 1490（未改其它断言/未关旧测试）。

## 4. 真实副本回归（新守卫 GodotRunCopy，隔离 data；Debug CLI 2026-12-22 20:25:05 构建，0 error）

### 4.1 重建（`gtbox-cli.exe godotoverlay --game <原件只读路径> --run-copy`，各独立 `GTBOX_DATA_DIR=WORK\data-*`）

| 样本 | CLI 耗时 / exit | 写入 | CompanionFiles / CompanionBytes | SkippedCompanions | 复制旁置核对 |
|---|---|---:|---:|---|---|
| Mobhent | 26.3 s / 0（Build 24.2 s） | 7987 / 46 文件；告警 8693/7987/706 保持 | 0 / 0 | `[]` | 原件仅 exe，符合 |
| BDCC | 9.4 s / 0（Build 6.1 s） | 210 / 1 文件 | 0 / 0 | `[]` | 原件仅 exe+pck，符合 |
| **Byte** | 36.8 s / 0（Build 35.6 s） | 4 / 1 文件（`Properties/launchSettings.json`） | **195 / 83,426,849** | `[]` | 副本顶层：`data_DesktopPets_windows_x86_64`（187 文件）、`geqo.windows.template_release.x86_64.dll`、`Licenses`、`Mods`、`Wallpapers`、`Byte.exe`、`Byte.pck`；`Copied` 197 项；无 screenshots/.log/Monosnap 匹配。**与旧 round27 副本内容范围等价** |
| **GoingFlat** | 37.0 s / 0（Build 34.5 s） | 21920 / 3 文件；告警 21924/21920/4 保持（i18n 目标表 `zh_CN.json` 需游戏内切换语言） | **10 / 131,810** | `[]` | 副本 `licenses\` + `CHANGELOG.md` + `README.txt` + `SAVES.txt` + exe（+meta）；与旧行为等价 |

- 日志：`WORK\logs\{mobhent,bdcc,byte,goingflat}-run-copy.log`；元数据：`WORK\data-{mobhent,bdcc,byte,goingflat}\godot-run\<id>\gtbox-run-copy.json`。
- 说明：本机当时并行跑 selftest/多观察器，各 CLI 时间比上一安静轮略慢；数字为实测不修饰。Mobhent/GoingFlat 的已填/写入/未匹配数与上一轮一致（7987/21920），BDCC 210、Byte 4 与各自旧基线一致，无覆盖回退。

### 4.2 真实启动（新 `tools\compat-godot-runcopy\observe_godot_run.py`，`--windowed`，隔离 APPDATA/TEMP；点击/输入均未操作原件）

| 样本（新守卫副本） | Popen 返回 | 首可见 `Engine` 窗 | 标题就绪 | 窗口标题/尺寸 | 截图/OCR 摘要 | 关闭结果 |
|---|---:|---:|---:|---|---|---|
| **Mobhent** | 30.11 s | 50.08 s | 56.52 s | `Mobhent` 1616×939 | 标题帧 meanLuma 111.44、quantColors 498；OCR `Mobhent English … This game contains sexual content, explicit images and adult themes…`（成人门槛原文，`user://saves/` ERROR 为旧已记录非致命）；stderr 同旧 | WM_CLOSE t=62.59 → **自然 exit 0**（0.8 s） |
| **BDCC** | 20.66 s | 22.17 s | 26.57 s | `BDCC (DEBUG)` 1296×759 | 标题帧 meanLuma 47.89、quantColors 121；OCR `BDCC (DEBUG) BROKEN DREAMS … ENTER … Events`；stderr 仅退出期 teardown（同 pristine） | WM_CLOSE t=36.9 → **自然 exit 0**（2.2 s） |
| **Byte** | 31.01 s | 63.44 s | 68.61 s | `DesktopPets` 1152×648 | 首可见帧与标题帧 PrintWindow 分别单色灰 77 / 黑 0（与旧 round27 观察同一捕获时序；本轮只做启动快速回归，不重复 EULA 文字验收）；stderr 是游戏资源 `invalid UID … using text path instead` 警告+退出 `1 ObjectDB instance was leaked at exit`，**无 GDExtension/geqo DLL not found** | WM_CLOSE t=79.02 → **自然 exit 0**（2.2 s） |
| **GoingFlat** | 30.09 s | 64.91 s | 72.45 s | `Going Flat` 563×1011 | 启动帧 OCR `Going Flat … GODOT Game engine`；标题帧 meanLuma 19.0、quantColors 135；OCR `Going Flat 20:39 BEFORE WE START Are you 18 or older? … Yes, I'm 18 or older No`；stderr 空；stdout `Godot Engine v4.4.1.stable.official.49a5bc7b6` | WM_CLOSE t=78.88 → **自然 exit 0**（0.6 s） |

- **Popen 20~31 s 现象如实**：当时主机有并行构建/自测/多观察器负载，与前一轮 BDCC 旧记录 30.43 s 同类瞬时慢；观察器后台线程计时并等足够长，四个进程均正常出现标题窗口并自然退出。本任务不把本轮 Popen 时间当作性能基线。
- Byte 缺旁置对照（上一轮证据，仍适用）：旧不完整 triage 副本只有 `Byte.exe+Byte.pck`，150 s 一直 1152×648 单色 meanLuma=36.0、无标题，stderr `GDExtension dynamic library not found: 'res://addons/geqo/geqo.gdextension'`。本轮新守卫副本含 geqo DLL+data 后 68.61 s 到 `DesktopPets` 标题并自然 exit0，证明守卫未误删必需旁置。
- 原始证据：`WORK\screenshots\{guard-mobhent,guard-bdcc,guard-byte,guard-goingflat}\observe-summary.json`、`stdout.txt`、`stderr.txt`、`shot-*.png/.ocr-*.txt`；控制台 `WORK\logs\guard-*.observe.log`。

## 5. 边界 / 未验 / 风险

1. **跳过清单保守但有取舍**：顶层名为 `screenshots/logs/crashes/crashdumps/temp/tmp/cache/.godot` 或 `Monosnap*` 的目录被跳过（合成验证）；若某真实游戏把运行必需数据放在这些同名顶层目录，会被漏复制而启动缺文件——这是按「明显非运行产物」的显式取舍；嵌套目录不按名跳过（降低误伤），只有 `.log/.dmp/.mdmp/Monosnap*` 文件在任意层跳过。未对每个真实样本反编译/验证这些目录的运行时意义；已测五样本原件均无这些目录，回归不受影响。
2. **Mods/Wallpapers/Licenses/saves 默认仍复制**（不猜删；Byte 的极小目录验证保留）：若用户原件里 Mods/saves 等非常大，会触发 2 GiB/20,000 上限而**明确失败**（旧副本保留），不会自动跳过这些目录；用户需自行移走/清理非运行大目录后重试。若未来要支持用户选择复制清单/忽略规则，再升级（见代码 `shortcut:` 注释）；本轮未加设置项/UI/配置框架。
3. **复制期 TOCTOU 超限路径**：已实现计数+抛错+`CleanupFailedDir`，但单测未直接制造复制中途增长竞争（仅代码走查）；正常超限由预扫描在删旧副本前阻断并已单测（字节、文件数两种）。预扫描与实际复制之间若有新文件/增长，则进入该异常路径，不留半成品。
4. **上限数值**：2 GiB/20,000 为保护性经验值（Byte 旁置 84 MB/196 文件的约 24×/100×）；未对合法超大旁置游戏（例如多 GB 外置资源但非 pck）逐一验证，此类会显式失败并列出最大文件，不会静默。
5. **回归范围**：本轮真实重建并启动 Mobhent / BDCC / Byte / GoingFlat 四桶；**pone 仅只读统计、未重建未启动**（前轮已真机验证，且其无旁置不触及守卫新增路径）。GoingFlat 仅验证启动到标题/成人确认页并自然退出，**未重复语言切换中文 UI 验收**（上一轮已有正证）；Byte 本轮只确认启动到 `DesktopPets` 标题与自然退出，**未重复 EULA 文本验收**（上一轮 round27 已验）。Mobhent 706 未匹配/Sachiko 等覆盖告警逻辑本轮未改。
6. 未改 `InspectI18nRuntime` 重复扫描（review Nice 项，非本 P2）；未改旁置之外 exe/pck 复制/写回逻辑。`GodotRunCopy.Build` 的 2 个可选上限参数是为单测复现小上限而加的最小接缝，产品调用使用默认值。
7. 原件只读：`GoingFlat`、`Mobhent`、`BDCC`、`Byte`、`pone` 原件目录只做枚举/读文件/启动副本；副本/AppData/日志全部在 `WORK`，未写原件；未 commit/push/Release/签名/改版本/联网/碰 H 真实数据。

## 6. Ponytail 遵守回执与证据索引

- **skill 回执**：已重新加载 `ponytail` 并遵守：①先 grep 调用方（`GodotOverlayCommand`、`RuntimeTranslationPrep`）并读 review 发现 7 与五份真实原件结构，再改共享的 `GodotRunCopy.Build` 根因一次；②取最小完整改动：复用既有 `CleanupFailedDir`、排除/reparse 逻辑、`SelfTest` Check 框架，无新配置框架/无新依赖/无无关重构；③未砍校验：保留原有排除/reparse/白名单/落盘校验，新分支加常驻 `SelfTest.GodotRunCopyGuard` 6 断言+真实 Byte/Mobhent/BDCC/GoingFlat 回归；④已知限制在代码 `shortcut:` 注释与本报告 §5 写明；⑤结束回执说明见最终答复（含跳过/未验与风险）。

| 内容 | 路径 |
|---|---|
| 改动源码 | `src\GTBox.Core\Engines\GodotRunCopy.cs`（+134/-14；`MaxCompanionBytes/Files`、`ScanCompanions`、`CountCopiedCompanion`、跳过/上限告警、meta 字段） |
| 单测 | `src\GTBox.App\SelfTest.GodotRunCopyGuard.cs`（新，约 220 行，6 断言）；`src\GTBox.App\SelfTest.cs` 注册 +1 行 |
| 只读统计 harness | `tools\compat-godot-native\scan_runcopy_sidecars.py` |
| Selftest 日志 | `WORK\selftest-data\logs\selftest-20261222-203517.log`（1490/1490，6 条守卫 PASS） |
| 构建日志（run-copy） | `WORK\logs\{mobhent,bdcc,byte,goingflat}-run-copy.log` |
| 新副本元数据 | `WORK\data-{mobhent,bdcc,byte,goingflat}\godot-run\<id>\gtbox-run-copy.json` |
| 启动观察证据 | `WORK\screenshots\{guard-mobhent,guard-bdcc,guard-byte,guard-goingflat}\*`、`WORK\logs\guard-*.observe.log` |
| 上游 review | `docs\evidence\ponytail-review-18732-2026-12-22.md` 发现 7 |
| 上一轮真实旁置/启动证据 | `docs\evidence\godot-runcopy-bdcc-warnings-2026-12-21.md`、`WORK` 前一轮 `new-godot-runcopy`（round27 Byte 对照记录） |
