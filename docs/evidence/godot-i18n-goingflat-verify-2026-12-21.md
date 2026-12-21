# GoingFlat 选简体中文后真实画面验证 + Godot i18n 大包回归（task-98，2026-12-21）

范围：本轮只写 `tools\compat-godot-i18n\drive_goingflat_lang.py`、本报告及 `docs\evidence\godot-i18n-goingflat-verify-2026-12-21\` 关键截图/OCR；**未改任何产品源码**（`GodotAdapter.cs`、`GodotRunCopy.cs`、`GodotOverlayCommand.cs` 保持 HEAD `d7e991d`），未改版本，未 commit/push/Release/签名，未联网，未碰原件/H 真实数据；只操作自启 PID，APPDATA/LOCALAPPDATA/TEMP 全隔离。
隔离根 `WORK=E:\Downloads\DeepSeek\gtbox-compat-20261221\new-godot-i18n-verify\`；运行副本沿用 lead 新 Debug CLI 生成的 round28 隔离副本（不是原件、不在仓库内）。

## 1. 结论

**✅ 选简体中文后实际显示中文测试标记——已取得 zh-Hans-CN OCR 直接证据：`【中】汉化测试文本：…` 在 Language 设置页与主菜单均真实渲染。** task-93 遗留的“选简体后中文画面 OCR 未完成”已闭合。

- 切换前：年龄页 → CONTENT NOTE → 更新说明 → 主菜单 → Language 列表，画面全英文（无“汉化/测试文本”标记；符合“英文内置、安全副本不改 .gdc”的预期）。
- 在 Language 列表**等滚动完全停稳**（简体中文行连续两次 OCR 中心 y=846.5 不变，间隔 3.24 s，底部 Back 可见）后，按其 BOX 中心点击：约 4 s 后 Language 设置页标题与 Back 变为中文测试标记（zh OCR：`… PHONE SETTINGS 中 汉 化 测 试 文 本 ： Language … 〔 中 〗 汉 化 测 试 文 本 ： Back`；`汉化/测试文本/汉化测试文本` markerHits=true，cjk=15~18）。
- 点 Back 回主菜单：菜单项全部变为 `【中】汉化测试文本：New game / Saves / Load a save or replay any… / Settings / Desk mode / Language / Quit / Support on Patreon / Patreon`（zh OCR cjk=70）；再点主菜单 Language 再次进入同一中文设置页（cjk=15）；再 Back 回中文主菜单（cjk=69）。
- 结论边界：**Loc 读取并渲染 `i18n/zh_CN.json` 生效，无需重启、无需改名 `zh-cn`/改语言代码、无缓存问题**；游戏语言列表立即切换（切回主菜单/设置仍是中文）。中文可显示，不是乱码/方框。本轮验证的是确定性测试标记（`【中】汉化测试文本：<原文>`），**不是真实翻译质量/长译文排版**。
- OCR 字形说明：全角 `【中】` 被 Windows OCR 形近识别为 `〖中〗`/`〔中〗`/`（中〕`/`（中〕`，故字面 `【中】` 的 markerHit 为 false；但“汉化测试文本”汉字串在 zh 全图与 2x 裁剪放大 OCR 均稳定出现（`汉化`/`测试文本`/`汉化测试文本`=true），en-US 引擎不认中文（只输出英文选项与原标题）。截图 PNG 为原始像素证据。

## 2. 验证对象与回读核验

| 项 | 结果 |
|---|---|
| 运行的副本 exe | `E:\Downloads\DeepSeek\gtbox-audit-20261218\round28-goingflat-data\godot-run\2666dcdd787afe4d8daecfd4b8d80d93\GoingFlat.exe`，682,725,660 B，LastWriteTime 2026-12-21 21:08:10（lead 新 Debug CLI 生成的隔离副本；原件未运行） |
| 副本 meta | `ValuesChanged=21920, FilesChanged=3, ChangedPaths=[GoingFlat.exe], SafeTextOnly=true, BuiltAt=2026-12-21T21:08:10+08:00` |
| 本轮独立回读 `i18n/zh_CN.json`（`inspect_pck.py --read-entry`） | 21,388 keys，其中 **21,357** 条值含 `【中】汉化测试文本`；样例值 = `【中】汉化测试文本：<原文>` |
| 本轮独立回读 `i18n/en.json` | 21,388 keys，**0** 条标记（原样英文） |
| 隔离运行环境 | `APPDATA=WORK\runtime\goingflat-zh-verify4`（LOCALAPPDATA/TEMP 同隔离目录下），自启 PID；窗口 563×1011 `Engine`（竖屏手机布局），`PrintWindow(PW_RENDERFULLCONTENT)` 独占截本窗口像素；OCR = Windows.Media.Ocr（zh-Hans-CN / en-US） |
| 原始输出 | `WORK\screenshots\goingflat-zh-verify\`（`drive-summary.json`、`step-*.png`、`*.ocr-zh-Hans-CN.txt`、`*.ocr-en-US.txt`、`*.zoom2x.*`）；回读文件 `WORK\runcopy-read\{zh_CN,en}.json` |

## 3. 真实点击与 OCR 证据（最终轮 attempt4：总 69.9 s，WM_CLOSE 后自然 exit 0）

工具 `tools\compat-godot-i18n\drive_goingflat_lang.py`：每轮重新截本窗口 + OCR，按 BOX 中心换算客户区坐标（偏移 (8,31)）后 `PostMessage` 点击本窗口；不依赖前台点击（系统滚轮除外）。表内 t 为 Popen 返回后的秒数。

| t (s) | 动作 / 画面 | 证据 |
|---:|---|---|
| 0 | 启动副本（`--windowed --resolution 1024x576`，实际进竖屏 563×1011） | `drive-summary.json` launch/window |
| 13.23 | 点年龄页按钮 BOX `Yes, l'm 18 or older`（x178 y838 w208 h21，中心(282,848.5)）→ 进入 CONTENT NOTE | step-02 英文年龄页（标题行未点，防误点） |
| 17.30 | 点 BOX `《 understand` → 进入更新说明 | step-04 |
| 21.47 | 点 BOX `Continue` → 进入主菜单 | step-06 |
| 24.85 | **主菜单（英文，切换前对照）** | `step-09-main-before-language-en.*`（zh cjk=1，marker 全 false；en OCR：`A PHONE STRY GOING FLAT New game Saves Load a save or replay any day Settings Desk mode O Language Quit Support on Patreon vO.4.O • Patreon`） |
| 27.82 | 点 BOX `Language`（主菜单右列与 Settings 同行；BOX 中心约(407,758)）→ 打开 `PHONE SETTINGS / Language` 列表 | step-10 |
| 29.88 | 系统滚轮向下 8 格（`ob.wheel(hwnd,280,600,-8)`；PostMessage 滚轮在 attempt2 实测无效，故用系统滚轮） | step-11..13 |
| 32.98 | 首次 OCR 到 `简 体 中 文`：BOX x64 y836 w94 h21，中心 y=846.5；记录锚点 | `simplified_anchor` |
| ~36.2→38.27 | 再次 OCR 同一行 y 不变（稳定 3.24 s）且 `Back` 可见；先存稳定前对照帧 | `step-14-lang-menu-stable-before-zh.*`（zh OCR：`… PHONE SETTINGS Langu age Türkqe Deutsch Portugués (Brasil) PYCCKL'th EspafioI 0 Franqais 日 本 語 简 体 中 文 Back 0`，cjk=8 仅语言名/无测试标记；en OCR 不含汉字行：`… Espanol Franqais Back`） |
| 38.27 | **点击 `简 体 中 文` BOX 中心(111,846.5) → 客户区坐标(103,815)** | `click_simplified, waitedStableSeconds=3.24` |
| 42.02 | **Language 设置页变中文测试标记**（首次 seen） | step-15、`step-16-zh-first-seen-en-zoom.*`（cjk=17，zoom OCR 同；en OCR 仅英文） |
| 50.58 | 稳定后的 Language 设置页中文 | `step-18-zh-lang-page.*`（cjk=15，zoom 同） |
| 52.09 | 点含 Back 文本的 BOX `〔 中 〗 汉 化 测 试 文 本 ： Back`（x155 y920 w269 h22）中心 → 回主菜单 | `click_zh_back` |
| 56.37 | **主菜单中文**（cjk=70）：New game / Saves / Load a save… / Settings / Desk mode / Language / Quit / Support on Patreon / Patreon 全部带测试标记；“GOING FLAT” LOGO 与版本号保留原样 | `step-19-zh-after-back.*` |
| 58.10 | 在主菜单点 BOX `Language`（标记串 `…汉化测试文本：Language` 被 OCR 成 `Language`，中心约(407,758)）→ 再进 Settings→Language | `click_zh_language_again` |
| 62.25 | **再次进入设置页（中文）** | `step-20-zh-settings-again.*`（cjk=15，zoom 同） |
| 63.69 | 点 Back 标记 BOX → 回主菜单 | `click_zh_back_again` |
| 67.73 | **最终主菜单（中文）**（cjk=69） | `step-21-zh-main-final.*` |
| 69.43 / 69.93 | 循环结束；WM_CLOSE 后 0.5 s 自然 exit 0，无残留 | `loop_end`, `after_close{alive:false, exitCode:0}` |

