# Godot 真实游戏兼容复现与安全副本补丁 — 证据报告（2026-12-21）

范围：任务 `task-73` 首轮。只读原始游戏与 H 安装/数据；所有写入发生在隔离目录
`E:\Downloads\DeepSeek\gtbox-compat-20261221\godot\`。不改版本号、不 commit/push、不联网上传。

## 0. 结论（先看这里）

1. **用户实测样本 `ponedec-pinkie\pone.exe` 已确认现有 Godot「注入」路线必不生效的根因层**：
   `pone.exe` 是 Godot **4.6.stable**，内含 `without support for path overrides` 报错串，导出时禁用了路径覆盖。
   现有 `GodotOverlay.SupportsPathOverrides` 静态判定返回 false，`godotoverlay --check` 直接输出「这个构建支持 --main-pack 覆盖：否」；
   `RuntimeTranslationPrep.PrepareGodot` 在该分支返回 `PathOverridesDisabled`，不会生成覆盖包，也就没有任何译文进入游戏。
   这不是译文没写进去，而是 **`--main-pack` 覆盖包这条路在这类构建上被引擎拒绝**。参考软件 RenpyThief 走的是进程内 hook，不依赖 `--main-pack`。
2. `pone.pck` 未加密（1305 个条目）：正文已在 `json/*.json`（6 个文件，381 条）；另有 29 条落在 `.gdc/.scn` 二进制（11 个文件）。
   `extract --from en` 成功提取 410 条。
3. **只改 JSON 的原地回写 + 副本启动在真实 pone 上通过数据级与进程级验证**：
   `apply` exit 0，只改 6 个 JSON / 381 处，其余 1299 个条目（含全部 .gdc/.scn/.res）逐字节不变，exe 不变；
   修改后的 pck 被 Godot 4.6 正常加载，副本启动 10s/16s 存活、窗口 `Pone` 出现、stdout/stderr/Godot 日志无 ERROR。
4. 本轮新增**安全副本补丁原型**（不改原游戏）：`godotoverlay --game <exe> --run-copy`。
   把 exe+pck 复制到 `data\godot-run\<gameId>\`，**只写 .json/.csv/.txt/.po 等纯文本 + i18n，整组跳过 .gdc/.scn/.res**，然后运行副本 exe（不走 `--main-pack`）。
   真实 pone 复跑：原 exe/pck 哈希不变；项目里把 410 条全填译文后重建，二进制 29 条被跳过，副本 pck 与「只翻 JSON」版本逐字节相同；副本启动存活。
   `--remove-run-copy` 可一键卸载（删副本目录）。
5. **尚未验证**：游戏里实际对话气泡的中文显示（画面级 OCR 未取得中文证据）。自动化能进入游戏窗口（标题 `Pone`、`--resolution 1024x576` 启动画面），
   但无法稳定点开对话；OCR 只能读到标题栏与启动 splash 的英文。数据层已证明副本包里是中文译文，但「实际显示中文」在本报告中明确标为 **未验证**。
6. 覆盖包路线仅保留给「允许路径覆盖且过安全闸（Godot 4.0–4.4）」的构建；Godot 3 / 4.5+ / 禁用路径覆盖的构建不再应默认把 `--main-pack` 当作可用注入。
   本轮未改共享 `RuntimeTranslationPrep.cs` / `NativeHostWindow.xaml.cs`（只读），宿主接线见 §6。

## 1. 复现环境

| 项 | 值 |
|---|---|
| GTBox 安装版 | `H:\Game\Other\GTBox\gtbox-cli.exe` / `GTBox.exe`，build-info 1.87.20、commit da48e54，只读调用 |
| 隔离根目录 | `E:\Downloads\DeepSeek\gtbox-compat-20261221\godot\` |
| 隔离数据 | `data\`、`data-runcopy\`、`data-fulltest\`（自建 settings.json：UpdateAutoCheck=false、ProviderId=echo、SourceLang=en；空 library） |
| 隔离用户目录 | `runtime\appdata-*`、`runtime\localappdata-*`（供 Godot `user://` 写入，避免 APPDATA 只读导致崩） |
| 原始样本 | `E:\Other\Game\...` 只读，未写入；实验全在 `samples\` / `work\` 副本上做 |
| 新建 CLI | 用 `dotnet build src\GTBox.Cli\GTBox.Cli.csproj -c Release --artifacts-path ...\godot\artifacts` 构建，0 错误 |

## 2. 6 个 Godot 样本静态检查（隔离副本）

`godot-cli info` 全部识别为 `Godot（godot） 可提取=True 可回写=True`；`godotoverlay --check`：

| 样本 | 支持 --main-pack | 备注 |
|---|---|---|
| pone-pinkie（pone.exe） | **否**（禁用路径覆盖） | 外部 pone.pck 26.7MB，Godot 4.6.0 / v3，未加密 |
| SachikoNoKoufukuron.exe | **否**（禁用路径覆盖） | 单 exe |
| InterdimensionalTFRogueWIN.exe | **否**（禁用路径覆盖） | 单 exe |
| ZombieSurvivalGame.exe | **否**（禁用路径覆盖；另有文件表加密） | 历史自测：pck v4 / flags=0x3 读不出 |
| Project Hadal V0.3141.exe（4.5.x） | 是 | 后续被 4.5+ 改二进制的安全闸拦（历史实测 p_buffer） |
| 魅魔庄园 Succ.exe（Godot 3 / v1） | 是 | 后续被 Godot 3 安全闸拦（历史实测 Cannot get class） |

→ 8 个库内 Godot 样本中至少 4 个在 `SupportsPathOverrides` 这一层就被判不可用；另外 2 个过不了安全闸；**只有 Godot 4.0–4.4 且不禁用路径覆盖的构建才可能走覆盖包**。

## 3. pone 复现细节

### 3.1 样本事实

- `pone.exe` 104,437,248 B，PE 内 ASCII：`Godot Engine v4.6.stable.official`、`without support for path overrides`、`disable_path_overrides`。
- `pone.pck` 26,738,624 B：`GDPC`、format=3、4.6.0、flags=2（REL_FILEBASE）、file_base=112、dir_offset=26614560。
- 1305 条目：`.import` 480、`.oggvorbisstr` 243、`.ctex` 231、`.remap` 166、`.gdc` 88、`.scn` 62、`.res` 16、`.json` 8、`.fontdata` 6 等。
- `.gdc` 原始头部示例：`47 44 53 43 65 00 00 00 90 4D 00 00 28 B5 2F FD…` = `GDSC` + version 101 + 解压后大小 0x4D90 + zstd 帧；`GodotScriptBin.TryUnwrap` 对 84/84 个脚本都成功（解包到 `analysis\pone-plain`）。
- 对话资源：`.godot\exported\133200997\export-*-dialogue_{pinkie,aj,rarity}.res` 明确引用
  `res://json/{pinkie,aj,rarity}_lines{,_horny}.json`（`DialogueFile.datafile/hornyfile`）。
- `project.binary`（2924 B）含 `application/config/name=Pone`、`main_scene=uid://47muwop5obf2`、autoload `Enums/Globals/Record` 等。

### 3.2 提取（H 安装版 1.87.20）

命令：`gtbox-cli extract --game <samples\pone-pinkie\pone.exe> --from en`（`out\extract-pone.log`）→ exit 0，410 条：

| 来源 | 条数 |
|---|---|
| `pck\|json/pinkie_lines.json` | 97 |
| `pck\|json/pinkie_lines_horny.json` | 84 |
| `pck\|json/aj_lines.json` | 50 |
| `pck\|json/aj_lines_horny.json` | 50 |
| `pck\|json/rarity_lines.json` | 50 |
| `pck\|json/rarity_lines_horny.json` | 50 |
| `pck\|scripts/gui/control_panel.gdc` | 11 |
| `pck\|scripts/gui/frame.gdc` / `scripts/game.gdc` | 1 + 1 |
| `pck\|scripts/sex_bone.gdc` | 2 |
| `pck\|scripts/transform/{ik_joint,grab,ik_calculate}.gdc` | 1 + 1 + 1 |
| `pck\|.godot/exported/…/{gui,startup,pen_type_selection,control_panel}.scn` | 6 + 2 + 2 + 1 |

即 **JSON 381 条（93%）是真对话**；二进制 29 条是 HUD 标签、教程文字、节点名等，Godot 4.6 的 `.gdc` 在其中被 zstd 解压扫描到（`z` 前缀定位符）。

### 3.3 裸启动基线（samples\pone-pinkie，未改）

`launch-capture.ps1` 启动 `pone.exe --windowed --resolution 1024x576 --verbose`，独立 APPDATA（`runtime\appdata-baseline-pone`）：
- 5s / 10s / 16s 均存活；顶层可见窗口 `class='Engine' title='Pone' size=1040x615`（PrintWindow 截图 `out\baseline-pone\win-t{5,10,16}-1.png`）。
- stdout 正常加载资源，无 ERROR/SCRIPT ERROR；stderr 空；`APPDATA\Godot\app_userdata\Pone\logs\godot.log` 开头为 `Godot Engine v4.6.stable.official.89cea1439`。
- OCR（Windows OCR，`tools\ui-lifecycle-regression\ocr-read`，放大后）：
  - t=5：`Pone`、`MARES OF THE NIGHT`（启动 splash，英文）。
  - t=10/16：只有标题栏 `Pone`、窗口按钮符号，**无可识别正文**（画面主要是图形，OCR 读不到对话文字）。

### 3.4 仅 JSON 写回（H 安装版 `apply --no-backup`）

项目处理：`tools\compat-godot\patch_project.py <project.json> json-only` 只给 `pck|json/*` 381 条填确定性中文译文（`【中】汉化测试文本：…`），其余置 `Excluded=true`。
- `apply` exit 0：`已更新 6 个文件、381 处文本`（`out\apply-pone-jsononly.log`）。
- 哈希：`pone.exe` 写回前后均为 `5DC964CB…F718BB8`（不变）；`pone.pck` `ACF7B01E…97B803` → `098947F4…5DD6BE4`；大小 26,738,624 → 26,745,440。
- 解包逐文件对比（`analysis\pone-pck` vs `analysis\pone-pck-patched`）：1305 + manifest 中 **仅 6 个 JSON 变化**，其余 1299 个文件逐字节相同（含全部 `.gdc/.scn/.res`）。
- 补丁后启动（`out\patched-pone`，`runtime\appdata-patched-pone`）：5/10/16s 存活，窗口 `Pone` 1040x615，stdout/stderr 无 ERROR。
- 与基线截图差异只有 splash/待机动画的小像素带（2393 px 在顶部），OCR 仍只读得到标题栏；**没有据此宣称看到中文对话**。

### 3.5 全量写回对照（含 .gdc/.scn 译文；风险实测）

在另一份干净副本 `work\pone-fulltest` 上，给全部 410 条填译文后 `apply --no-backup`（`out\apply-pone-full.log`）：
- exit 0：`已更新 13 个文件、388 处文本`；包括 `.gdc` 4 个文件（`frame.gdc` 4 处、`transform/grab.gdc` 5 处、`ik_calculate.gdc` 6 处、`ik_joint.gdc` 7 处：解压→定长空格补齐→**重新 zstd 压缩**）与 `.scn` 定长替换 7 处（22 处因超长跳过）。
- 启动 5/10/16s 存活、无 ERROR（`out\fullapply-pone`）。**本次 pone 4.6 短时启动未复现崩溃**；但被重压缩的 `.gdc` 属于交互/状态脚本（如 grab），16s 启动未触发加载，未验证交互；历史 Project Hadal 4.5.1 已实测重压缩后 `p_buffer[0] != 'G'`、魅魔庄园 Godot 3 报 `Cannot get class`。
- 因此安全策略仍是：**默认只写纯文本，不碰二进制**；是否允许「全量写回」需单独开关/风险提示，不能作为 pone 这类 4.6 游戏的默认路径。

### 3.6 新原型：安全副本补丁（真实 pone 复跑）

命令（新构建 CLI，`data-runcopy` 数据目录，`work\pone-pristine` 为原始 exe+pck 的干净副本）：

```
gtbox-cli godotoverlay --game <...\work\pone-pristine\pone.exe> --run-copy
```

结果（`out\run-copy-build.log`、`out\pristine-hashes.txt`）：
- 原 `work\pone-pristine\pone.pck` 哈希 `ACF7B01E…97B803`、`pone.exe` `5DC964CB…F718BB8` 在构建前后不变（从未写入）。
- 生成 `data-runcopy\godot-run\661cf2e5d3e0c701fb960fe09d6e1469\{pone.exe, pone.pck, gtbox-run-copy.json}`。
- **即使项目里 410 条全部有译文**：日志明确「安全文本模式：已跳过 11 个二进制资源（.gdc/.scn/.res）共 29 条译文」；只写 6 个 JSON / 381 处；产物 pck 与「只翻 JSON」版本逐字节相同（`pck byte-identical = True`），`pone.exe` 与原件逐字节相同。
- 启动副本 `data-runcopy\godot-run\…\pone.exe --windowed --resolution 1024x576`（`out\runcopy-pone`）：5/10/16s 存活，窗口 `Pone`，无报错。
- `godotoverlay --game … --check` 额外显示「安全运行副本：已生成 → …」；`--remove-run-copy` 成功删除副本目录（`out\run-copy-check.log`、`out\run-copy-remove.log`）。

## 4. 根因分层判定（对应用户「Godot 注入翻译不生效」）

| 层 | pone 实际情况 |
|---|---|
| 引擎识别 | ✅ 正常（`info` 识别 Godot，pck 读到 1305 条目） |
| pck 加密/版本 | ✅ 未加密；v3/4.6 能读、能提取、能重打包并被引擎加载 |
| 路径覆盖闸 | ❌ **第一层根因**：`disable_path_overrides` → `--main-pack` 被拒，覆盖包不可用（`RuntimeTranslationPrep` 返回 `PathOverridesDisabled`） |
| 安全闸（Godot 3 / 4.5+ 二进制） | ❌ 第二层：即便允许路径覆盖，Hadal 4.5.x 会 GateBlocked；魅魔庄园 v1 被拦。覆盖包仅对 4.0–4.4 可行 |
| 常规写回 | ⚠ 对 JSON 正文有效；但对 `.gdc/.scn/.res` 会重压缩/定长替换，4.5+ 有历史崩溃证据，本次 pone 4.6 全量回写短时启动未崩但交互未验证 → 不能默认全量 |
| 译文写入/回读 | ✅ 原始 `apply` 与安全模式均回读校验通过；副本 pck 内 JSON 已是中文 |
| 游戏实际画面 | ⏳ **未验证**：能启动到主界面（OCR 无正文/中文），未进入对话截图；需人工点开对话后 OCR 取证 |
| UI 降级确认 | 共享宿主 `NativeHostWindow` 会弹「先写回再启动」确认（走 `GodotAdapter.Apply` 全量写回）——对 4.5+/4.6 有把 `.gdc` 改坏的风险，应由 lead 改为优先走安全副本补丁 |

## 5. 本轮代码改动（全部在 Godot 专属作用域内）

1. `src\GTBox.Core\Engines\GodotAdapter.cs`
   - 新增 `SafeTextExt`（`.json/.csv/.txt/.tsv/.po/.pot`）与 `public static bool IsSafeTextEntry(string entryPath)`。
   - `ApplyCore(..., bool mergeI18nInPlace, bool safeTextOnly = false)`：新增可选参数（默认 false，原调用方/覆盖包/普通写回行为不变）。
     `safeTextOnly=true` 时在分组阶段整组过滤掉非安全条目 → 二进制不进「解压-改-重压缩/定长替换」；没有可写文本时给出明确警告。
2. `src\GTBox.Core\Engines\GodotRunCopy.cs`（新）
   - `RunDir/GetRunEntry/IsInstalled/Build/Launch/Remove`：复制 exe + 外部 pck（跳过 `gtbox_overlay*`）到 `data\godot-run\<gameId>\`，调用 `ApplyCore(..., mergeI18nInPlace: true, safeTextOnly: true)` 只写纯文本 + i18n；写 `gtbox-run-copy.json` 元数据；返回原游戏未改、改了哪些文件/多少处；`Remove` 仅允许删 `data\godot-run\` 下子目录。
3. `src\GTBox.Core\CommandLine\GodotOverlayCommand.cs`
   - 新增 `--run-copy`、`--launch-run-copy`、`--remove-run-copy`；`--check` 显示「安全运行副本」状态；原有 `--build/--launch/--remove/--check` 覆盖包逻辑未改。
4. `tools\compat-godot\`（新）：`launch-capture.ps1`（隔离启动+PrintWindow 抓图+日志）、`launch-interact.ps1`（启动+系统点击/键盘+PrintWindow/CopyFromScreen 抓图）、`patch_project.py`（隔离项目填确定性中文测试译文）、`ascii_view.py` / `crop_ocr_prep.py` / `raw_search.py`（无视觉模型时的截图/字节辅助检查）、`GodotProbe\`（只读 pck/gdc 探测小工具）。

**未修改**：`GodotPck.cs`（`Saves\`）、`GodotOverlay.cs`（现有覆盖包逻辑保持）、`GodotScriptBin.cs`、`RuntimeTranslationPrep.cs`、宿主 XAML/ViewModel（共享只读）。版本号/签名/发布均未动。

## 6. 宿主接线建议（给 lead；需改共享文件，不在本轮作用域内）

在 `RuntimeTranslationPrep.PrepareGodot` 中，当覆盖包不可用（`!SupportsPathOverrides` 或 `CheckBuildable` 不过）时，先尝试 `GodotRunCopy.Build(game, project)`：
- 成功 → 返回 `ExtraArgs = ""`、`NeedsFileWriteback = false`、`Summary = "Godot：已生成安全运行副本（只写纯文本 .json/.csv/.txt/.po；原游戏不改）"`，并让宿主用 **`GodotRunCopy.GetRunEntry(game)`**（其 `ExePath/RootDir` 指向 `data\godot-run\<id>`）去 `NativeEmbedSession.StartAsync`；窗口标题/存档/封面仍按原 `game.Id`。
- 失败（项目里没有任何安全文本译文）→ 保留原有 `PathOverridesDisabled/GateBlocked` 提示，但**不要再默认建议全量写回**（尤其 4.5+ / 压缩 gdc）；可提示「有 N 条在二进制资源里，当前只能翻纯文本正文」。
- `NativeHostWindow` 的「先写回再启动」确认框：Godot 建议替换为「生成安全副本再启动」；卸载/重建入口可调用 `GodotRunCopy.Remove/Build`，`--check` 已可显示状态。若暂时只做最小接线，也可只在 Godot 4.5+ / PathOverridesDisabled 且 `GodotRunCopy.Build` 成功时改走副本条目。
- 运行副本占用磁盘约等于 exe+pck（pone ≈125MB）；每次 rebuild 会删除旧副本再复制，保留用户存档在 `%APPDATA%\Godot\app_userdata`（不受影响）。

## 7. 下一步（按优先级）

1. **人工/半自动对话取证**：在安全运行副本里点进对话（启动界面 `startup.scn` 有 `StartUp` 按钮；底部/侧栏为图标 UI），对白气泡截图 OCR 中文 + 同位置裸启动英文对照；确认中文字体在 Godot 默认字体回退下正常显示（不显示则评估字体替换，仍属安全文本路线外的新问题）。
2. lead 接宿主：`RuntimeTranslationPrep.PrepareGodot` + `NativeHostWindow` 走 `GodotRunCopy.GetRunEntry`；UI 增加「生成/重建安全副本」「删除副本」；`--check`/日志提示区分「纯文本可翻 N 条 / 二进制保留 M 条」。
3. 更多真实样本：Sachiko、Interdimensional（均禁用路径覆盖）跑 `extract → run-copy`，统计其中 JSON/CSV/TXT 占比；对正文在 `.gdc/.scn` 的游戏（Hadal、魅魔庄园）明确「安全文本模式不覆盖」并保留 fallback 提示。
4. 长期：native GDScript/Godot 文本 hook（参考 RenpyThief `Godot_x64.dll` 思路）处理 4.5+/4.6 的 `.gdc` 文本与纯二进制正文；另评估 `project.binary` 注入 autoload 方案（风险高，需谨慎原型）。
5. 若要让 `.gdc` 也能显示中文：需按 Godot 4.5+/4.6 的二进制 token/资源格式重写并校正校验/变体表，超出本轮小修范围。

## 8. 证据文件索引（隔离目录）

`E:\Downloads\DeepSeek\gtbox-compat-20261221\godot\`
- `out\extract-pone.log`、`out\apply-pone-jsononly.log`、`out\apply-pone-full.log`、`out\run-copy-build.log`、`out\run-copy-check.log`、`out\run-copy-remove.log`、`out\pristine-hashes.txt`
- `out\baseline-pone\win-t{5,10,16}-1.png`、`window-capture.txt`、`stdout.txt`
- `out\patched-pone\win-t{5,10,16}-1.png`、`out\fullapply-pone\…`、`out\runcopy-pone\…`
- `analysis\pone-pck\`（原始解包）、`analysis\pone-pck-patched\`（仅 JSON 写回后解包）、`analysis\pone-plain\`（84 个 gdc 解压明文）
- `data-runcopy\godot-run\661cf2e5d3e0c701fb960fe09d6e1469\`（安全运行副本 + `gtbox-run-copy.json`）
- `work\pone-pristine\`（原始 exe+pck 干净副本）、`data\projects\cbe64df3…project.json`（隔离提取项目）

> 诚实边界：本报告证明的是「覆盖包在 pone 等构建上为何必定不生效」＋「只用 JSON 的安全副本补丁能生成、能启动、二进制未被碰、原游戏未改」；
> **没有证明**用户肉眼可见的中文对话（未取得中文 OCR 画面），也没有把 native hook 或 `.gdc` 二进制修补做成可用方案。
