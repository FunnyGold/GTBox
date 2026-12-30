<!--
README 重写草稿（供审阅，非正式 README）。
说明：本稿按“将来位于仓库根目录（README.md）”来写相对路径；审阅时请以仓库根目录解析链接/图片。
审阅备注位于文末，正式替换根 README 前请删除。
-->

# GTBox

**本地优先的 Windows 游戏文本翻译 / 汉化工作台。**

GTBox 由 [FunnyGold](https://github.com/FunnyGold) 开发，以 MITNC-1.0（MIT + NO CLAUDE，source-available，非 OSI 开源）许可发布。它把游戏文本提取成可编辑、可备份的翻译工程，翻译后写回游戏；对部分引擎，也可以不改写原始数据，直接在运行时显示中文。你可以使用自己的翻译 API Key 或本地模型，不需要 GTBox 账号。

[![License: MITNC-1.0](https://img.shields.io/badge/license-MITNC--1.0-orange.svg)](LICENSE)
[![Platform: Windows x64](https://img.shields.io/badge/platform-Windows%20x64-0078D4.svg)](#快速开始)
[![GitHub Releases](https://img.shields.io/badge/releases-GitHub-181717?logo=github)](https://github.com/FunnyGold/GTBox/releases/latest)

[下载最新 Release](https://github.com/FunnyGold/GTBox/releases/latest) · [使用说明](docs/使用说明.md) · [架构与实现](docs/架构与实现.md) · [自测报告](docs/自测报告.md) · [实测证据](docs/evidence)

> 最新版本、安装包与绿色版以 [GitHub Releases](https://github.com/FunnyGold/GTBox/releases/latest) 为准。

---

## 为什么用 GTBox

- **静态汉化，可回退**：提取 → 翻译 → 回写；写回前默认自动备份，可一键还原。适合文本能定位到文件里的游戏。
- **静态之外还有运行时路线**：MV/MZ、Twine、Electron、Ren'Py、Godot、Unity 等引擎各有不同的嵌入 / 附加 / 覆盖层方案；选错路线时界面会说明原因，不保证“所有游戏都能运行翻译”。
- **多引擎适配**：覆盖 RPG Maker 系列、Ren'Py、TyranoScript、Kirikiri、Twine、Electron、Godot、Unity（实验性）及通用文本兜底；每个引擎的能力见[支持矩阵](#引擎支持矩阵)。
- **不只是“点一下翻译”**：翻译引擎可选，支持术语表、译文缓存 / 翻译记忆、试翻、翻译队列、漏翻检查、批量校对、导出 / 导入。
- **一个窗口里的汉化工具箱**：游戏库、翻译中心、术语表、存档编辑与备份、作弊插件 / 脚本、Godot PCK、外部文件翻译、Unity 汉化包、字体修复、本机翻译服务等。
- **本地优先、可脚本化**：翻译工程、库和设置保存在本机；在线翻译时才会向对应服务发送文本；同时提供 35 个本地 CLI 子命令，方便批处理与自动化测试。

## 界面与工作流

| 游戏库 | 翻译中心 |
|---|---|
| ![GTBox 游戏库](tools/compat-ui/evidence/chona-r110/r110-library-banner.png) | ![GTBox 翻译中心](tools/compat-ui/evidence/chona-r110/r110-translate-center.png) |
| **运行方式对话框** | **嵌入宿主（Twine 样本）** |
| ![GTBox 运行方式对话框](tools/compat-ui/evidence/chona-r110/r110-dialog-after.png) | ![GTBox 嵌入宿主运行 Twine 样本](tools/compat-ui/evidence/chona-r109/embed-host.png) |

<sub>以上为仓库内本地真机验收截图，游戏样本仅用于演示界面；不同版本、窗口尺寸与样本下界面细节可能不同。</sub>

## 快速开始

**环境**：Windows 10（2004 / build 19041 及以上）或 Windows 11，x64。发布包是自包含的 win-x64 单文件程序，不需要另行安装 .NET；内置 WebView2 宿主（MV/MZ、Twine 等）需要系统具备 **Microsoft Edge WebView2 Runtime**（若缺失请从微软官方安装）。

1. **下载并启动**：从 [GitHub Releases](https://github.com/FunnyGold/GTBox/releases/latest) 下载最新版（安装版或绿色版 zip），启动 `GTBox.exe`。当前发布物未做代码签名，Windows SmartScreen 可能提示；请只从官方 Release 下载并核对校验值。
2. **添加游戏**：把 `Game.exe` 或整个游戏目录拖进窗口，或扫描文件夹；确认识别到的引擎。当前没有“官方兼容列表”，请以实际识别结果和实测为准。
3. **提取并翻译**：选中游戏 →「开始翻译」进入翻译中心 → 选择源语言、目标语言和翻译引擎 → 点「提取文本」→ 先「试翻一段」确认效果。使用 DeepSeek / OpenAI 等在线引擎前，到「设置 → 翻译引擎」填写 API Key 或接口地址。
4. **回写或运行**：导出 / 保存翻译工程留底 → 点「回写」（默认先自动备份）→ 进游戏检查，不满意就「还原最近备份」。若想先不写回原文件，回到游戏库点卡片上的「运行方式…」，选择当前引擎可用的运行时模式。

更详细的步骤、参数和常见问题见 [使用说明](docs/使用说明.md)。

## 运行方式：嵌入、附加与仅打开

游戏库卡片上的「运行方式…」会按当前引擎的实际能力列出模式；不可用的模式会置灰并显示原因。**运行时译文来自已翻译的工程或对应引擎的覆盖层，不会凭空翻译一切文本。**

| 方式 | 实际行为 | 适用与边界 |
|---|---|---|
| **嵌入模式** | 由 GTBox 的内置宿主 / 子窗口托管游戏，并在这条路线支持时应用运行时译文。 | 仅非 Electron 且宿主支持该引擎时可用；Electron 不支持嵌入 GTBox 窗口。部分引擎只是“嵌入窗口”，译文要事先写回（见矩阵）。 |
| **启动游戏后附加运行** | GTBox 启动一个独立的游戏窗口，分配本机 loopback 调试端口，通过 CDP 连接并注入运行时译文，同时显示始终置顶的 `[GT]` 工具栏。 | 当前主要开放给 Electron。游戏窗口独立于 GTBox；不是所有 Electron 游戏都能被稳定注入。 |
| **仅打开游戏（无注入）** | 普通启动游戏，不带调试 / 注入参数，不创建宿主、不显示工具栏，不注入译文。 | 想原样进游戏，或自己用其他工具处理时使用。若同一游戏已有 GTBox 注入宿主，会先断开该宿主 / 工具栏（**不结束**游戏进程）；原注入实例仍在运行时，可能出现旧实例与新普通实例并存，需要手动关闭旧窗口。 |
| **附加到已打开的游戏…** | 只接管已经运行的实例：带调试端口的 Electron 或满足条件的原生窗口；不重启、不结束游戏。 | 未检测到可附加实例时只提示，不会自动启动。普通双击 / Steam 启动的 Electron 通常未带调试端口，请改用「启动后附加运行」。部分引擎的附加只接管窗口，不会注入译文。 |

> **提醒**：需要由 GTBox 分配的调试端口、原生 Hook 或受支持的运行时环境的模式，不属于「仅打开」。具体某款游戏能否稳定使用，请以界面提示和实际测试为准。

此外，GTBox 还提供自研日区启动（只对 GTBox 启动的游戏进程使用自身 Hook，不修改系统区域）；原生目标已通过探针，托管目标仍属实验性。

## 翻译流程与引擎

### 静态流程

`添加到游戏库 → 提取文本 → 翻译 / 人工校对 → 导出或保存工程 → 回写（自动备份）→ 游戏内验证 → 必要时还原`

- 写回前默认自动备份；原文发生变化的条目会自动跳过，避免游戏更新后写出混合状态。
- RGSS（XP / VX / VX Ace）只替换字符串的内容和长度前缀，不改其它字节；解析不完整的文件会拒绝回写。
- JSON 写回尽量保留原有键顺序和缩进；只读文件属性会先处理。
- MV/MZ 可选用运行时覆盖路线：只生成 `GTBoxTranslations.json` 与只读插件，不改 `data` 下的原始数据。

### 翻译引擎

| 引擎 | 说明 |
|---|---|
| **OpenAI 兼容接口（推荐）** | 内置 DeepSeek 默认端点，也可改为 OpenAI、Ollama、LM Studio 等兼容 `/chat/completions` 的服务；通常需要按服务要求填写 API Key / 模型。适合整段、带上下文的翻译。 |
| **MyMemory** | 免费、免密钥，有每日额度；适合试翻与小体量文本，质量随语言对而异。 |
| **DeepL API** | 需要 API Key；欧洲语言表现较好，日译中不一定最佳。 |
| **LibreTranslate** | 可用公共服务或自建实例；自建时数据不出本机。 |
| **Google 翻译（免费接口）** | 免密钥，但网络可达性因地区而异。 |
| **本地回显（Echo）** | 不联网、只在原文前加前缀返回，用于离线验证提取 / 写回流程，不是真实翻译。 |

在线翻译会把待译文本发送到对应服务，请自行确认服务条款、隐私与费用。

### 翻译管理

- **上下文与批处理**：支持批量、并发、失败重试与断点续翻；上下文可选关闭、同一事件或整张地图（按引擎 / 数据结构支持情况）。
- **术语表**：本游戏 / 通用两级术语表，支持启停、锁定、编辑、批量操作、导入导出、冲突处理与替换旧译法；翻译前用占位符约束专名译法。
- **缓存与翻译记忆**：相同原文优先复用已有译文，减少重复请求与额度消耗。
- **翻译队列**：按游戏分组、可折叠，支持上下移、置顶置底、拖拽排序、重命名、停用 / 启用、删除和复制；任务与执行历史可持久化，支持翻译 / 回写任务以及队列结束后自动回写。
- **漏翻检查与试翻**：「漏翻检查」对比引擎扫描结果与当前工程，列出未提取、未翻译或解析失败的条目；「试翻一段」用于调校引擎 / 术语表，再决定是否全量翻译。
- **人工校对**：译文行可直接编辑并保存；支持查找 / 替换、重新翻译，以及按状态、语言、文件筛选。
- **译文交换**：导出 / 导入 `.gtbproj` 翻译工程、`.gtbpack` 资产包、`.gtboxpatch` 汉化补丁，以及 CSV、JSONL、分片 CSV、JSON；导出默认定位到当前游戏目录。

## 功能一览

| 模块 | 能做什么 |
|---|---|
| **游戏库** | 拖入 / 扫描添加游戏，自动识别引擎；封面、搜索、状态筛选、自定义标签与筛选、最近启动；选中后「开始翻译」或选择「运行方式…」。 |
| **翻译中心** | 提取文本、选择语言与引擎、试翻、批量翻译、队列、漏翻检查、进度与状态筛选、直接编辑译文、导入 / 导出、重新翻译。 |
| **术语表** | 本游戏 / 通用术语；编辑、批量启用 / 停用、锁定 / 解锁、删除、导入导出、冲突与替换旧译法、术语审计。 |
| **译文交换与备份** | `.gtbproj` / `.gtbpack` / `.gtboxpatch` / CSV / JSONL / JSON 导出导入；回写备份、项目备份历史与还原、便携还原包。 |
| **工具箱** | 外部文件翻译（CSV / TSV / JSON / JSONL / PO / TXT）；存档查看 / 编辑与备份；作弊插件或脚本；Godot PCK 工具；Unity 汉化包；原生内存（实验性）；译文清洗；MV/MZ 字体修复。 |
| **本机翻译服务** | 仅监听 `127.0.0.1` 的本地 HTTP 服务，提供 `/translate` 与 `/v1/chat/completions`，可接 XUnity.AutoTranslator 或其它本机工具。 |
| **命令行** | `gtbox-cli.exe` 可脚本化执行主流程、格式处理、运行时准备与维护任务。 |

> 存档 / 作弊 / 原生内存等功能会修改游戏数据或进程，请只在单机、离线、自己拥有的游戏上使用，并先做好备份。具体入口和实验程度以工具箱页面为准。

## 引擎支持矩阵

图例：**✅ 常规路线**；**◐ 有限 / 实验性 / 受版本或样本限制**；**— 不支持 / 不适用**。本表描述 GTBox 的适配器能力，不等于对任意单款游戏的保证。

| 引擎 | 静态提取 | 静态回写 | 运行时 / 覆盖层 |
|---|---|---|---|
| **RPG Maker MV / MZ** | ✅ 对白、选项、角色、道具、技能、系统用语等 | ✅ JSON 写回 | ✅ 嵌入 GTBox 内置 WebView2 宿主 + 运行时字典注入；也可选运行时覆盖插件 |
| **RPG Maker XP / VX / VX Ace** | ✅ 对白、选项、角色、道具、技能、系统用语等 | ✅ 字节级回写（仅改字符串及长度前缀） | ◐ 仅窗口嵌入；译文依赖启动前写回，无独立运行时文本注入 |
| **Ren'Py** | ✅ 对白 / 选项（散装 `.rpy`；`.rpyc` 只读扫描） | ✅ 散装 `.rpy` | ◐ 嵌入运行 + Ren'Py 官方 `translate None strings` 覆盖层（新增独立翻译脚本，不改原脚本）；`.rpyc` 的提取覆盖有限 |
| **TyranoBuilder / TyranoScript** | ✅ `data/scenario/*.ks` | ✅ `.ks` | ◐ 仅窗口嵌入；译文依赖先写回 |
| **Kirikiri 2 / Z** | ✅ 散装 `.ks` 与 `.xp3` 内 `.ks` | ◐ 散装 `.ks`；XP3 重打包（实验性，加密条目会跳过） | ◐ 仅窗口嵌入；译文依赖先写回 |
| **WOLF RPG Editor** | ◐ 只读（`Data.wolf` / `.dat`） | — | — |
| **Twine / SugarCube（单 HTML）** | ✅ passage 文案 + story JS 字符串（复杂动态脚本不完整） | ✅ 整份 HTML 重写 | ◐ 嵌入内置 WebView2 宿主 + 运行时替换；复杂动态文本可能漏译 |
| **Electron（`resources/app.asar`）** | ◐ `game/**/*.json` 与 JS 文案；动态模板覆盖不全 | ✅ ASAR 重打包（另有外挂 / 运行时路线） | ◐ 独立窗口 + CDP DOM 注入；不支持嵌入；仅支持「启动后附加运行」或「附加已打开」（需调试端口），覆盖边界见下 |
| **Godot（`.pck` / exe 内嵌 PCK）** | ✅ 支持 `.pck` / 内嵌 PCK；部分 `.scn/.res` 与文本资源受版本限制 | ◐ 文本条目重打包；`.scn/.res` 仅在不超长时原位替换 | ◐ 嵌入 + 覆盖包：版本 / 资源类型敏感；4.5+ 的 `.gdc/.scn/.res` 等二进制文本会被安全检查阻止，构建成功也不代表首屏已切换语言 |
| **Unity** | ◐ 实验性：只读字符串扫描，以 UI 文案 / 标签为主，正文常拿不到 | —（只读） | ◐ 实验性：通过可选的 BepInEx + XUnity.AutoTranslator 在运行时替换；GTBox 可导出词表并提供本地后端；IL2CPP 受限，自动安装默认关闭 |
| **BISHOP（BSScript）** | ◐ 读取 `bsx.dat` 字符串 | ◐ 仅允许等长或更短的回写 | ◐ 仅窗口嵌入；译文依赖先写回 |
| **RPG Maker 2000 / 2003、SRPG Studio** | — | — | — 未实现适配器；若能用外部工具导出 / 导回，可尝试「外部文件翻译」 |
| **通用文本 / 未识别引擎** | ◐ 有限兜底：只扫描疑似正文 / UI 的散装 JSON / CSV / TXT / KS，不是完整提取 | ◐ 只支持有限格式（如 JSON / TXT）；可能改写非正文或不生效 | — 无通用运行时注入 |

<sub>“仅窗口嵌入”表示 GTBox 可以接管 / 嵌入游戏窗口，但文本译文仍要靠事先写回或该引擎的覆盖层。Godot / Unity / Electron 的运行时路线请先阅读下文的边界说明。</sub>

## 命令行（CLI）

发布包内含 `gtbox-cli.exe`；也可以用 `GTBox.exe --cli <子命令>`。常用示例（PowerShell）：

```powershell
gtbox-cli info      --game "D:\Games\MyGame"
gtbox-cli extract   --game "D:\Games\MyGame"
gtbox-cli translate --game "D:\Games\MyGame" --provider openai --from ja --to zh-CN --limit 200
gtbox-cli apply     --game "D:\Games\MyGame"
gtbox-cli restore   --game "D:\Games\MyGame"
gtbox-cli export    --game "D:\Games\MyGame" --out .\译文.json
gtbox-cli import    --game "D:\Games\MyGame" --in .\译文.json
```

- `--provider` 可取 `openai`、`mymemory`、`deepl`、`libretranslate`、`google`、`echo`；接口地址、模型与 API Key 等可通过设置或 CLI 参数指定。
- 当前源码的 CLI 分发共注册 **35** 个子命令：

| 分类 | 子命令 |
|---|---|
| 主流程 | `extract` `audit` `translate` `apply` `restore` `export` `import` `info` |
| 格式与资源 | `rpa` `marshal` `font` `lz` `save` `scripts` `archive` `external` `pck` |
| 作弊、覆盖层与运行时 | `cheat` `godotoverlay` `renpyoverlay` `embedcalib` `overlay` `xunity` `xunity-serve` `inject` `native-memory` |
| 维护与库 | `update` `diag` `clean` `procscan` `backup` `project` `assess` `library` `serve` |

> `--cli help` 可查看大多数子命令的用法；`native-memory` 为较新的实验入口。`apply` 会实际修改游戏文件，默认自动备份；除非确认不需要回退，否则不要使用 `--no-backup`。

## 数据与隐私

### 文件放在哪里

- 翻译工程默认以游戏根目录的 `.gtbproj` 为唯一权威来源，文件名通常为 `<游戏显示名>.<目标语言>.gtbproj`；GTBox 只保存设置的路径 / 指纹。多个有效工程并存时会让你选择。
- 缓存、翻译记忆、项目历史备份与回写备份默认随游戏保存到 `<游戏目录>\.gtbox\`（其中回写备份在 `patch-backups\<gameId>`）。可在「设置 → 数据与备份」改为旧的应用数据目录，或关闭写入；改变位置后请到新位置查看 / 还原备份。
- 翻译工程包含游戏原文与译文，回写备份包含被修改文件的原件；如需分享工程或日志，请先确认其中不含不想公开的游戏内容、个人信息或密钥。

### 备份与还原

- **默认**每次写回前自动备份；「还原最近备份」、游戏库 / 工具页面或 `gtbox-cli restore` 可恢复。
- 回写备份、项目备份和便携还原包是不同层次的保护；导出 `.gtbproj` / 便携还原包便于换电脑或长期留档。
- 不要手动删除 `.gtbox\patch-backups`，不要在未留备份的情况下关闭备份或使用 `--no-backup`。若游戏目录本身已被外部工具 / 平台校验恢复或重装，GTBox 的备份也不在该目录之外自动存在。

### 运行时与反作弊提醒

- 嵌入宿主、CDP 调试端口、进程 Hook、BepInEx / XUnity 以及作弊修改器都可能被反作弊系统、游戏保护或杀毒软件判定为异常，造成拦截、误报、校验失败或账号处罚。**不要在竞技、联机或带反作弊的游戏 / 账号上使用注入、修改器或调试端口。**
- “仅打开游戏（无注入）”不添加调试 / 注入参数，适合只想原样运行的情况；静态写回仍可能触发文件完整性校验，请保留备份。
- 作弊 / 修改器功能仅面向单机自用；不要用于线上游戏或传播修改后的游戏。

### 网络与密钥

- 本地提取、编辑、写回、备份与 `.gtbproj` 读取不依赖 GTBox 账号或云服务；使用在线翻译、自动更新、下载可选第三方组件时才会联网。
- 本机翻译服务默认只绑定 `127.0.0.1`，并限制跨站来源，供本机工具使用；不要把端口转发到不可信网络。
- API Key 由你在本机配置，请勿把密钥、带密钥的设置文件或未脱敏日志提交到 Issue / PR。

## 已知限制与兼容性

GTBox **不是“所有游戏一键全译”**。当前已确认的边界包括：

- **没有官方兼容列表**：仓库不承诺某个引擎下的任意游戏都兼容；游戏版本、打包方式、加密、资源格式、系统环境和反作弊保护都会影响结果。已有实测样本与报告见 [docs/evidence](docs/evidence)。
- **Electron 动态 JS 模板仍未全量覆盖**：在 Sunmeadow Ranch 的只读审计中，68 个 `game/**/*.js` 内启发式发现约 **606 个散文样动态 `${...}` 模板**（589 个唯一，含少量确定性不高的候选），例如含嵌套表达式、三元、`.repeat()` 的对白 / 提示。目前提取器不会把这些复杂模板全部收进工程，未匹配的整句运行时仍可能保持英文（HUD / 装饰前缀的保守兜底已覆盖一部分，但不是通用模板方案）。详见 [R110 审计报告](docs/evidence/sunmeadow-residual-extract-inject-r110-2026-12-25.md)。
- **Canvas / WebGL 自绘文本不在 DOM 注入范围**：Electron 的运行时路线覆盖 DOM 文本与部分属性（`title`、`aria-label`、`placeholder`、`alt` 等）；Canvas / WebGL 直接绘制或 3D 渲染的文字、Shadow DOM / iframe 内文本、复杂逐字 / 多节点拆分文本、短于 4 字符的标签、部分属性与 `document.title` 可能仍为原文。DOM 注入只针对 Electron 路线，不代表所有引擎。
- **纯二进制 / 加密文本可能拿不到**：文本位于 exe、专有二进制、加密归档或自定义资源里，且没有对应密钥 / 格式适配时无法提取；Kirikiri 的加密 XP3 条目会跳过。通用文本兜底只处理散装文本，可能漏掉主要剧情或误收非正文。
- **Unity 限制**：静态路线只读且实验性，主要扫到 UI 文案 / 标签，IL2CPP 与剧情正文常提取不到；运行时依赖第三方 XUnity.AutoTranslator + BepInEx，属于可选安装，兼容性与字体（UGUI / TextMeshPro）受 XUnity 和游戏自身限制，不是 GTBox 自研注入的稳定承诺；IL2CPP 自动安装默认关闭。
- **Godot 运行时受限**：覆盖包对版本和资源格式敏感；4.5+ 的 `.gdc/.scn/.res` 等二进制资源重新打包后可能被引擎拒绝，GTBox 会用安全检查阻止并建议回写或仅处理纯文本条目；直接附加没有 `--main-pack` / 已准备覆盖包的游戏不会注入译文；覆盖包可能需要到游戏内切换目标语言才显示，构建成功不等于画面已翻译。
- **Ren'Py 与 WOLF 的边界**：Ren'Py 从 `.rpyc` 只能读出部分字符串，写回和官方覆盖层针对可读脚本；WOLF 只能只读提取，不能写回。RM2000/2003、SRPG Studio 未实现主流程适配，只能尝试外部文件流程。
- **MV/MZ 的 `note` 字段不默认提取**：这些字段可能是插件元数据，误翻会影响插件行为；仅在确认后开启。
- **机器翻译需要校对**：人名、语气、上下文依赖和格式保护仍可能出错；正式使用前建议用术语表、试翻与漏翻检查，并保留人工校对。
- **字体与显示**：中文字体缺失可能出现方块字；MV/MZ 可检查并替换字体，Unity 可通过 XUnity 配置字体，但 woff/woff2 等压缩字体无法离线判断字形覆盖，需在游戏中实测。
- **未签名构建**：本地验证过的发布物未做代码签名，SmartScreen 或杀毒软件可能提示；只从官方 Release 下载并核对校验值，或自行从源码构建。

## 开源与第三方声明

### GTBox 本身

- GTBox 源代码由 FunnyGold 以 **MIT + NO CLAUDE License (MITNC-1.0)** 发布，版权声明与完整条款见 [LICENSE](LICENSE)。MITNC-1.0 保留 MIT 式权利但排除 Anthropic, PBC 及其关联方/代理；仅覆盖 GTBox 项目代码。

### 随 GTBox 使用或引用的组件

| 组件 | 许可 / 性质 | 用途与说明 |
|---|---|---|
| .NET 10 Runtime / WPF | MIT | 运行时与桌面界面；发布包自包含 |
| System.Drawing.Common 10.0.0 | MIT | 图标 / 图像处理 |
| ZstdSharp.Port 0.9.1 | MIT | Zstandard 解压（Godot 等资源） |
| LLVM libunwind | Apache-2.0 WITH LLVM-exception | 静态链接进 `own-locale` 的 x64 / x86 Hook DLL（DLL 来自 GTBox 项目） |
| Microsoft Edge WebView2 SDK / Runtime | 微软专有组件（Microsoft 许可），**不是开源组件** | 内置网页宿主（MV/MZ、Twine 等）使用；[官方说明](https://learn.microsoft.com/microsoft-edge/webview2/)。`third_party/webview2` 中为 SDK 引用；WebView2 Runtime 由微软分发，Windows 11 通常已内置，缺失时请安装官方 Runtime |

### Unity 运行时汉化：可选安装的第三方组件

- Unity 路线可在用户主动选择安装时使用 **BepInEx**（Mono **5.4.23.2 为 MIT**；IL2CPP **6.0.0-be.793 为 LGPL-2.1-or-later**）与 **XUnity.AutoTranslator 5.6.1**（MIT）。二者**不随 GTBox 安装包/绿色版打包或再分发**；完整声明见 [`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md)。
- 执行 `xunity --install`（或界面中的安装入口）时，GTBox 会从各项目的官方发布渠道（GitHub Releases；IL2CPP 的 BepInEx 6 来自 `builds.bepinex.dev`）下载对应版本到**用户自己的游戏目录**，也可用 `--from` 指向本地已有的 BepInEx 目录进行离线安装。
- 安装会写入 `winhttp.dll`、`doorstop_config.ini`、`BepInEx\` 等文件，并写入 AutoTranslator 配置；这属于对游戏目录的修改，请先备份。卸载时请按对应工具的说明删除这些文件 / 目录。BepInEx 与 XUnity.AutoTranslator 的许可证以上游对应版本/提交的 `LICENSE` 原文为准（上游发布包未随附独立 LICENSE 文件）；IL2CPP 自动安装开关默认关闭。
- BepInEx / XUnity 为社区第三方项目，与 GTBox 作者无从属或背书关系；它们能否在具体游戏版本上工作取决于游戏自身。

### 其他说明

- 文中出现的引擎、平台与产品名称（RPG Maker、Ren'Py、TyranoScript、Kirikiri、Twine、Electron、Godot、Unity、BepInEx、XUnity.AutoTranslator、WebView2 等）为其各自所有者的商标或名称；GTBox 与这些厂商 / 项目无隶属、赞助或官方兼容背书关系。
- 翻译服务（DeepSeek、OpenAI、MyMemory、DeepL、LibreTranslate、Google 等）受各自服务条款与价格约束；是否联网、发送哪些文本、是否收费由你的配置决定。

## 构建、测试与参与

**环境要求**：Windows 10（2004 / build 19041 及以上）或 Windows 11，x64；构建需要 **.NET 10 SDK**。运行时如需使用内置 WebView2 宿主，请安装 Microsoft Edge WebView2 Runtime。

```powershell
# 构建
dotnet build GTBox.slnx

# 开发运行
dotnet run --project src\GTBox.App

# 发布（要求工作树干净；输出自包含 win-x64 单文件程序与 zip 到 dist\）
.\publish.ps1
```

**自测**（离线、不写注册表；报告与日志位置以命令输出为准）：

```powershell
src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe --selftest
src\GTBox.App\bin\Debug\net10.0-windows10.0.19041.0\GTBox.exe --uidump
```

仓库的 [tools/](tools) 下另有运行时注入的 Node VM 回归、兼容性测试与本地验收脚本；大量实测记录在 [docs/evidence](docs/evidence)，按引擎和版本归档，结论中会区分“已验证 / 未验证 / 受限”。本轮（重写草稿依据）的版本说明见 [release-notes-1.87.78.md](docs/release-notes-1.87.78.md)，运行方式设计见 [运行方式弹窗与路由记录](docs/evidence/run-mode-dialog-r109-2026-12-25.md)。

**参与方式**：欢迎通过 [GitHub Issues](https://github.com/FunnyGold/GTBox/issues) 反馈问题、通过 Pull Request 提交改进。提交问题时请尽量附上：游戏引擎与版本、打包方式、复现步骤、GTBox 日志（已脱敏）、是否使用运行时 / 注入 / 外部工具；**不要上传受版权保护的游戏原文或整包、API Key 或隐私数据**。涉及写回、备份、运行时注入或作弊功能的改动，请同时补充自测或实测证据，并在 PR 中说明未验证的边界。

## 许可

GTBox 源代码采用 **MIT + NO CLAUDE License (MITNC-1.0)**，详见 [LICENSE](LICENSE)。Copyright © 2026 FunnyGold。

请仅翻译你合法拥有的游戏；请勿传播盗版游戏或未经授权的译文。游戏文本、图片、音频、商标等权利归原作者 / 发行方所有。使用第三方组件、翻译服务与游戏修改功能时，请同时遵守其各自的许可与条款。

---

<!--
审阅备注（供 lead / 维护者；正式替换根 README 时整段删除）
- 草稿路径：docs/README-rewrite-draft-2026-12-25.md（UTF-8，未改根 README.md，未 commit / push）。
- 本稿所有仓库内相对路径按“位于仓库根目录的 README.md”解析；审阅时请从仓库根目录核对。若在 docs/ 下直接预览 GitHub Markdown，链接会多一层 docs/ 前缀，这是草稿位置导致的，不是目标 README 的链接错误。
- 版本策略：正文未硬编码发布版本号或最新发布日期；“最新版”统一指向 GitHub Releases。徽章使用静态 shields.io 徽章（许可 / 平台 / Releases 入口），没有 Star 数、用户数、下载量或发布日期。
- 已核实事实依据（摘要）：
  * 作者 / 许可：LICENSE（MIT，Copyright (c) 2026 FunnyGold）；仓库地址 https://github.com/FunnyGold/GTBox。
  * 构建 / 运行：GTBox.App.csproj（net10.0-windows10.0.19041.0、WPF、WebView2 SDK 引用）、publish.ps1（win-x64、self-contained、单文件、同时产出 gtbox-cli.exe）、app.manifest（Windows 10/11）；自测命令来自现有 README。
  * 引擎能力：IEngineAdapter.cs（MV/MZ、XP/VX/Ace、Ren'Py、Tyrano、Kirikiri、WOLF、Unity、Godot、Electron、Twine、BISHOP、SRPG、RM2K、generic）；README 与各适配器。
  * 运行时：RuntimeHostPlanner.cs、RunModeChoices.cs、run-mode-dialog-r109-2026-12-25.md（四路路由、Electron 禁用嵌入、附加已打开无候选不自动启动、先注入后仅打开的行为）；Godot R95 / R98、Unity XUnity 证据、Ren'Py 覆盖层文档。
  * 翻译引擎：Providers.cs（openai 兼容、mymemory、deepl、libretranslate、google、echo；OpenAI 默认 baseUrl 为 api.deepseek.com/v1、model 为 deepseek-chat）。
  * 工程与存储：release-notes-1.87.74.md / gtbproj-* / storage-relocation-r106（.gtbproj 为游戏根目录权威工程；缓存 / TM / 备份默认随游戏 `.gtbox`，可切回旧数据目录或 off）。
  * 第三方：release-notes-1.87.73.md（开源组件卡片：.NET、System.Drawing.Common、ZstdSharp.Port、LLVM libunwind、WebView2 为微软专有）；XUnityInstallCommand.cs（原注释笼统写 BepInEx LGPL-2.1 不准确；实际 Mono BepInEx 5.4.23.2=MIT，IL2CPP BepInEx 6.0.0-be.793=LGPL-2.1-or-later，XUnity 5.6.1=MIT；从 GitHub 官方 Release / builds.bepinex.dev 下载到用户游戏目录，不随 GTBox 分发；Mono 默认 BepInEx 5.4.23.2 + XUnity 5.6.1；IL2CPP 自动安装默认关）。
  * 限制：sunmeadow-residual-extract-inject-r110-2026-12-25.md（约 606 个散文样动态 `${...}` 模板、589 唯一，启发式；Canvas/WebGL 等边界）、godot-4.5-binary-injection-audit-r95、electron-attach-translation-r94、现有 README 的 WOLF / Kirikiri / Unity / RM2K 边界。
  * CLI：Cli.cs 的 switch 实际 35 个 case（含 native-memory）；现有帮助文本仍写“34 个”且分组表未列 native-memory，本稿按实际 switch 列全 35 个，未改代码或帮助文本。
  * 截图：tools/compat-ui/evidence/chona-r110/{r110-library-banner,r110-translate-center,r110-dialog-after}.png 与 chona-r109/embed-host.png，均已用 Test-Path 核实存在；截图为仓库已有真机验收图。
- 许可以及第三方声明已按 `docs/legal/third-party-notices.md` / `third-party-audit-2026-12-25.md` 更新：BepInEx 按 Mono 5 MIT、IL2CPP 6 LGPL-2.1-or-later 区分；旧 README 中笼统写“BepInEx LGPL-2.1”的说法不准确。正式采用时请同步更新根 README 并核对许可证原文链接。
- 发布前待补 / 待确认：
  * [ ] 确认声明“当前发布物未做代码签名”在公开发布时仍成立；若未来签名，请删去/改写“未签名构建”两处说明。
  * [ ] 确认 GitHub 仓库对公众可见，且 Releases / Issues 链接可访问；静态徽章不依赖外部数据接口，但浏览器需能加载 shields.io 图片。
  * [ ] 若后续补齐“动态 JS 模板占位符模式”或 Godot 4.5+ 二进制资源方案，请同步更新“已知限制”和引擎矩阵中对应行。
  * [ ] README 中“BISHOP（BSScript）”为从适配器源码核实的有限能力，未在现有 README 主表出现；如维护者认为尚未达到可宣传程度，可删除该行或在发布前实测后补充证据。
  * [ ] 若希望把草稿直接放到仓库根目录预览，请将全文复制替换根 README.md（不要在 docs/ 下用 `../` 预览版发布），之后按根目录路径再点检一次链接。
-->