### 3.1 OCR 原文摘录（zh-Hans-CN 全图）

- 切换前主菜单（step-09，cjk=1）：`Going Flat 2228 A PHONE STRY GOING FLAT New game Saves Load a save or replay any day Settings Desk mode O Language Quit Support on Patreon vO.4.O • Patreon`
- 语言列表稳定帧（step-14，cjk=8 为“日本語/简体中文”等语言名，无测试标记）：`Going Flat 22：四 PHONE SETTINGS Langu age Türkqe Deutsch Portugués (Brasil) PYCCKL'th EspafioI 0 Franqais 日 本 語 简 体 中 文 Back 0`
- **切换后 Language 页（step-16）**：`Going Flat 22：四 〖0〕以生00：PHONE SETTINGS 中 汉 化 测 试 文 本 ： 0 Language 0 English 0 、Tü rkqe Deutsch portu gu@s (Brasil) 0 PYCCK14L4 Espaä01 〔中〗汉 化 测 试 文 本 ： Back 0`（cjk=17，markerHits：汉化=true、测试文本=true、汉化测试文本=true）
- 2x 裁剪放大（step-16）：`… PHONE SETTINGS （中〕汉 化 测 试 文 本 ： 0 Language 0 English Tü rkge Deutsch Portugu@s (BrasiI) … 〖中〗汉 化 测 试 文 本 ： Back`
- 稳定 Language 页（step-18，cjk=15）：`Going Flat 22：四 中 PHONE SETTINGS 汉 化 测 试 文 本 ： Language English Tü rkqe Deutsch 0 portu gu@s (Brasil) PYCCK14L4 Espaä01 〔中〗汉 化 测 试 文 本 ： Back 0 0 0`
- **主菜单（step-19，cjk=70）**：`Going Flat 22：四 00〕卫《《訓 lli《文：A 州 0 GOING 0 FLAT 0 0 〔中〗氵又化 测 试 文 本 ： New game 〖中〗汉 化 测 试 文 本 ： Saves 〔中〕汉 化 测 试 文 本 ： Load a save or re play a n… 〖中〗汉 化 测 试 文 本 ： Setti ngs 〖中〗汉 化 测 试 文 本 ： Desk:mode 〖中〗汉 化 测 试 文 本 ： Language 〖中〗汉 化 测 试 文 本 ： Quit 〔中〕汊 化 测 试 文 本 ： Supporton Patreon VO.4.O … 〔中〕汉 化 试 文 本 ： Patreon 0`
- 2x 放大（step-19）：`〔生}龙@《文：A PHONE STORY GOING 0 FLAT 0 0 〖中〗汉 化 测 试 文 本 ： N ew game 〖中〗汉 化 测 试 文 本 ： Saves 〖中〗汉 化 测 试 文 本 ： Load save or re play a n… 〖中〗汉 化 测 试 文 本 ： Settings 〖中〗汉 化 测 试 文 本 ： DesktTnode 〖中〗汉 化 测 试 文 本 ： Language 〖中〗汉 化 测 试 文 本 ： Quit 〖中〕汉 化 测 试 文 本 ： Support on Patreon … 〖中〗汉 化 涮 试 文 本 ： Patreon 0`
- 再进设置（step-20，cjk=15）：`Going Flat 22：四 中 PHONE SETTINGS 汉 化 测 试 文 本 ： Language 0 English Tü rkqe Deutsch portu gu@s (Brasil) PYCCK14L4 Espaä01 〔中〗汉 化 测 试 文 本 ： Back 0 0 0`
- 最终主菜单（step-21，cjk=69）：同 step-19（markerHits 三项=true）。
- **en-US OCR 对照**：step-09 全英文；step-16/18/20 仅输出 `Going Flat 2229 PHONE SETTINGS Language English … Back`（en 引擎不识别汉字，没有标记字样）；step-19 仅输出 `… New game Saves Load a save or replay an••• Settings Deskmode Language Quit Support on Patreon …`。即中文标记只被 zh OCR 读出，与像素/语言引擎一致。

> 注：OCR 逐帧对 `汉化/测试文本` 偶尔出现形近错字（如“氵又化”“测 氩 攴 本”），但同帧全图/2x 放大及前后多帧（step-15~21 共 7 帧，cjk 15~70）均稳定出现完整的“汉化测试文本”或多处“汉化…测试文本”；原始 PNG 已保留供人工复核。

## 4. 误选 Español 根因与本轮“等稳定”方法

- **task-93 误选根因（已确证）**：Language 列表是带惯性平滑滚动的 ScrollContainer。`new-runcopy-zhselect` 在 t=84.56 点击(110,846) 时，t=82 抓到的只是滚动中间态（Español 当时 y=540、日本語 y=684，简体中文尚未入屏/在下方）；3 秒后列表已继续下滚约 240px，Español 行滑动到 y≈846 被命中，于是界面变西语 `¿Cómo quieres jugar?`。**是自动化时序问题，不是游戏或 GTBox 修复的 bug。**
- 本轮方法：OCR 到 `简体中文` 行后记录其中心 y；等待 ≥2.4 s 再 OCR，同一 y（±2px）且 `Back` 同时可见才点击；本轮 `cy=846.5` 连续 3.24 s 不变才点，准确命中简体中文。
- 本工具调试中的自身失误（均保留原始输出，非产品问题）：attempt1 误点年龄页标题行（不可点）空转；attempt2 分类器把主菜单误判为语言列表（`Support on Patreon` 含子串 `port`），未打开 Language；attempt3 已成功选中简体并取得 Language 页中文（独立复现 cjk=16~18），但回退时取“最靠下的 OCR 框”选中杂散数字框而误点到别的语言（界面转俄语）。attempt4 修正按钮/页面分类、只点含 `Back` 的 BOX 后完整通过。归档：`WORK\screenshots\goingflat-zh-verify-attempt1-title-click\`、`…-attempt2-state-misclassify\`、`…-attempt3-zh-marker-shown\`。

## 5. 产品结论与建议

- **不需要再改产品代码**：`InspectI18nRuntime` 的 `EnglishTableIneffective` 判定（`core/loc.gdc` 含 `res://i18n/%s.json`、`export_selftest.gdc` 含 `English=built-in`）+ 写目标语言表 `i18n/zh_CN.json` 的修复经真实点击简体中文验证有效；task-93 中“写在返回文案里的生效条件（游戏内 Settings → Language 选择简体中文后读取该表）”描述准确。
- 实测主菜单右列本身就有 `Language` 直接入口（与 Settings 同行），不一定先点 Settings；不需要改文案，若想更友好可补一句“Language 列表需向下滚到末尾的简体中文”（非必须，本轮未改）。
- 无需采用备选方案（改名目标表/跳过 i18n/标“纯文本不可用”）：`zh_CN.json` 现有命名与路径被 Loc 正确读取；除英文内置外，游戏内全部菜单文本可被测试标记替换显示。
- 本轮未改 `src\GTBox.Core\Engines\*`（写作用域内源码未动）。

## 6. 回归：最终新 Debug CLI（`d7e991d`）对安全文本样本

CLI：`src\GTBox.Cli\bin\Debug\net10.0\gtbox-cli.exe`（2026-12-21 20:48，含修复）；原样本只读，项目从 lead 的 `gtbox-compat-20261221\new-godot-triage` / `godot-visual` 隔离数据复制到 `WORK\data*\projects\`，run-copy 只写 `WORK\data*\godot-run\`，各自独立 `GTBOX_DATA_DIR`。

| 样本 | run-copy（新 Debug CLI） | 副本启动/关闭快速验证 | i18n 探测误判？ |
|---|---|---|---|
| **Sachiko**（Godot 4.7 纯文本） | **exit 0，7.9 s**：项目 1179 条已译 1179；写入 8 个 JSON 共 657 处（art_list 192、endings 4、gallery 33、game 10、horror 5、opening 3、stages 81、story 329）；跳过 7 个二进制资源 27 条（原有预期警告）；`已重打包 SachikoNoKoufukuron.exe，改了 8 个文本文件`；meta `ValuesChanged=657 FilesChanged=8 ChangedPaths=[SachikoNoKoufukuron.exe]`，`Copied` 含 Readme/guide/licenses。日志 `WORK\logs\sachiko-newdebug-run-copy.log` | observe：Popen 0.54 s；12 s 窗口 1360×795 `Engine` title=`【中】汉化测试文本：幸子の幸福論`；zh OCR 20 s 时 `。 [中] 汉 化 测 文 本 ： 幸 子 幸 福 論 … 設 定 終 了`（markerHits 汉化=true，cjk=24）；WM_CLOSE → **0.5 s 自然 exit 0**；stderr 空；stdout Godot 4.7 stable | **否**：未触发 `CompiledOnly` 拒绝/`EnglishTableIneffective` 重定向，按普通自定义 JSON 文本正常提取写入（657 处/8 文件，与修复前一致） |
| **Mobhent**（Godot 4.7.2，内嵌 477 MB） | **exit 0，18.7 s**：`项目 8849 条，已翻译 8693`，`已重打包 Mobhent.exe，改了 46 个文本文件`，`改了 46 个纯文本文件、7987 处译文`；副本 `Mobhent.exe` 477,664,920 B；meta `ValuesChanged=7987 FilesChanged=46`。日志 `WORK\logs\mobhent-newdebug-run-copy.log` | observe：Popen 1.74 s；18 s 窗口 1616×939 `Engine` title=`Mobhent`，OCR 为年龄门槛英文原文（`Mobhent English 18+ This game contains sexual content…`，门槛文案在 .gdc 属预期）；meanLuma≈111.44；WM_CLOSE → **1.0 s 自然 exit 0**；stderr 仅 `ERROR: Couldn't open directory at path "user://saves/"`（pristine 已有、非致命）；stdout Godot 4.7.2 Vulkan | **否**：未触发 i18n 误判；46 文件正常写回 |
| **BDCC**（Godot 3.6.2，外置 pck） | **exit 0，16.4 s**：`项目 46801 条，已翻译 210`，`res://DonationInfo.json：210 处`，`已重打包 BDCC.pck，改了 1 个文本文件`；副本 `BDCC.exe` 34,263,552 B + `BDCC.pck`；meta `ValuesChanged=210 FilesChanged=1 ChangedPaths=[BDCC.pck]`。日志 `WORK\logs\bdcc-newdebug-run-copy.log` | observe：**Popen 返回耗 30.43 s**；其后 34 s 观察窗内无可见窗口，被 harness 终止（`killedByHarness=true`）；stdout 已有 Godot 3.6.2 stable / OpenGL ES 3.0 NVIDIA 启动日志。**启动兼容性未证实（仅构建通过）**，本轮不扩时追查 | **否**：未触发 i18n 误判 |
| **Byte**（Godot 4.7.1 mono，旁置依赖） | **未用新 CLI 重建**（161.5 s 太慢；复用 lead 已修的 `round27-godot-byte-data\godot-run\25bc…\` 副本，非本轮新建） | observe：Popen 0.08 s；t=6 起窗口 1152×648 `Engine` title=`DesktopPets`（头两次 PrintWindow 全黑），t≈20 变 406×329 `EULA Menu`，zh OCR 读到 `EULA Menu Do you confirm you are 18+ and agree to the EULA located in the Licenses folder? See Guide and Controls in the Pause menu to learn how to play … [F1]…[ESC]`（cjk=8 为 OCR 噪声，无测试标记）；**无 “.NET assemblies not found” 错误框**；WM_CLOSE → **1.0 s 自然 exit 0**；stdout Godot 4.7.1 mono / OpenGL；stderr 有游戏自身 Mod/ResourceCache 加载异常堆栈（未阻止进入 EULA） | 不适用（未重建；旁置修复仍有效：DLL、data_DesktopPets_windows_x86_64、Mods、Wallpapers、Licenses 均在副本目录） |
| **selftest** | Debug `GTBox.exe --selftest`，`GTBOX_DATA_DIR=WORK\selftest-data`：日志 `selftest-20261221-222106.log` → **`结果：通过 1430 / 1430 ✔ 全部通过`**，清理本次新建 12 个项目文件；未新增/未改断言（任务基线 1430/1430） | — | 含既有权重 i18n 断言全部通过 |

原始观察摘要：`WORK\screenshots\{byte-verify,sachiko-verify,mobhent-verify,bdcc-verify}\observe-summary.json` 及各自 `shot-*.png/.ocr-*.txt`；日志 `WORK\logs\{byte,sachiko,mobhent,bdcc}-observe.*`、`WORK\logs\selftest-debug-*.log`。

## 7. 工具与证据文件

- `tools\compat-godot-i18n\drive_goingflat_lang.py`（新增）：GoingFlat 真实语言切换驱动。`PrintWindow` 自截 + `OcrRead.exe`（zh-Hans-CN/en-US，2x 裁剪放大）；按 OCR BOX 中心换算客户区坐标后 `PostMessage` 点击自启 PID 窗口；语言页等待简体中文行连续两次 OCR 坐标稳定才点击；支持系统滚轮；切换后自动 Back→主菜单→再进 Language→再 Back 并逐帧保存。用法示例：
  `python tools\compat-godot-i18n\drive_goingflat_lang.py --exe <隔离副本>\GoingFlat.exe --appdata <隔离APPDATA> --out <输出目录> --args "--windowed --resolution 1024x576" --timeout 150 --settle 2.4 --wheel-mode sys`
- 复用 `tools\compat-godot-i18n\observe_i18n.py`（大包副本隔离启动/截图/OCR/关窗；注意 `--args=--windowed` 需等号形式，空字符串参数 argparse 会报错）、`inspect_pck.py --read-entry`（回读 zh_CN/en 表）。
- 仓库证据目录 `docs\evidence\godot-i18n-goingflat-verify-2026-12-21\`：`step-09-main-before-language-en.*`（切换前英文主菜单）、`step-14-lang-menu-stable-before-zh.*`（稳定语言列表含简体中文）、`step-16-zh-first-seen-en-zoom.*`（首次中文设置页）、`step-18-zh-lang-page.*`、`step-19-zh-after-back.*`（中文主菜单）、`step-20-zh-settings-again.*`（再次进设置页）、`step-21-zh-main-final.*`（最终中文主菜单），每组含 PNG、zh/en OCR 原文、部分含 `zoom2x.png` 与 `zoom2x.ocr-zh-Hans-CN.txt`；`drive-summary-final.json` 为完整事件与 OCR 汇总。
- 隔离原始输出：`WORK\screenshots\goingflat-zh-verify\`（及 attempt1-3 归档）、`WORK\screenshots\{byte,sachiko,mobhent,bdcc}-verify\`、`WORK\logs\`、`WORK\data*\godot-run\`、`WORK\selftest-data\logs\selftest-20261221-222106.log`、`WORK\runcopy-read\{zh_CN,en}.json`。

## 8. 残余/未验

1. 只验证确定性测试标记（`【中】汉化测试文本：…`）可显示；**真实翻译质量、长译文中文断行/布局溢出/字体缺字未验**。
2. **BDCC** 3.6.2 启动窗在 34 s 观察窗内未出现（Popen 返回耗 30.4 s），仅构建通过，启动兼容性未证实；未判定是启动慢还是该副本/观察方式问题。
3. **Mobhent** `已译 8693` vs 实写 `7987` 的 706 条静默差仍在（本轮未改 `ApplyCore` 加告警）；与修复前一致。
4. **Byte** 用 lead 已修副本验证启动/关闭，未用新 Debug CLI 重建；未点 EULA 后进入游戏内正文，未验其 JSON 中文。
5. 完整成功路径只跑了一轮（attempt4）+ attempt3 独立取得 Language 页中文；未测其他入口（如 Settings→Language 二级路径中的“Settings”按钮是否不同）、未测桌面模式、未测切回其它语言。
6. 未直接启动 H 安装版 GUI；使用的是 lead 用新 Debug CLI 生成的 round28 隔离副本（其 zh_CN 21,357 标记已独立回读）。未 commit/push/改版本/联网/签名。
