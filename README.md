# GTBox

**本地优先的 Windows 游戏文本翻译 / 汉化工作台。**

GTBox 由 [FunnyGold](https://github.com/FunnyGold) 开发，以 MIT 许可开源。它把游戏文本提取成可编辑、可备份的翻译工程，翻译后写回游戏；对部分引擎，也可以不改写原始数据，直接在运行时显示中文。你可以使用自己的翻译 API Key 或本地模型，不需要 GTBox 账号。

[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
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
| 作弊、覆盖层与运行时 | `cheat` `godotoverlay` `renpyoverlay` `embedcalib` `overlay` `xunity` `xunity-serve` `inject` `native-memory` `fontprobe` |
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
- **字体与显示**：中文字体缺失可能出现方块字。`fontprobe` 只读检查 TTF/OTF/TTC cmap（支持增补平面）并可推荐本机备用字体；MV/MZ 可检查并替换字体，Unity 安装器可自动部署 Noto/SourceHan 动态 TMP 回退（兼容版本生效、失败 fail-open）。Ren'Py 覆盖层会运行时从本机 Windows Fonts 可选复制 Noto/SimHei 主中文字体及 SimSun-ExtB、Segoe UI Emoji、Segoe UI Symbol 备用字体到游戏目录（不随安装包分发字体，卸载用 `renpyoverlay --remove` 自动清理）。woff/woff2、位图字体、加密字体无法离线判断字形覆盖，需在游戏中实测。
- **未签名构建**：本地验证过的发布物未做代码签名，SmartScreen 或杀毒软件可能提示；只从官方 Release 下载并核对校验值，或自行从源码构建。

## 开源与第三方声明

### GTBox 本身

- GTBox 源代码由 FunnyGold 以 **MIT License** 发布，版权声明见 [LICENSE](LICENSE)。MIT 许可仅覆盖 GTBox 项目代码，不覆盖被翻译游戏的文本、图片、音频、商标或第三方组件。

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

仓库的 [tools/](tools) 下另有运行时注入的 Node VM 回归、兼容性测试与本地验收脚本；大量实测记录在 [docs/evidence](docs/evidence)，按引擎和版本归档，结论中会区分“已验证 / 未验证 / 受限”。版本说明见 [release-notes-1.88.83.md](docs/release-notes-1.88.83.md)，运行方式设计见 [运行方式弹窗与路由记录](docs/evidence/run-mode-dialog-r109-2026-12-25.md)。

**参与方式**：欢迎通过 [GitHub Issues](https://github.com/FunnyGold/GTBox/issues) 反馈问题、通过 Pull Request 提交改进。提交问题时请尽量附上：游戏引擎与版本、打包方式、复现步骤、GTBox 日志（已脱敏）、是否使用运行时 / 注入 / 外部工具；**不要上传受版权保护的游戏原文或整包、API Key 或隐私数据**。涉及写回、备份、运行时注入或作弊功能的改动，请同时补充自测或实测证据，并在 PR 中说明未验证的边界。


## 字体缺字诊断与备用字体（1.88.x）

- **先诊断，不把所有方块都当字体缺失**：`fontprobe` 只读字体的 cmap，区分“字体没有该码位字形 / 文件读不出 / 实际渲染或排版问题”；不会改字体或游戏。
  ```powershell
  # 内置样本：常用/生僻汉字、标点、假名、符号、emoji、占位符
  GTBox.exe --cli fontprobe --font C:\Windows\Fonts\NotoSansCJK-Regular.otf --sample --find-fallbacks --json
  ```
  退出码：`0` 全部有字形；`2` 有缺失/无法判断；`1` 参数或字体读取失败。`--find-fallbacks` 仅扫描本机 Windows Fonts 给出候选建议（可能需多个字体组合），不代表已接入回退链，也不代表字体许可允许再分发。
- **Godot PCK 只读检查**：`GTBox.exe --cli pck --file <x.pck/内嵌exe> --list [--filter <子串>] [--all]` 可按路径不区分大小写过滤大型 PCK（默认最多显示 200 条，过滤命中数/截断会明示；不会改包）。例如 Going Flat（Godot 4.4.1，11663 条）经 `--filter font --all` 已查到自带 `NotoSansSC.fontdata`、`NotoColorEmoji.fontdata`、`NotoSansJP/NotoSans` 及 `fonts/.../OFL.txt`、`ui/theme/going_flat.tres.remap`；这为 `override.cfg [gui] theme/custom_font` 提供真实 CJK 字体候选，但字体覆盖是否生效仍需实机验证（目前尚未验证成功）。
- **OCR 输出编码**：`ocr`（`GTBox.exe --cli ocr`）默认控制台 UTF-8；`--json --out <文件>` 以 UTF-8 无 BOM 写结构化 JSON（title/lines[text,translated]/total/matched，中文不转义）。Windows OCR 中文可能带字间空格，CLI 已在匹配/`--click` 用 `OcrTextNormalizer` 归一化；识别质量仍受截图/字体影响（装饰字体可能误识）。
- **最终交接与完成度评估**：[docs/最终交接与完成度评估-2026-12-28.md](docs/最终交接与完成度评估-2026-12-28.md)（60轮结束状态：H1.88.25、门禁、各目标G0–G7完成度、已知缺口与恢复步骤）。
- **G3.3/G7 真实加密包 F8 面板实机验证（1.88.60/Round91，无代码变更）**：真实 `HeNTeRia Chronicles` 的 `Game.rgss3a`（RGSSAD v3）副本上，`RgssCheats` 安装后从标题 `Enter` 进入 New Game，推进 Shady Duck 开场对话（消息忙碌时 F8 被忽略）后按 F8 成功打开面板；OCR 读到全部 12 个中文项与状态三行（`GTBox 1.3.0`）；`Enter` 加金钱后状态栏 4x 英文 OCR 读到 `: 10000`；`无敌：开→关`、`穿墙：关→开` 经 OCR 确认；WM_CLOSE exit0、卸载从备份还原、原 `HeNTeRia` 目录 292 文件/哈希未变（临时副本已删）。未确认第二次 F8 重开/列表交互；无字体像素 A/B。
- **Round115 推送节点：已从 E 镜像推送 main 到 GitHub（1.88.72–1.88.78，30 提交）**：远端 main `a6400f84…` → **`0375ae3f…`**（`git push origin main`，exit 0；E `main`/`origin/main`/远端一致；G/E clean；未 Release/未签名）；Round115 推送记录文档等 2 个提交留本地/E，下次 Round125 推送时带上。记录见 `docs/evidence/round259-t3-push-round115-2026-12-30.md`；下次推送节点 Round125。
- **Round131 T4-C 产品化：`xunity --prepare` 单命令一键准备（事务安装+导出译文+健康检查）真机通过（1.88.83）**：新增 `XUnityInstallCommand.RunPrepare` + `XUnityCommand` `--prepare` 分发/帮助：`xunity --prepare --game <目录> [--from/--port/--tmp-cjk-font/--force…]` = ① 事务安装/配置（复用 `--install` 备份/失败自动回滚）→ ② `--export auto` 导出项目译文到 `BepInEx\Translation\zh\Text` → ③ 健康检查摘要；非 Unity 明确拒绝且不写盘；不启动游戏/后端。真机（`r275-t4c-unity-prepare`，Bastion 工作副本（复制 bastion-run），H 1.88.83，隔离 data/home）：单命令 **exit 0**：`备份：…_gtbox_backup\xunity-20261230-103714-246`；`BepInEx：从本地复制 4 项`；`XUnity：已按 --force 重新安装/复制`；`已导出 16 条译文 → …\GTBox.txt`（782B sha 17ed5785…）；健康检查 Mono/winhttp.dll/doorstop target=BepInEx\core\BepInEx.Preloader.dll 存在/BepInEx.dll 5.4.23.2/XUnity 3 插件/TMP 未部署/最近备份/`体检结果：基础组件齐全`/`一键准备完成…`。非 Unity（Going Flat/Godot）→ exit1 `“一键准备”仅支持 Unity 游戏（识别为 Godot/godot）…`，bepCreated=false/backupCreated=false（只读拒绝）。工作副本已删、原 bastion-run 未动、无残留。Debug **1784/1784**、H **1783/1783**、CLI PID42684/echo:h-r131/exit0/314ms；三游戏清单一致；H `1.88.83+0582b2e6…`；E dist **1.88.79–83**；未 push（下次 Round135）。证据 `docs/evidence/round275-t4c-unity-prepare-2026-12-30.md`、`docs/release-notes-1.88.83.md`。
- **Round130 T4-C 起步：Unity Mono 端到端链路真机通过（事务安装→导出16条译文→xunity-serve→启动 Bastion→XUnity 加载→主菜单中文 OCR→清理；1.88.82，无产品改动）**：Bastion 工作副本（复制 r127-unity\copies\bastion-run），H 1.88.82 CLI 隔离 data/home：`xunity --install --game work\game --force --from gtbox-compat-20261221\other\offline\xunity-bepinex5 --port 18791 --tmp-cjk-font none` exit0（备份 `_gtbox_backup\xunity-20261230-101952-123`）；`xunity --export auto` exit0（`已导出 16 条译文` 782B）；`xunity-serve --port 18791` 监听；启动 `Bastion.exe` PID48944（22.5s 出窗 UnityWndClass 1920×1080；28.5s 见 XUnity 初始化）；BepInEx LogOutput：`Loading [XUnity Auto Translator 5.6.1]`、`Loaded XUnity.AutoTranslator into Unity [2021.3.13f1] game`、`XUnity Resource Redirector 2.1.0`、`Chainloader startup complete`（TMP_Text.SetCharArray hook 警告非致命）；主菜单截图 OCR（zh-Hans-CN）：`新 游 戏 … 退 出 画 廊 高 分 榜 制 作 人 员 v6d`（中文命中 新游戏/退出/画廊/高分榜/制作人员）；后端日志 `命中 High Scores→高分榜 [3/3]`、`命中 Gallery→画廊 [3/3]`、`命中 Quit→退出 [3/3]`、未命中 3（背景故事行+v6d）；`_AutoGeneratedTranslations.txt` 生成；WM_CLOSE 关游戏 exit0、无残留；原 bastion-run 未动（315 文件/157,302,130B、无 _gtbox_backup）；工作副本已删除（evidence 保留截图/日志/译文副本）。边界：脚本编排 CLI 分步非产品单命令一键；安装下载哈希校验未做；TMP/IL2CPP 未验；单样本单次。证据 `docs/evidence/round274-t4c-unity-e2e-2026-12-30.md`；未 push（下次 Round135）。
- **Round129 T4-B：Unity XUnity 安装事务化（备份/失败自动回滚/`--rollback`/`--uninstall`/`--health`）+ Bastion 工作副本真机验证（1.88.82）**：新增 `XUnityTransaction`（备份到游戏文件夹内 `_gtbox_backup\xunity-<时间戳>\pre\`+manifest 哈希；回滚删除新增/恢复原文件并校验 sha256）；`xunity --install` 默认安装前备份（`--no-backup` 跳过），BepInEx/XUnity 失败与 TMP fallback 失败自动回滚；新增 `--rollback [--backup latest|<目录>]`/`--uninstall`/`--health`（只读体检 Mono/IL2CPP、Doorstop 代理与 target、BepInEx.dll 版本、XUnity 插件、TMP fallback、最近备份）。真机（Bastion 工作副本，H 1.88.82）：有历史安装状态 54 项受保护文件——`--health` exit0（基础组件齐全/Doorstop winhttp/目标存在/BepInEx 5.4.23.2/XUnity 插件/TMP 未部署）；`--install --force --from 离线源 --tmp-cjk-font none` exit0（备份 `_gtbox_backup\xunity-20261230-100638-998`；winhttp/BepInEx.dll/Plugin.BepInEx.dll 与离线源 sha 一致）；`--health` exit0 基础组件齐全；`--uninstall` exit0→回滚→54 文件哈希=基线；再安装+`--rollback` exit0→54 文件=基线；失败路径（无效 TMP 字体）exit2→`已自动回滚到安装前状态`→54 文件=基线；原 bastion-run 副本未动。干净状态：0→装后新增 53 文件→`--rollback`→0 same=True；失败自动回滚→0 same=True；`--health` 回滚后 exit3 报告缺组件。Debug **1784/1784**（+1 事务断言 PASS）、H **1783/1783**、CLI PID38324/echo:h-r129/exit0/2933ms；三游戏清单一致；H `1.88.82+5ff50f53…`；E dist **1.88.78–82**；未 push（下次 Round135）。踩坑：首跑审计脚本 stdin 令 HERE=cwd 误建 `E:\LinShi\AI\work`，已移结果并删除该目录。证据 `docs/evidence/round273-t4b-unity-tx-install-2026-12-30.md`、`docs/release-notes-1.88.83.md`。
- **Round128 T4-A 起步：Unity Mono 基线复现与审计更新 + 注入策略决定（Bastion 审计副本；1.88.81，无产品改动）**：H 1.88.81 CLI 只读 `xunity --check --game r127-unity\copies\bastion-run`（隔离 GTBOX_DATA_DIR）exit0：`BepInEx 注入框架：已装，Doorstop=winhttp.dll`、`XUnity.AutoTranslator：已装 XUnity.AutoTranslator.Plugin.BepInEx.dll`、`TMP中文字体fallback：未部署（可用 xunity --install 部署）`、`项目：20/226 条已译`；只读核对 doorstop target=`BepInEx\core\BepInEx.Preloader.dll`（Doorstop 4.3.0、BepInEx 5.4.23.2）、AutoTranslatorConfig Language=zh/FromLanguage=en/Custom Url=http://127.0.0.1:18791/。g21 后代码变化：`ec9e6dee`（1.87.89 CLI 路由修复）、`d35bac81`（1.87.95 TMP CJK fallback POC2 自动部署+`--tmp-cjk-font`+`--check`状态+17自测）；g21 缺口仍在（非真正一键/无事务哈希回滚卸载/IL2CPP 拒绝手动）。**注入策略决定**：沿用 BepInEx5+Doorstop+XUnity（已验证），自有注入器加载列后续评估。下一轮 T4-B 事务化一键安装。证据 `docs/evidence/round272-t4a-unity-baseline-audit-2026-12-30.md`；未 push（下次 Round135）。
- **Round127 T3-B/T3-C 补测：Caves 嵌入宿主 + 3 条菜单译文注入 + 翻译关/开 OCR + 修改器回归；T4 Unity Mono 规划（1.88.81，无产品改动）**：给 Caves 构造 3 条菜单术语测试译文（`Options→选项/New Game→新游戏/Continue→继续`，写隔离 data/projects 夹具，不写游戏目录）；`--cdpembedhosttest=0002976…`（Caves，H 1.88.81）：`[08:53:41] 已附加 CDP（端口49779 PID15484）`→`译文注入完成（词典 3 条）`→作弊面板 17168→已嵌入；初始宿主 OCR `… The Caves 新 沥 戏`（中文命中 新沥戏=新游戏 OCR 误识）→ 悬浮层“修改”页 `2×`→`游戏变速 ×2·已修改 1 项`（08:53:51）、`1×`→复位（08:53:55）→ 切“运行”页真点翻译关→`[08:54:03] 运行时翻译：关（恢复原文）`→OCR `… Continue Options Caves`（英文）→`08:54:09` 远端断开→自动重连（第1次，端口49779）→真点翻译开→`[08:54:13] 运行时翻译：开`→OCR `… 新 沥 戏`（中文）；关宿主 hostExit0、Game.exe 0 残留、GTBox 0；run4 内清单 4726 same=true。run2 脚本异常强杀使 Caves 自身 `debug.log` 33835→34387B(+552)，前段哈希一致已截回原长，内容比对 4726/4,435,445,399B contentSame=true（`manifest-compare-after-round127-restored.json`）。**T4 Unity Mono 规划**写入 `docs/计划-T4-UnityMono-2026-12-30.md` 与计划 §42（T4-A..F 8–14 轮：基线复现→事务化一键安装→端到端一键链路→运行时补漏闭环→TMP/UGUI/IL2CPP 边界→门禁/推送；注入策略暂沿用已验证 BepInEx5+Doorstop，自有注入器加载列 T4-A 评估）。证据 `docs/evidence/round271-t3b-caves-embed-translation-2026-12-30.md`；未 push（下次 Round135）。
- **Round126 T3-C 原型补测：CdpEmbedHostWindow 嵌入后宿主缩放/重排 + 修改器/翻译/重连/清理回归（1.88.81，无产品改动）**：`--cdpembedhosttest`（Kingdom，译文 3 条，隔离 data，不写 plugins.js）：初始宿主 [320,110,1600,970] OCR `新游戏` → `SetWindowPos` 缩小到 980×720（rect [320,110,1300,830]）后 OCR `新游戏 继续`（仍正常渲染）→ 恢复 [320,110,1600,970] 后 OCR `新游戏`；悬浮层“修改”页 `2×`→`游戏变速 ×2·已修改 1 项`（`08:37:06` 日志 CdpEmbedHostWindow.ExecuteModifierAsync→CDP Runtime.evaluate）、`1×`→复位（08:37:11）；翻译关→OCR 英文 `New Game Continue Options`；`08:37:18` 远端断开→自动重连（第 1 次，端口 52091）→`08:37:28 运行时翻译：开`→OCR `新游戏`；关宿主 hostExit0、Game.exe 0 残留、GTBox 0；Kingdom 清单 1753/1,144,631,692B same=true。排查：run1 审计脚本 `host['hwnd']` 笔误（host 为 int）→TypeError，finally 清理；修正后 run2 通过。证据 `docs/evidence/round270-t3c-cdp-embed-resize-2026-12-30.md`；未 push（下次 Round135）。
- **Round125 推送节点：已从 E 镜像推送 main 到 GitHub（15 提交；1.88.79–1.88.81 + Round115–124 文档）**：远端 main `0375ae3f…` → **`bb9d1ff78b4cbd5fc79c3412659dc4bfa699c2cf`**（`git push origin main` exit 0；E `main`/`origin/main`/远端一致；G/E clean；未 Release/未签名）。推送内容：1.88.79 CdpEmbedHostWindow 统一宿主原型、1.88.80 运行方式 LaunchAttachEmbed 接入 + RUNMODE 完整 GUI 链路真机通过、1.88.81 嵌入失败回退（诊断 FORCE_FAIL）+ 暖轮回归、Caves 第二样本回归、T3-B 翻译全链路、按钮覆盖 13/13 等。记录见 `docs/evidence/round269-t3-push-round125-2026-12-30.md`；下次推送节点 **Round135**。
- **Round124 T3-C 两样本回归：Going To The Caves NTR 在统一嵌入宿主 CdpEmbedHostWindow 通过（1.88.81，无产品改动）**：`--cdpembedhosttest=0002976aff99d08fb5cb6c477c1bca56`（Caves，隔离 data，无项目，不写 plugins.js）：宿主窗口 `GTBox · Going To The Caves NTR（CDP+嵌入）` hwnd4130868 [320,110,1600,970]；`[08:23:17] 已附加 CDP（端口52358 PID23796）`→`[08:23:20] 作弊面板已注入（17168字符）`→`找到游戏主窗口 hwnd=0x271634`→`已嵌入游戏窗口`；宿主 OCR `… Going in the caves NTR … Continue Options`（英文命中 new/continue/options）；悬浮层“修改”页 UIA 初始 `Takahiro Lv.1·EXP 0/MAX 99·游戏变速×1·非战斗·已修改0项`→真点 `2×`→`游戏变速 ×2·已修改 1 项`+日志 `[08:23:30] MZ CDP 悬浮层修改器：…CdpEmbedHostWindow.ExecuteModifierAsync→CDP Runtime.evaluate…`→`1×`→复位（08:23:35）；宿主“运行”页显示 `运行时翻译：无可用译文`；关宿主 hostExit0、Game.exe 0 残留、GTBox0（killGame:true 生效）；Caves 清单 4726/4,435,445,399B same=true（含哈希子集）。证据 `docs/evidence/round268-t3c-cdp-embed-caves-2026-12-30.md`；产品保持 1.88.81；未 push（**下一轮 Round125 推送节点**）。
- **Round123 T3-C 原型完善：CdpEmbedHostWindow 嵌入失败回退（诊断故障注入）+ H 1.88.81 正常暖轮回归（1.88.81）**：`CdpEmbedHostWindow` 嵌入失败（含 `GTBOX_CDPEMBED_FORCE_FAIL=1` 强制失败）→ 记日志/状态并约 1.6s 后自动关闭宿主，`StopAsync(killGame:false)` **只断开 CDP、游戏继续作为独立窗口运行**；正常路径仍 `killGame:true` 关闭宿主=结束本次游戏。真机 A 回退（run1，FORCE_FAIL=1）：`08:09:24 嵌入失败（游戏仍在独立窗口）：诊断强制嵌入失败（…）`→`回退为独立窗口：关闭宿主但不结束游戏；断开 CDP 后游戏继续运行`→`08:09:26 回退：已断开 CDP，游戏继续运行（未结束本次启动的游戏进程）`；hostExit0、宿主消失、GTBox 0、**Game.exe 10 进程存活**（审计收尾清理后 0 残留）、清单 same=true。真机 B 正常暖轮（warm2）：嵌入成功；宿主 OCR 初始 `新游戏/继续`；`2×`→`游戏变速 ×2·已修改 1 项`（08:14:54 日志）、`1×`→复位（08:14:59）；翻译关（08:15:06）→OCR 英文；`08:15:12` 远端断开→自动重连（第 1 次，端口 57889）→`08:15:16 运行时翻译：开`→OCR 中文；hostExit0、Game.exe 0 残留、清单 1753/1,144,631,692B same=true。Debug 1783/1783、H 1782/1782、CLI PID22832/echo:h-r123/exit0/324ms；H `1.88.81+998f0d01…`；E dist 1.88.77–81；未 push（下次 Round125）。
- **Round122 T3-C 收尾验证：RUNMODE 完整 GUI 链路真机通过（1.88.80，无产品改动）**：主界面 `GTBox — 游戏翻译工作台`（hwnd4396142）UIA 点 `RunModeButton`“运行”(733,651)→弹窗 `运行 · Kingdom of Collars` 列出 5 项：嵌入模式 / 启动游戏后附加运行 / **启动游戏后注入并嵌入（MZ 实验）enabled=True** / 仅打开游戏（无注入）/ 附加到已打开（False）；点 `RunModeLaunchAttachEmbedButton` + `RunModeConfirmButton`→宿主窗口 `GTBox · Kingdom of Collars（CDP+嵌入）`（hwnd4068466）→`[07:47:53] 已附加 CDP（端口53580 PID17048）`→`[07:47:56] 作弊面板已注入（17168字符）`→`找到主窗口 hwnd=0x35151A`→`已嵌入游戏窗口`；宿主 OCR 英文 `New Game Continue Options`（主壳按游戏根 `.gtbproj` 解析项目，本隔离 data 无项目→无译文，Round120/121 已在 harness 验证译文嵌入+OCR）；悬浮层“修改”页 UIA 初始 `Yuuki Lv.1·EXP 0/MAX 99·游戏变速×1·非战斗·已修改0项`→真点 `2×`→`游戏变速 ×2·已修改 1 项`+日志 `[07:48:06] MZ CDP 悬浮层修改器：…CdpEmbedHostWindow.ExecuteModifierAsync→CDP Runtime.evaluate…`→`1×`→复位；关宿主 +3s Game.exe=0、宿主消失、主壳仍存活；关主壳 exit0、0 残留；主壳自写 `.gtbox/cache/translation-cache.json` 为测试产物已删除还原→Kingdom 全量sha256 1753/1,144,631,692B same=true。未 push（下次 Round125）。
- **Round121 T3-C 产品化：运行方式新增“启动游戏后注入并嵌入（MZ 实验）”（1.88.80）**：`GameRunMode.LaunchAttachEmbed` + `RunModeChoices.Build`（仅 MZ 原 exe 启用；MV/Electron/其它引擎禁用并给出原因）+ `RunModeDialog` 第 3 个单选项（`RunModeLaunchAttachEmbedButton`）+ `MainViewModel.LaunchAndAttachEmbedAsync`（打开 `CdpEmbedHostWindow`）+ ShellWindow 分发 + SelfTest 断言（MZ 启用/其它禁用有原因）；版本 1.88.80。H 1.88.80 暖轮 `--cdpembedhosttest` 同宿主回归通过：`07:32:18` 启动→`07:32:19` CDP 附加（端口51343 PID39144）→译文注入→`07:32:23` 作弊面板 17168 字符→主窗口 hwnd=0x1A1526→已嵌入；宿主 OCR 初始 `新 游 戏`；悬浮层“修改”页 `2×`→`游戏变速 ×2·已修改 1 项`+日志（CdpEmbedHostWindow.ExecuteModifierAsync→CDP Runtime.evaluate）、`1×`→复位；点翻译关→OCR `New Game Continue Options`→`07:32:49` 远端断开→`07:32:50` 重连（第1次）→再开→OCR `新 游 戏`；关宿主 exit0、Game.exe 0 残留（killGame:true）；清单 1753/1,144,631,692B same=true。Debug 1783/1783（首跑1782/1783为进度单调偶发失败，重跑通过）、H 1782/1782、CLI PID11552/echo:h-r121/exit0/396ms；E dist 1.88.76–80；未 push（下次 Round125）。
- **Round120 T3-C 原型：CdpEmbedHostWindow——“MZ CDP 注入 + 原 exe 窗口嵌入”统一宿主真机通过（1.88.79）**：新增 `CdpEmbedHostWindow`（`ElectronRuntimeSession.StartAsync` 带调试端口启动→`InjectAsync` 译文 3 条/`InjectCheatAsync` 17168 字符→`NativeEmbedSession.AttachExistingAsync(pid,hwnd)`→`Embed(宿主)`→悬浮层 `ConstructiveHostOverlayWindow(this, HostArea)`；`--cdpembedhosttest` 测试入口；关闭宿主 `StopAsync(killGame:true)`）。真机（Kingdom of Collars，H 1.88.79）：日志 `已附加 CDP（端口49773 PID26108）`→`译文注入完成（词典3条）`→`作弊面板已注入`→`找到游戏主窗口 hwnd=0x17154E`→`已嵌入游戏窗口`；宿主 OCR 初始 `新 游 戏`；悬浮层“修改”页状态 `Yuuki Lv.1·EXP 0/MAX 99·游戏变速×1·非战斗·已修改0项`→真点 `2×`→`游戏变速 ×2·已修改 1 项`+日志 `[06:50:34] MZ CDP 悬浮层修改器：… speed:2 → 已执行（…CdpEmbedHostWindow.ExecuteModifierAsync→CDP Runtime.evaluate…）`→`1×`→复位；切“运行”页真点 `运行时翻译：开（点击关闭）`→`[06:50:46] 运行时翻译：关（恢复原文）`→宿主 OCR `New Game Continue Options`→`06:50:51` 远端断开 `CDP 已自动重连（第1次）`→真点 `运行时翻译：关（点击开启）`→`[06:50:56] 运行时翻译：开`→宿主 OCR `新 游 戏`；关宿主 `hostExit=0`、Game.exe 0 残留（killGame:true 生效）；Kingdom 清单 1753/1,144,631,692B same=true；三游戏清单一致；Debug 1783/1783、H 1782/1782、CLI PID23484/echo:h-r120/exit0/378ms；H `1.88.79+5f1d3d3c…`；E dist 1.88.75–79；未 push（下次 Round125）。
- **Round119 T3-C 继续：CDP 注入会话 + 外部 SetParent 嵌入 MZ 原窗口兼容性实验（Kingdom of Collars；1.88.78，无产品改动）**：`--cdphosttest` 运行中由独立 WinForms 宿主（hwnd 0x271624，客户区 884×661）对外部 `SetParent` 嵌入游戏窗口（原样式 0x16cf0000→0x56000000，`GetParent(game)=0x271624==host`）：嵌入前状态 `Yuuki Lv.1·EXP 0/MAX 99·×1·已修改0项`；宿主截图 `embed-host.png`（mean79.9/std102.56/2301色）OCR 见游戏标题内容；**嵌入后真点悬浮层 `2×`→`游戏变速 ×2·已修改1项`+日志 `06:22:32 speed:2 → 已执行`、`1×`→复位**（CDP 在 reparent 后仍可用）；解除嵌入 `GetParent=0`、rect [544,208,1376,871]、样式恢复 0x16cf0000。**设计澄清**：悬浮层 WM_CLOSE 走 `OnOverlayClosed→StopAsync(killGame:false)`（关工具栏=断开 CDP、游戏按设计继续运行），审计 finally 清理本次 Game.exe 后 0 残留；清单 1753/1,144,631,692B same=true。边界：嵌入由审计外部执行，非产品功能；未测输入/缩放/Alt+Enter/失败回退/多轮。证据 `docs/evidence/round263-t3c-g41-cdp-embed-harness-2026-12-30.md`；未 push（下次 Round125）。
- **Round118 T3-C 起步：G4.1 注入+嵌入一体化只读审计 + MZ 原窗口原生嵌入可行性实验（Kingdom of Collars；1.88.78，无产品改动）**：盘点 `NativeEmbedSession`（OwnedJob CREATE_SUSPENDED PID=9064 → 6 个同根 Game.exe 子进程归属；`SetParent`+WS_CHILD+重排）、`NativeHostWindow`（`--embedhosttest` 传统引擎无 CDP）、`ElectronHostController`（CDP 注入翻译/作弊但独立窗口）、`RuntimeHostWindow`（WebView2 重托管非原窗口）；`--embedhosttest=<Kingdom>` 实验：`嵌入=True gameHwnd=0x13150A hostHwnd=0x14161E`、`已嵌入游戏窗口`、`父窗口=0x14161E`、`自动重排完成：发了4次尺寸变化`；宿主截图 `run1\embed-shot`（PNG 1280×860，无扩展名）OCR `Kingdom of Collars … New Game Continue Options` 证明**嵌入后真实渲染**；25s 后自动退出，无残留，清单 1753 same=true。**边界**：该路径未带 CDP/未注入翻译/作弊；G4.1 需把 CDP 注入与嵌入合并为同一会话（下轮最小原型）。证据 `docs/evidence/round262-t3c-g41-mz-embed-2026-12-30.md`；未 push（下次 Round125）。
- **Round117 T3-B：MZ 原窗口 CDP 翻译全链路（Kingdom of Collars，3 条菜单译文；1.88.78，无产品改动）**：历史译文项目（Options→选项/New Game→新游戏/Continue→继续）仅复制到隔离 `data/projects/<gameId>.project.json`，不写游戏目录；注入后游戏标题 OCR `新 游 戏 继 续`（中文命中 新游戏/继续）→ 悬浮层“运行”页真实点击 `运行时翻译：开（点击关闭）` → UIA 变 `运行时翻译：关（点击开启）`、标题 OCR `New 6ame Continue Options`（英文恢复）→ 再点击 `运行时翻译：关（点击开启）` → UIA 变回开、标题 OCR `新 游 戏 继 续`（中文恢复）→ 点击 `运行时统计` → toast `运行时统计：hits=2 · misses=4581 · 漏译 0 次 · 样本 0 条`；`06:04:52` 一次远端断开→`CDP 已自动重连（第1次）`（端口50919）；exit0 无残留；Kingdom 清单 1753/1,144,631,692B same=true。证据 `docs/evidence/round261-t3-mz-cdp-translation-2026-12-30.md`；H `1.88.78+c973c0fe…`；未 push（下次 Round125）。
- **Round116 T3-A 补漏：Kingdom of Collars 悬浮层“修改”页其余按钮全量覆盖 + 长序列跨两次 CDP 自动重连通过（1.88.78，无产品改动）**：补测 `全开`（`已开启 2 个作弊开关`、状态 `已修改 2 项`，Kingdom 作弊面板实际可用 2 项）、`+ 新建`（预设已保存）、`全部关闭`（`已修改 0 项`）、`我的日常★`（`已套用预设`、`已修改 2 项`）、再次 `全部关闭`、`战斗失败`（非战斗→明确失败 `当前不在战斗中`）、`切换全部独立开关`（无独立开关数据→明确失败）、`游戏变速 0.5×`→`×0.5·已修改1项`、`4×`→`×4`、`1×`→`×1·已修改0项`、`经验 +1000`→`Yuuki Lv.5·EXP 1,000·已修改1项`、`一键满级`→`Yuuki Lv.99·EXP 2,547,133·已修改1项`、`全部恢复默认`→`Yuuki Lv.1·EXP 0·×1·已修改0项`；13/13 步 ok=True；期间 `05:46:32`、`05:47:02` 两次远端断开均 `CDP 已自动重连（第1/2次）`（端口52683）后继续成功；exit0 无残留；Kingdom 清单 1753/1,144,631,692B same=true。证据 `docs/evidence/round260-t3-mz-button-coverage-2026-12-30.md`；H `1.88.78+c973c0fe…`；G/E clean；未 push（下次 Round125）。
- **T3-A 闭环：MV/MZ 原窗口 CDP 断线自动重连 + Kingdom of Collars（冷/暖两轮）+ Going To The Caves NTR 悬浮层“修改”页真机通过（1.88.78/Round114，注入主线）**：`CdpClient.IsOpen` + `ElectronRuntimeSession` 传输失败识别/重取 `/json/list`（沿用启动页面校验、优先原 target）/重建 WS/重试原操作一次；EvaluateRaw/EvaluateString/Stats/Toggle/Screenshot/Inject/InjectCheat 全走重连助手；正常取消不再误报 WARN。真机 H 1.88.78：Kingdom 冷轮 `05:13:21` 注入→`2×`→×2/已修改1、`1×`→×1/0、`经验+1000`→`Yuuki Lv.5·EXP 1,000·已修改1`、`金币+满血`→日志已执行；`05:13:47` 远端 `WebSocketException: The remote party closed…` → `CDP 已自动重连（第 1 次）`（端口57512）→ `全部恢复默认`→回读 `Yuuki Lv.1·EXP 0·MAX 99·游戏变速×1·已修改0项` → `一键满级`→回读 `Yuuki Lv.99·EXP 2,547,133·MAX 99·已修改1项`；暖轮同流程重连端口50231再次通过；Caves 样本 `Takahiro` 同流程通过（重连端口57777；清单 4726/4,435,445,399B same=true）。Kingdom 两轮清单 1753/1,144,631,692B same=true；exit0 无残留。Debug **1783/1783**、H **1782/1782**、CLI PID20592/echo:h-r114/exit0/299ms；H `1.88.78+c973c0fe…`；E dist **1.88.74–78** 五版；未 push（下次 **Round115 推送节点**）。
- **T3-A 启动：MZ 原 exe CDP 注入路径接入悬浮层“修改”页快速修改器 + Kingdom of Collars 真机验收 + CDP 远端断开缺陷定位（1.88.77/Round113，注入主线）**：`ElectronHostController` 接入 `modifierExecute/modifierState`（此前仅 RGSS 接）；`ElectronRuntimeSession.EvaluateStringAsync`（CDP Runtime.evaluate）+ `MvMzModifier` 脚本/状态回读 + 落盘日志；新增 `--cdphosttest=<gameId>`；`CdpClient` 接收循环记录断开原因。真机（Kingdom of Collars，MZ/NW.js 0.48.4，`--cdphosttest`→产品 ElectronHostController，非脚本安装）：`MZ CDP 作弊面板：已注入 17168 字符`；悬浮层“修改”页 UIA 初始 `Yuuki Lv.1 · EXP 0 / MAX 99 · 游戏变速 ×1 · 非战斗 · 已修改 0 项`；真点 `2×`→`游戏变速 ×2·已修改1项`、`1×`→`×1·已修改0项`、`经验 +1000`→`Yuuki Lv.5·EXP 1,000·已修改1项`、`金币 + 满血`→日志 `已执行（金币 +10000·全员满血）`（run5 另见 `一键满级→已执行（已一键满级：Lv.99）`）；每条落盘 `MZ CDP 悬浮层修改器：…已执行（悬浮层按钮→ElectronHostController.ExecuteModifierAsync→CDP Runtime.evaluate；未写脚本/游戏文件）`。**发现既有缺陷**：MV/MZ 原窗口 CDP 会话约 28–45 秒后远端异常断开（纯静置复现；`CDP 接收循环异常：WebSocketException：The remote party closed the WebSocket connection without completing the close handshake.`），之后状态回读/按钮报 `Aborted`，`全部恢复默认`/满级后状态回读未完成 → T3-A 部分通过，Round114 优先修复（重连/根因）。三游戏与 Kingdom 清单一致（Kingdom 1753/1,144,631,692B same=true）；Debug **1783/1783**、H **1782/1782**、CLI PID14100/echo:h-r113/exit0/309ms；H `1.88.77+fce4b0ec…`；E dist 1.88.73–77 五版；未 push（下次 Round115）。
- **T2 收尾回归（rux RGSS300 + HeNTeRia 在 1.88.76 HMAC 认证探针下）+ T3（MZ CDP + G4.1）规划（1.88.76/Round112，注入主线）**：rux（`GTBoxRgssProbe32-833FCD383330.dll`，无脚本安装、真实按键进地图 #3、未用夹具）：`探针已附加（…HMAC-SHA256 会话 6d802900c05365a2）`→`注入桥已加载`；外部旧 `GTBoxRgssRun`→**-2013**（认证后禁用）；悬浮层“修改”页 UIA 状态（宿主经认证 Eval 回读）`金币 0…`→点 `金钱 +10000`→`金币 10,000`→点 `无敌`→`无敌 开·已修改1项`→点 `穿墙`→`穿墙 开·已修改2项`→`全部恢复默认`→复位（金币保留10000）4 步全部 ok；4 条落盘日志；exit0 无残留。HeNTeRia 回归：`HMAC-SHA256 会话 edabd945ba266a92`，`注入桥已加载` 77.2s，标题画面 8 按钮全部 disabled+“等待进入游戏…”，exit0。T3 规划写入计划 §27（T3-A MZ 原 exe CDP 作弊新口径验收 → T3-B CDP 翻译全链路 → T3-C G4.1 注入+嵌入一体化 → T3-D MV 旧 NW → T3-E 门禁/推送）；三游戏清单 Run 后复核一致；产品保持 1.88.76，H `1.88.76+2ef6675d…`，E dist 1.88.72–76。
- **T2 RGSS 探针 HMAC-SHA256 认证会话 + 旧入口禁用 + 真机复跑（1.88.76/Round111，注入主线）**：探针新增 `GTBoxRgssAuthInit(key)`（单参数、一次性锁定会话）与 `GTBoxRgssRunAuth(req)`（HMAC-SHA256 校验脚本后才执行；CryptoAPI）；认证后旧 `GTBoxRgssRun`→-2013、`GTBoxAgentProcess` 禁用；宿主 `RgssInjectionClient` 随机会话密钥+HMACSHA256+sessionId 日志，认证初始化失败拒绝回退旧入口。真机（sayoko，H 1.88.76，inject=1）：`探针已附加（…HMAC-SHA256 会话 a098f2f280b2dd1f）`；负向测试 `legacy_run=-2013 / reinit=-2010 / wrong_mac=-2012`；悬浮层“修改”页经认证 Eval 回读初始 `金币 0…` → 真点 `金钱 +10000`→金币 10,000、`无敌`→无敌 开/已修改1项、`全部恢复默认`→复位（金币保留）；exit0 无残留、清单一致。看门狗故障注入在新探针复跑通过（会话 46021fafe9c68275→5 秒后中止/回滚，无 live-map）。Debug **1783/1783**、H **1782/1782**；H `1.88.76+2ef6675d…`；E dist 保留 1.88.72–76 五版。
- **T2 rux 场景内悬浮层修改器真机通过 + 注入后看门狗故障注入验证 + T2 收尾评估（1.88.75/Round110，注入主线）**：rux 真实 UP+ENTER 进新游戏（等待全屏切换后宿主恢复 320,110,1600,970；未用 fallback 夹具）→ `注入桥已加载` + `live-map 地图#3「冒険者ギルド」25×20` → 悬浮层“修改”页 UIA 真实点击：`金钱 +10000`→gold **0→10000**、`无敌`→god **false→true**、`穿墙`→wall **false→true**（状态“已修改 2 项”）、`全部恢复默认`→god/wall 复位（gold 保留 10000）；4 条“悬浮层修改器…RGSSEval=0；未写脚本”日志。新增 `GTBOX_RGSS_WATCHDOG_FORCE_DARK=1` 故障注入：sayoko 探针附加后强制近黑 5 秒→真实走看门狗分支日志“注入后画面连续近黑（luma=0.0, streak=5）中止 Ruby 执行并回滚注入客户端”，无 `注入桥已加载`、无 live-map、清单一致、无残留。T2 收尾评估：RGSS 尚未接 G1/HMAC（建议探针 `GTBoxRgssAuthInit/GTBoxRgssRunAuth` HMAC-SHA256，1–2 轮）；无热卸载（探针生命周期=游戏进程；看门狗回滚=停 Eval+释放句柄）；看门狗真实黑屏未复现。三游戏清单一致；Debug **1783/1783**、H **1782/1782**；H `1.88.75+be79a287…`；E dist 保留 1.88.71–75 五版。
- **T2 悬浮层 RGSS 修改器全按钮真机验收 + inGame 就绪判定 + rux/HeNTeRia 回归（1.88.74/Round109，注入主线）**：`RgssModifier` 状态增加 `inGame`（`$game_map.map_id>0`；VX Ace 启动时 `$game_party/$game_map/$game_player` 空对象已存在，标题画面 map_id=0）→ 未进入游戏时悬浮层按钮禁用并提示“等待进入游戏”，防止标题画面改空对象。真机（H 1.88.74，无游戏内按键/无脚本安装）：sayoko 悬浮层 8 按钮全部真实点击通过——`金钱 +10000`→gold **0→10000**、`无敌`→god **false→true**、`移速 2×`→speed **1→2**、`穿墙`→wall **false→true**、`不遇敌`→noenc **false→true**（状态“已修改 4 项”）、`全部恢复默认`→god/speed/wall/noenc 全部复位（gold 保留 10000）；6 条“悬浮层修改器：…已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）”日志。rux/HeNTeRia：注入桥正常加载（81.1s/78.3s），标题画面 8 按钮 UIA `enabled=False` + “等待进入游戏”。三游戏清单逐文件一致；Debug **1783/1783**、H **1782/1782**；H `1.88.74+e83c7c33…`；E dist 保留 1.88.70–74 五版。
- **T2 VX Ace 悬浮层作弊工具经注入桥生效 + 状态回读（1.88.73/Round108，注入主线，需求重定）**：新增 `RgssModifier`（动作/状态 Ruby、状态 JSON 解析）+ `NativeHostWindow.ExecuteRgssModifierAsync/ReadRgssModifierStateAsync`（仅注入已加载时经 `RgssInjectionClient.Eval` 执行并回读；未注入禁用/明确失败）+ 悬浮层 RGSS 修改器按钮/状态（金钱 +10000/无敌/穿墙/不遇敌/移速 1×/2×/4×/全部恢复默认）。真机验收：通过 GTBox 悬浮层“修改”tab 真实点击按钮 → 注入执行 → 独立 RGSSEval 回读：金钱 **0→10000**、无敌 **false→true**、移速 **1→2**、全部恢复后无敌=false/移速=1（金钱保留 10000）；悬浮层状态文本同步（金币 10,000/无敌 开/移速 2×/已修改 2 项）；未注入对照 8 按钮 UIA `enabled=False` + “等待 RGSS 注入桥就绪”；无脚本写入、sayoko 清单 4086/450,027,368B 一致。Debug **1783/1783**、H **1782/1782**；H `1.88.73+c2df2a11…`；E dist 保留 1.88.69–73 五版。
- **T2 VX Ace 嵌入首帧等待修复 + 宿主嵌入路径 F8 面板首次打开（1.88.72/Round106，注入主线）**：`WaitEmbeddedFirstFrameAsync` 在宿主显示后纯等待 15s（不采样、不输入）待游戏自行首帧（sayoko luma 204.7），超时才兜底点击一次；`InitRgssInjectionAsync` 启动移到首帧之后。真机验收：sayoko 嵌入（`GTBOX_RGSS_INJECT=1`，无手动点击，F8@78s）→ 首帧等待 15085ms 完成（luma 204.7）→ 探针附加 → `注入桥已加载` → **F8 打开 GTBox 面板**（OCR 读到 金钱+1万/无敌:关/不遇敌:关/移速:1x/物品武器防具/技能/开关/变量/传送/关闭/地图:96/GTBox 1.3.9）→ live-map JSON `44edec1f….json`（id=96「D 标题」17×13、8 事件）；rux/HeNTeRia 回归首帧等待 15076/15073ms 后注入桥已加载、无兜底点击。三游戏完整清单一致；Debug 1777/1777、H 1776/1776；H `1.88.72+22b82faf…`；E dist 保留 1.88.68–72 五版。
- **T2 真实 F8 面板 + 实时地图 JSON 验收；Core 编码首行/live-map 目录修复（1.88.71/Round103，注入主线）**：`RgssCheats.BuildRubyScript` 在 FontFix/MapProbe 全部拼接后统一首行 `# encoding: UTF-8`；`NativeHostWindow` 纯注入路径执行 Ruby 前创建 `live-map` 目录。真实验收：sayoko 直注（探针 v3+真实 BuildRubyScript+根命名空间 `::` 变换）`evalReturnCode=0`，F8 打开 GTBox 面板（OCR 读到 无敌/穿墙/不遇敌/移速/物品武器防具/技能/开关/传送/关闭 + 地图 96 + GTBox 1.3.9），ENTER 重绘；`MapProbe` 写出 `live-map\sayoko-r103.json`（id=96、17×13、player(1,0,d2)、8 事件、cells）。H1.88.71 嵌入 rux UP+ENTER 进新游戏：注入桥已加载（luma=116.2），切全屏误报未再发生，无编码错误；**live-map JSON 真实生成**（`4c197c2c….json` 2841B：id=3「冒険者ギルド」25×20、player(20,9)、events 含行会职员）；F8 仍因对话 message busy 被忽略（宿主嵌入 F8 面板尚未确认）。三游戏完整清单逐文件一致。Debug **1777/1777**、H **1776/1776**；H 安装 `1.88.71+d0085297…`；E dist 保留 1.88.67–71 五版。
- **T2 F8 实战：看门狗切全屏误报修复 + 注入 Ruby 首行编码修复（1.88.69/1.88.70，Round102，注入主线）**：rux 嵌入路径用 UP+ENTER 进新游戏、F8 实测发现并修复两个真实缺陷——① 进入新游戏切全屏/宿主移屏外(-32000)时 `CopyFromScreen` 采到 luma=0，被看门狗 3s 误判黑屏中止 Ruby；修复为屏外/不可见窗口样本视为不可用(-1)、近黑阈值 3s→5s（1.88.69），复测注入正常加载 luma=116.2；② 注入 Ruby 首行是字体 fallback 注释、模板内 `# encoding: UTF-8` 不在首行，RGSSEval 按 ASCII-8BIT 解释中文面板文字，F8 后弹 `Encoding::CompatibilityError: UTF-8 and ASCII-8BIT`；修复为 `RgssCheats.BuildRubyScript` 与宿主 Eval snippet 首行强制 `# encoding: UTF-8`（1.88.70），复测 F8 后不再报错。rux 长对话 message busy 时 F8 被游戏忽略，**F8 面板实际打开仍未确认**（如实记录）；F8 运行关闭 341–371ms 无残留，三游戏完整清单逐文件一致（sayoko 4086/450,027,368B、rux 1965/518,701,725B、HeNTeRia 292/274,799,599B）。Debug **1777/1777**、H **1776/1776**；H 安装 `1.88.70+3ed30b03…`；E dist 保留 1.88.66–70 五版。
- **T2 嵌入路径多样本/多轮验收 + sayoko 黑屏对照 + fail-closed（1.88.68/Round101，注入主线）**：加入嵌入路径 RGSS 注入 fail-closed——注入前画面稳定检测若采集到画面但持续未达亮帧（`brightStreak<2 && lumaBefore>=0`）则跳过探针注入（不加载探针/不执行 Ruby/不写文件）。真实嵌入验收（H 1.88.67/1.88.68 + `GTBOX_RGSS_INJECT=1`，隔离 data/APPDATA，junction 不复制）：`rux`（RGSS300）多轮亮屏+探针附加+30s luma 126.2+注入桥已加载（H1.88.67 PID12896、H1.88.68 PID30984；累计4轮亮屏通过，无黑屏）；`HeNTeRia`（RGSS301 加密包）PID30540 子窗 luma 177.5、标题/Continue OCR 可读、注入桥已加载；`sayoko` 嵌入子窗全黑（luma 0/colors 1），且 **`GTBOX_RGSS_INJECT=0` 不注入对照同样黑屏**（PID6184）→ 黑屏非探针注入导致，属宿主嵌入/游戏自身问题；H1.88.68 fail-closed 对 sayoko 检测 luma=0 后跳过探针注入。看门狗在 H1.88.67 sayoko 黑屏上真实触发并中止 Ruby/回滚客户端。三游戏运行后完整清单逐文件一致（sayoko 4086/450,027,368B、rux 1965/518,701,725B、HeNTeRia 292/274,799,599B，same=true）；无残留。Debug **1777/1777**、H **1776/1776**。
- **T2 嵌入路径 RGSS 注入稳定化 + 真实 rux 嵌入验收（1.88.67/Round100，注入主线）**：`NativeHostWindow` 的 RGSS 注入改为「画面稳定后注入 + 30s 像素看门狗 + 连续近黑中止 Ruby/回滚客户端 + 落盘日志（`RGSS:` 行）」；`RgssInjectionClient.ExtractProbeDll` 复用前校验长度+SHA-256；`run-host-test.ps1` 兼容新版「运行」→「运行方式弹窗嵌入模式」→「以所选方式运行」。真实 rux 嵌入（H 1.88.67 + `GTBOX_RGSS_INJECT=1`，隔离 data/APPDATA、junction 不复制）：宿主 PID 23028/游戏 PID 46564；日志 `画面稳定检测 luma=126.1 streak=2 waitMs=598` → `探针已附加（RGSS300/301 双库探针）` → 30s `luma=126.2` → `注入桥已加载`；t10/22/36/52 子窗 luma 126.49/126.64/126.60/126.52、OCR「新的游戏/退出游戏」、未黑屏；关闭 366ms 无残留；rux 清单 1965 文件/518,701,725 字节逐文件一致。H 1.88.66 同一嵌入路径也亮屏（无落盘 RGSS 行）；历史偶发黑屏尚需多轮验证。Debug **1777/1777**、H **1776/1776**。
- **T1 收口 + T2 RGSS 探针 v3（1.88.66/Round99，注入主线）**：T1 真实 `sayoko` 暖轮（H CLI PID 28688/`echo:h-sayoko-warm`/exit0）与超时回滚（PID 47492/`HandshakeTimeout`/`rolledBack=true`/exit -1/无残留）通过，运行后清单 4086 文件/450,027,368 字节一致；T1 v1 判据对照完成（真实目标 x86 sayoko；x64 真实目标未测；无 detach/unload；引擎 Hook 属 T2/T6）。T2：`GTBoxRgssProbe32` 探针 v3 支持 `RGSS301/RGSS300/RGSS302` 双库（修复 rux RGSS300 -1004）、`FindGameWindow` 支持顶层/子窗口、移除硬编码归档路径，FPC 3.2.2 重建（39,424B，sha256 `14151faa…`）并嵌入；新增探针 selftest（Debug **1777/1777**）。真实直接注入：sayoko（RGSS301）PID 33052/eval 0/`rgss=1.9.2 graphics=544x416`；鲁克斯利亚遗迹（RGSS300）PID 44412/eval 0/`rgss=1.9.2 graphics=640x480`；两游戏亮度保持（~190/~120）未黑屏、WM_CLOSE exit0、无残留、清单逐文件一致；黑屏根因未在直注路径复现（后续查 GTBox 嵌入/注入时机）。
- **G1 真实桥命令 + 真实非保护目标验证（1.88.65/Round98，注入主线）**：原生 bootstrap 新增可选 `command(g1.echo)` 桥操作（`GTBOX_G1_BRIDGE_CMD=1`，默认关闭保持旧 3 步）：`ping(1)→capabilities(2)→command(3, g1.echo)→shutdown(4)`，宿主 `G1Session` 的 gate 以 allowlist `g1.echo`/`g1.host_info` + `commandHandler` 处理，审计/返回 `echo:<args>`；`G1SessionOptions.EnableBridgeCommand/BridgeCommandArgs` 与 `gtbox-cli inject-g1 --bridge [--bridge-args]` 接入。真实非保护目标 `sayoko`（VX Ace x86，`E:\Other\Game\F95Zon\玩一半\sayoko\Game.exe`）实测：PID 31020/moduleBase `0x5A1B0000`/inject 95ms；进程模块可见 `gtbox_g1_bootstrap.dll`；窗口 `Sayoko ~ The Summer we Wished Upon the Stars ~`；审计 4 条 ok（ping/capabilities/command `echo:sayoko-round98`/shutdown）；`WM_CLOSE` 后 exit 0、无残留；运行前后 sayoko 完整清单 4086 文件/450,027,368 字节逐文件哈希一致（0 增删改），隔离 APPDATA/LOCALAPPDATA 0 文件；未写游戏文件/脚本。自测目标 `--bridge --wait-exit` 冷暖重复 x64 PID 48252/41916、x86 PID 25628/35604 均 exit0；Round96/97 harness 回归全过；Debug **1776/1776**、H **1775/1775**。
- **G1 会话生命周期闭环：G1Session + inject-g1 + 优雅退出/超时回滚（1.88.64/Round97，注入主线）**：新增 `GTBox.Core.Injection.G1Session`：自动创建 token/命名管道会话→按目标位数选择随包 bootstrap→`EarlyInjector` 注入→等待 HMAC 握手状态→失败/超时按 `OwnedProcessIdentity` 校验后安全终止目标并返回回滚事实；成功时可等待目标退出。新增 `gtbox-cli inject-g1 --exe <目标.exe> [--args] [--working-dir] [--bootstrap-dll] [--timeout 1..120] [--wait-exit] [--json]`（帮助 46→47）。原生 bootstrap 增加 `GTBOX_G1_GRACEFUL=1` 生命周期事件：**先原子写状态文件、再置位停止事件**（修复目标抢先退出导致状态未落盘的竞态）；自测目标 `gtbox_g1_target.exe` 等待该事件，`shutdown` 后立即优雅退出。审计：x64 PID 29868/`0x63300000`/tid 17704/总 309ms、x86 PID 34268/`0x5A1B0000`/tid 22872/总 99ms，`stopEventSignaled=true`、审计 3 条 ok、`ShutdownRequested=true`、目标 exit 0（marker `stop=event`，远早于 8000ms 回退计时）；握手超时回滚 PID 25352：`HandshakeTimeout`/`rolledBack=true`/目标终止 exit -1/无残留。新增 3 条 G1Session 快速自测（Debug **1776/1776**）；CLI 实测 `inject-g1 --wait-exit` x64 PID 28120/351ms、x86 PID 12580/352ms，超时回滚 PID 16892/2228ms/rolledBack；Round96 握手回归全过。尚无真实目标/Hook 行为与 detach/unload。
- **G1 原生 bootstrap + HMAC 认证 IPC 握手（1.88.63/Round96，注入主线）**：新增 `native/g1` Rust workspace（零第三方依赖、静态 libunwind）：`gtbox_g1_bootstrap.dll`（x64/x86）注入后连接托管 `BridgePipeServer`，按 GTB1 帧 + HMAC-SHA256 完成 `ping`→`capabilities`→`shutdown`；自测目标 `gtbox_g1_target.exe` 保持存活后正常退出；随 App/CLI/发布包携带 `g1\{x64,x86}\gtbox_g1_bootstrap.dll`。修复 `BridgeResponseAuth` 规范未覆盖 version 的 bug（4B version+8B seq+1B ok）并加回归断言（Debug **1773/1773**）。审计真实注入 x64/x86：正确 key 服务端审计 3 条 ok + `ShutdownRequested=true`（PID 45952/39080，ModuleBase 0x63300000/0x5A1B0000，进程模块可见），错误 key 服务端 `ping unauthorized` + 原生 `ResponseMacInvalid`；目标 exit 0；错误 key 拒绝与正确握手均通过（`ALL_SCENARIOS_PASS`）。尚无 detach/unload/失败回滚与真实 Hook 行为。
- **G1 自研 DLL 注入器 CLI 化（1.88.62/Round95，注入主线）**：`gtbox-cli inject-early --exe <目标.exe> --payload-dll <payload.dll> [--args <参数>] [--working-dir <目录>] [--timeout 1..120] [--json]`；基于 `EarlyInjector` 通用路径（挂起创建→入口闸门→远程 LoadLibraryW→放行入口），输出/JSON含 PID、架构、`ModuleBase`、`InjectionThreadId`、`EntryGateUsed`、`ReceiptSkipped`、`ElapsedMs`；Debug CLI 实测 x64 PID42436/130ms moduleBase=0x5D500000 tid46628、x86 PID45660/128ms moduleBase=0x5A1B0000 tid48208，`success=true stage=ok`；payload 缺失 `MissingHookDll` exit1 且 ProcessId=0；Debug **1772/1772**、H **1771/1771**；尚未有命名管道/HMAC 握手。Round95 按节奏首次推送 GitHub。
- **G1 自研 DLL 注入器通用化第一步（1.88.61/Round94，注入主线）**：`OwnLocaleLauncher` 新增 `HookDllPath`（任意 payload DLL，默认仍为 locale hook）与 `SkipReceipt`（跳过 locale 回执，通用模式）；结果新增 `ModuleBase`/`InjectionThreadId`/`UsedEntryGate`/`ReceiptSkipped`。新增 `GTBox.Core.Injection.EarlyInjector` 通用 API。新增 3 条 `EarlyInjector` 快速失败自测（目标缺失/payload 缺失/未指定 payload，均不启动进程）。审计 `EarlyInjectorProbe` 在真实 x64/x86 probe 目标上走新通用路径注入成功：x64 PID 46404/139ms、x86 PID 47416/141ms，`success=True stage=ok`、`ModuleBase` 非零、`InjectionThreadId` 有值、`EntryGateUsed=True`、`ReceiptSkipped=True`；探针实测 ACP=932/LCID=0x0411/东京时区/Shift-JIS 回读成功。Debug **1772/1772**；H 门禁待补。
- **G7/G3.3 RGSS 真实加密包（RGSSAD v3）验收 + 字体修复逐字节还原（1.88.60/Round90）**：真实 `HeNTeRia Chronicles`（`Game.rgss3a` 26.9MB/1250 条目）上验证 `RgssCheats` 与 `RgssFontFix`：`RgssCheats --apply --god` 新增 `Data\Scripts.gtbox.rvdata2`（133 段、GTBoxCheats=1，原 `Scripts.rvdata2` SHA-256 不变）→ 启动窗口 `HeNTeRia Chronicles (update 6 20$+ ver.)`、字体日志 `font_default_name=VL Gothic,Microsoft YaHei,Noto Sans SC,SimHei,SimSun,Segoe UI Emoji`、exit0 → 卸载从备份逐字节还原 `Game.rgss3a`/`Game.ini`；`RgssFontFix` 同样在真实加密包安装/启动/卸载，且 1.88.60 新增原包备份并卸载逐字节还原（修复 1.88.59 卸载后重建容器字节不一致）；自测 +1 → Debug **1769/1769**；真实 `HeNTeRia` 原目录未变（仅在游戏文件夹内临时副本测试并已删除）；H 门禁待补。
- **G3.3 RGSS 作弊桥硬化：重复安装幂等、缺标记拒绝与字节级 Game.ini 还原（1.88.59/Round89）**：`RgssCheats.Install` 已安装时幂等返回（不改脚本、不追加第二个 `GTBoxCheats` 段）；`Game.ini` 已指向 `Scripts.gtbox.*` 但安装标记缺失/不匹配时拒绝并提示先卸载；新增 `HasResidual` 与 CLI `cheat --check` 残留提示；`RgssFontFix`/`RgssCheats` 的 `Scripts=` 行读写抽成共享 `RgssIni`，安装与缺标记兜底卸载均改为字节级替换（保留 BOM/其它行/换行风格），真实 `sayoko`（无 BOM/CRLF）缺标记 `--remove` 后 `Game.ini` 逐字节还原；自测 +2 并将缺标记卸载改为逐字节断言；Debug **1768/1768**；H 门禁待补。
- **G3.3/G7 RGSS F8 面板真实交互验收 + 544×416 布局修复（1.88.58/Round88）**：真实 `sayoko`（起始地图即标题的 `タイトルカスタマイズ` 游戏）启动后可直接 F8 打开面板；OCR 读到 `金钱 +10000/全员恢复/无敌/穿墙/不遇敌/移速/物品 / 武器 / 防具/技能/开关/变量/传送（地图）/关闭` 等中文项，加金钱后状态栏英文 OCR 读到 `: 10000`，`无敌` 开→关、`穿墙` 关→开，开关列表可打开并显示 `[ON]/[OFF]`，Esc 返回/关闭、F8 可重开，WM_CLOSE exit 0。实测发现 `sayoko` 客户区 544×416 下旧布局（命令窗 368 + 状态窗 80 = 448）裁剪状态窗第 2/3 行；已修复为 item_height 24、命令窗 `12*24+32=320`、状态窗 96（总高 416）；自测新增布局断言；Debug **1766/1766**。真实 `sayoko` 已恢复（`Game.ini`/原脚本/4086 文件/存档 mtime 未变）；未做字体像素/OCR 缺字 A/B 对比，真实加密包未验证。
- **G7/G3 RGSS 作弊脚本内置 fallback 诊断日志 + 真实 sayoko 运行时验证（1.88.57/Round87）**：`RgssCheats.BuildRubyScript` 把 `RgssFontFix.DiagnosticLogPath(g)` 传给内嵌 fallback，使作弊脚本在真实运行时也把实际 `Font.default_name` 写入 `data\\logs\\rgss-font-fix-<gameId>.log`（独立字体修复与作弊脚本共用日志路径，失败被 `rescue` 吞掉）；自测新增“作弊脚本内置 fallback 附带诊断日志路径”断言；Debug **1765/1765**。真实 VX Ace `sayoko`（Debug 构建 CLI）安装 `RgssCheats` → Popen 启动窗口正常（550×445）→ 在未单独安装字体修复的情况下读到 `font_default_name=VL Gothic,Microsoft YaHei,Noto Sans SC,SimHei,SimSun,Segoe UI Emoji`（证明作弊脚本内置 fallback 在真实 RGSS 运行时执行）→ WM_CLOSE exit 0 → 卸载：`Game.ini`/原 `Scripts.rvdata2`/4086 文件列表还原、`Scripts.gtbox.rvdata2` 删除、无残留；**未做字体像素/OCR 对比，F8 面板交互未验证**。
- **G7/G3 RGSS 作弊脚本内置字体 fallback（1.88.56/Round85）**：`RgssCheats.BuildRubyScript` 前置 `Font.default_name` CJK/Emoji fallback；`RgssFontFix` 检测当前作弊脚本（松散/加密包）是否已内置 fallback——已内置时 `rgssfont --install` 视为无需单独安装、只读状态说明“已内置”；`RgssCheats.Install` 遇独立字体修复已安装时拒绝并提示先卸载；新增自测（作弊脚本内置/识别/反向保护）；Debug **1764/1764**。真实 `sayoko` 未重跑，真实启动/字体生效仍待验证。
- **G7 RGSS 字体修复诊断日志（1.88.55/Round84）**：`GTBoxFontFix` 安装时可嵌入 `data\logs\rgss-font-fix-<gameId>.log` 路径；游戏启动后把实际 `Font.default_name` 追加到该日志（写日志失败被 `rescue` 吞掉，不影响游戏）；新增 `RgssFontFix.DiagnosticLogPath`；Debug **1762/1762**。真实 `sayoko` 用 Python Popen 启动成功并读到诊断日志 `font_default_name=VL Gothic,Microsoft YaHei,Noto Sans SC,SimHei,SimSun,Segoe UI Emoji`（`GTBoxFontFix` 在真实 RGSS 运行时执行）；卸载后 `Game.ini`/原脚本/4086 文件列表逐字节还原、无残留；RGSS 运行时 fallback 已真实验证。
- **G7 RGSS Game.ini 字节级还原 + 真实 sayoko 安装/卸载（1.88.54/Round82）**：`RgssFontFix` 改为**仅替换 `Scripts=` 行的字节级编辑**（保留 BOM/其他行/换行/编码字节，不再 UTF-8 重写整份 ini）；自测加入无 BOM/带 BOM 夹具卸载后逐字节相等断言；真实 VX Ace `sayoko` 上安装→`Scripts=Data\Scripts.gtboxfont.rvdata2`（183 段）→卸载：`Game.ini` SHA-256 完全还原、原 `Scripts.rvdata2` 不变、新脚本删除、文件数 4086 不变（仅 Game.ini mtime 变化）；Debug **1762/1762**。未启动真实游戏。
- **G7 RGSS 字体修复支持加密包（1.88.53/Round81）**：`RgssFontFix` 遇到 `Game.rgssad/rgss2a/rgss3a` 时改为在包内新增 `Data\Scripts.gtboxfont.*` 条目（Main 前插入 `GTBoxFontFix`）并把 `Game.ini` 指向新条目；**原脚本条目字节不变**；卸载只移除新增条目并还原 `Scripts=`；仍遇已装 `RgssCheats` 拒绝；合成 v3 加密包安装/卸载自测通过（原条目字节不变）；Debug **1762/1762**。仅合成包验证，未在真实加密包游戏上运行。
- **G7 RGSS Font.default_name 字体修复（1.88.52/Round80）**：新增 `RgssFontFix`（XP/VX/VX Ace 散装 `Data/Scripts.*`；在 Main 前插入 `GTBoxFontFix` Ruby 脚本，保留原 `Font.default_name` 并追加 `Microsoft YaHei/Noto Sans SC/SimHei/SimSun/Segoe UI Emoji`；生成 `Scripts.gtboxfont.*` 并重定向 `Game.ini`；原脚本/原压缩包不修改；遇到 `Game.rgss*` 加密包或已装 RGSS 作弊脚本时拒绝）；新增 CLI `rgssfont --game <dir> [--check|--install|--uninstall]`。真实 VX Ace 样本 sayoko 只读检查：`Scripts=Data\Scripts.rvdata2`、182 段、散装、未安装；Game.ini/Scripts.rvdata2 SHA-256 与 Data 列表前后一致；Debug **1761/1761**。未做真实游戏安装/启动验收。
- **G7 DOM/Canvas 运行时字体 fallback（1.88.51/Round79）**：`RuntimeInjection` 对翻译过的 DOM 文本/属性节点追加 CJK/Emoji 回退链（`applyFontFallback`/`restoreFontFallback`，`data-gtbox-fontfallback` 标记；禁用/dispose 还原）；Canvas2D hook 对命中译文临时 `withCjkFallback(ctx.font)` 并在调用后恢复；`__gtboxStats`/`RuntimeInjectionStats` 新增 `domFontFallbackApplied/canvasFontFallbackCalls`；Node 注入回归 **41/41**；Debug **1756/1756**。真实 Twine 运行时宿主注入通过：`inject ok=true/engine=twine/hits=3/misses=0/note=webview;fontFallback=on`；截图 OCR 读到 `开始游戏…/设置/新游戏`（生僻字/emoji OCR 近似，未见方块）；H **1755/1755**、Debug **1756/1756**。
- **G7 MV/MZ 运行时字体 fallback（1.88.50/Round78）**：`RuntimeInjection` 注入脚本新增 `withCjkFallback`，为 `Game_System.mainFontFace` 与 `Window_Base.standardFontFace` 的主字体追加 `"Microsoft YaHei","Noto Sans SC","SimSun","Segoe UI Emoji"` 回退链（主字体保留在前、`stats.enabled=false` 时返回原字体、可 restore/dispose）；`__gtboxStats`/`RuntimeInjectionStats` 新增 `fontFallbackInstalled/fontFallbackCalls`；`RuntimeHostWindow` 注入指标 note 记录 `fontFallback=on/off`；Node 注入回归 **41/41**；Debug **1755/1755**。真实 MZ 运行时宿主注入通过：`inject ok=true/engine=mz/124ms/hits0/misses2/note=webview;fontFallback=on`，游戏文件未变；H **1754/1754**、Debug **1755/1755**。仅 MV/MZ 引擎补丁路径，不含 DOM/Twine/Godot/Ren'Py。
- **G7 字体布局 fallback 链（1.88.49/Round77）**：`FontLayoutProbe.Analyze` 支持 `fallbackFonts`（每个码点按顺序取首个含字形的字体、按该字体 advance 度量并统计用量 `FontUsages`/`FallbackPaths`）；CLI `fontlayout --fallback <备用字体>...`。真实 SimHei + SimSun-ExtB + Segoe UI Emoji：默认常用/生僻/假名/emoji 样例缺字从 6→0，字形来源 `SimHei=32 / SimSun-ExtB=3 / Segoe UI Emoji=3`，总宽 878.86px；400px 框换 3 行、高 82.13 溢出 Y、建议缩放 0.731；缺失 fallback 字体 exit1；Debug **1754/1754**。仍为离线度量。
- **修复 G1 OwnedJob 自测弹 CMD 窗口（1.88.48/Round77）**：`OwnedChildProcess.TryStartSuspended` 此前只传 `CREATE_SUSPENDED`，忽略 `CreateNoWindow/WindowStyle`，导致 `cmd.exe /d /c ping -n 20 127.0.0.1 > nul` 自测子进程弹出可见控制台（快速 Job 终止时可能伴随 `0x800700e8` ERROR_NO_DATA 控制台错误）。现按 `CreateNoWindow` 加 `CREATE_NO_WINDOW` 并设 `STARTF_USESHOWWINDOW/SW_HIDE`（GUI 游戏 PSI 不受影响）；新增回归断言 `cmd 子进程无可见主窗口`；Debug **1753/1753**。
- **G7 字体布局/缺字探针（1.88.47/Round76）**：`TrueTypeFont` 扩展解析 `head`/`hhea`/`hmtx` 与 glyph id（cmap 4/6/12，TTF/OTF/TTC）；新增 `FontLayoutProbe`（按字体 advance width 估算宽度、CJK 逐字/英文按词按框换行、行高、溢出 X/Y、建议缩放、缺字码点/次数）；新增 CLI `fontlayout --font <字体> [--text <文本>|--text-file <文件>] [--size N] [--width W] [--height H] [--line-height N] [--json]`（默认内置常用+生僻+假名+emoji 样例）。真实 SimHei/Arial：默认样例缺字 6 种（U+2714/U+1F3AE/U+1F600/U+20000/U+20BB7/U+2A6A5）；`你好你好你好你好` 24px/72px 宽 → 3 行、宽72、高82.13、溢出 Y、建议缩放0.731；Arial 中文缺 4；Debug **1752/1752**。仅离线度量，不渲染/不改游戏；不含 kerning/shaping/位图字。
- **G4.3 动态覆盖/运行时注入指标（1.88.46/Round75）**：`EmbedMetrics` 新增 `inject` 事件（`hits`/`misses`，`TryRecordInject`）；`RuntimeHostWindow.InjectAsync` 在成功（`cheat-only`/`webview`，回执 installed=true）与失败（`FailInjection`）时记录耗时/命中/漏译；`embed-metrics` 汇总新增 `Injections/InjectOk/InjectFailed/InjectHits/InjectMisses` 与 `[inject]`/`[INJECT-FAIL]` 行；`embed-compare` 增加动态注入增量；新增 `tools/runtime-inject-ui-smoke/inject-ui-smoke.ps1`（真实 MZ 运行时宿主冒烟）；真实 MZ 运行时宿主注入通过（`inject ok=true/engine=mz/hits=0/misses=2/117ms`，游戏文件未变）；Debug **1750/1750**。仅覆盖 WebView2（MV/MZ/Twine），不含 Godot/Ren'Py 覆盖包/字体 hook。
- **G4.3 指标对比报表（1.88.45/Round74）**：新增 `EmbedMetrics.Diff` 与 CLI `embed-compare --before <指标A.jsonl> --after <指标B.jsonl> [--json]`，对启动次数/成功失败/成功率(pp)/平均与最大耗时/停止(kill/detach/adopted/已退出清理)/回写(成功失败/文件/文本/字节)/游戏自行退出(退出码0/非零)输出 after-before 增量；文本与 JSON；缺参 exit2、缺文件 exit1；真实历史指标对比验证（Round69 stop→Round73 UI game-exit：启动 -1、平均 +573.5ms、kill -1、detach -1、已退出清理 +1、非零退出 +1；Round72 回写→Round73：回写 -1、字节 -89、非零退出 +1；自身对比零增量）；Debug **1749/1749**。仍不含动态覆盖指标。
- **G4.3 游戏退出/异常退出线索指标（1.88.44/Round73）**：`EmbedMetrics` 新增 `exit` 事件（`exit_code`；`TryRecordGameExit` 记录游戏自行退出而非用户关闭宿主；退出码 0=正常，非零/未知仅作异常退出/崩溃线索）；`NativeHostWindow.HandleGameExited` 在确认退出后记录（stage=runtime/startup）；`embed-metrics` 汇总新增 `Exits/ExitOk/ExitNonZero` 与 `[exit]`/`[EXIT-NONZERO]` 行；已确认游戏退出后的宿主清理记 `stop_exited`（`HasActuallyExited` 核验，不误记 `stop_kill`）；真实 WPF UI 冒烟新增 `game-exit` 模式（强制结束游戏→宿主自动关闭→指标落盘、无 `stop_kill`）；Debug **1748/1748**。仍不含动态覆盖/崩溃确认。
- **G4.3 回写写盘量指标（1.88.43/Round72）**：`EmbedMetrics` 新增 `writeback` 事件（`files`/`values`/`bytes`，`TryRecordWriteback`；`SumChangedFileBytes` 按变更文件写后大小合计近似写盘量）；CLI `apply` 与 UI 回写成功后记录（失败记录异常摘要）；`embed-metrics` 汇总增加回写次数/成功/失败/文件/文本/字节并显示 `[writeback]` 行。真实合成夹具 `extract→apply --no-backup`：`story.txt` 83→89 字节，指标 `files=1 values=2 bytes=89`；与真实 embed-kill 指标合并汇总 `启动1/停止1/回写1`；Debug **1747/1747**。仍不含动态覆盖/崩溃统计。
- **G1 规则/审计 CLI 与文件加载（1.88.42/Round71）**：`BridgeCommandRules.TryLoadFile`（文件≤64KiB、允许 UTF-8 BOM、严格 UTF-8；`file_missing`/`too_large`/`invalid_utf8`/`read_failed`/解析错误码）；`BridgeAuditLog.Summarize`（成功/失败/forbidden/malformed、payload 总字符与峰值、按 op/code 计数、首末时间）；新增 CLI `bridge-rules --file <规则.json> [--json]` 与 `bridge-audit --file <审计.jsonl> [--last N] [--json]`；`bridge-child` 从规则文件加载（`GTBOX_BRIDGE_CHILD_RULES`）；`bridge-selftest` **16/16**（规则文件加载、get_status 成功、set_time_scale forbidden、9 条审计）；CLI 实测 9 条审计 `成功6/失败3（forbidden1/malformed2）/payload 198`；Debug **1746/1746**。仍为合成协议，未接真实引擎/宿主。
- **G1 CommandBridge 规则文件与审计（1.88.41/Round70）**：新增 `BridgeCommandRules`（严格 JSON `{"commands":[{name,enabled,max_args_chars,description}]}`，最多64条；重复/未知字段/非法名/超限拒绝；仅 enabled 可执行、args 超规则上限→forbidden）；新增 `BridgeAuditLog` JSONL 审计（ts/op/ok/code/seq/payload_chars；不含 payload 文本/译文/参数/密钥；best-effort 追加）。`BridgeSessionGate` 可选 `commandRules` 与 `auditSink`（sink 在锁外调用、异常不影响响应）；`bridge-child` 用规则+审计路径，`bridge-selftest` 验证 9 条审计记录（含 forbidden/malformed_payload，无 payload 文本）**16/16 PASS**；Debug **1744/1744**。仍为合成协议，未接真实引擎/宿主。
- **G4.3 停止/脱离指标补齐（1.88.40/Round69）**：`EmbedMetrics` 增加 `kind`（launch/stop_kill/stop_detach/stop_adopted）与 `TryRecordStop`；`NativeEmbedSession` 在 `Stop(true/false)`、`ReleaseOwnedForDetach()`、`Dispose()` 记录停止事件（防重复；脱离不再被 Dispose 误记 kill）；Summary/CLI 增加停止次数（kill/detach/adopted）与 `[stop]` 行。真实 harness：embed-kill → `launch`+`stop_kill`；embed-detach → `launch`+`stop_detach`；CLI `启动 2 次成功 2；停止 2 次 kill 1, detach 1`，JSON 含 Stops/StopKill/StopDetach/StopAdopted。Debug **1742/1742**；仍只覆盖启动/停止结果，不含写盘量/动态覆盖/崩溃。
- **G4.3 嵌入启动指标与 CLI（1.88.39/Round68）**：新增 `EmbedMetrics`（`data\logs\embed-metrics.jsonl`，字段 ts/ok/game/engine/duration_ms/adopted/owned/note；note 去换行截断、best-effort 写入失败不影响启动）；`NativeEmbedSession.StartAsync` 记录成功（adopted/normal）与失败（含异常摘要）启动指标；CLI `embed-metrics [--file <path>] [--last N] [--json]` 输出启动次数/成功/失败/成功率/adopted/OwnedJob 启动数/平均与最大耗时/最近记录。真实 harness 生成指标：1 次启动成功、`owned=1`、`duration_ms=5088`，CLI 文本与 JSON 汇总正确；Debug **1742/1742**。仅启动结果指标，不含写盘量/动态覆盖/崩溃统计；仅单机离线。
- **OwnedLaunch 默认启用（1.88.38/Round66）**：`NativeEmbedSession` 普通非日区直接启动默认走 `OwnedChildProcess.TryStartSuspended`（挂起创建→Job/身份→Resume，失败回退旧 `Process.Start`）；`Stop(true)` Dispose 自有 Job，`Stop(false)`/`ReleaseOwnedForDetach()` 走 `DetachAndRelease`；`GTBOX_OWNED_LAUNCH=0`（或 `false`）可回退 legacy 旧路径；日区 OwnLocale 与 adopted existing 不变。真实 harness（GoingFlat 4.4.1，含 `Embed` 重设父窗口）：默认 embed-kill `owned_count=1`/`embed_ok=True`/`kill_pid_gone=True`；默认 embed-detach `owned 1→0`/`Embedded=False`/`detach_pid_alive=True`；`GTBOX_OWNED_LAUNCH=0` embed-kill `owned_count=0`/`kill_pid_gone=True`；均无残留。Debug **1740/1740**；真实 WPF UI 冒烟通过（默认 env：`RunModeButton`→嵌入模式→以所选方式运行→嵌入；关闭宿主→游戏退出；覆盖层真实点击`脱离窗口`→关闭宿主→游戏继续运行；游戏目录未变、日志含 G1 OwnedJob；测后无残留；详见 round208）。
- **G1 合成 TextBridge/CommandBridge v1 协议（1.88.37/Round206）**：新增 `BridgeTextProtocol`（capture_text/apply_text/command 严格 JSON 负载、object_id/text/args 上限、未知字段/重复键/控制字符拒绝）；`BridgeSessionGate` 增加可选处理器与允许命令白名单（仍需 HMAC/会话/重放/时间窗/白名单前置校验；无处理器→unsupported_operation，非白名单命令→forbidden，坏负载→malformed_payload）；capabilities 声明六项操作。`bridge-selftest` 合成子进程真实跨进程验证 capture/apply/command 且 15/15 PASS；Debug selftest **1740/1740**。**仍为合成协议，无引擎 Hook/DLL 注入/真实文本抓取或命令执行，未接产品 UI**。
- **NativeEmbedSession 接入 OwnedJob（opt-in，1.88.36/Round205）**：设置 `GTBOX_OWNED_LAUNCH=1` 时，普通非日区直接启动使用 `OwnedChildProcess.TryStartSuspended`（CREATE_SUSPENDED→Job/身份→Resume），失败回退旧 `Process.Start`；启动取消/超时/迟到清理同步释放自有 Job；`Stop(killGame=true)` 在既有清理后 Dispose 自有 Job，`Stop(false)`/`ReleaseOwnedForDetach()` 调用 `DetachAndRelease` 清除 `KILL_ON_JOB_CLOSE` 并释放句柄；`NativeHostWindow`“脱离窗口”按钮已接 `ReleaseOwnedForDetach()`；adopted existing 永不建 Job/不杀。真实 harness（GoingFlat 4.4.1，`NativeEmbedSession.StartAsync`，未做 Embed 重设父窗口）：kill 模式 `owned_count=1`→`Stop(true)` 后 PID 退出无残留；detach 模式 `owned_count=1`→`Stop(false)` 后 `detach_pid_alive=True`（随后测试显式结束）；默认 env 未设时 `owned_count=0` 旧路径正常。Debug **1737/1737**；默认关闭，真实嵌入 UI/脱离按钮点击尚未自动化验收。
- **G1 OwnedJob 脱离语义基础（1.88.35/Round204）**：`OwnedJob.SetKillOnClose(bool)`（Query+SetInformationJobObject 切换 KILL_ON_JOB_CLOSE）与 `OwnedChildProcess.DetachAndRelease(out error)`（先清除 KILL_ON_JOB_CLOSE，再释放 Job/Process 句柄；不等待、不杀自有进程，成功即已释放）。用于后续 `NativeEmbedSession` 的“脱离窗口后游戏继续独立运行”接线：默认杀树仍走 KILL_ON_JOB_CLOSE/TerminateJob，detach 不会误杀。新增 2 条自测（清除标志后关闭 Job 句柄子进程仍存活；DetachAndRelease 后进程独立运行）；Debug **1737/1737 PASS**，未改默认启动/嵌入路径。
- **Godot 桥输入控件隐私/幂等/override 安全加固（1.88.34/Round203）**：重启版审查 `godot-bridge-review2` 发现 7 项中低风险（已入库 `docs/evidence/round203-godot-review2-2026-12-28.md`），本轮修复：`--dump-labels` 跳过 `LineEdit secret=true`、正在编辑的输入控件及输入控件 >512 字符文本；`--text-map` 编辑态输入控件跳过替换、自映射忽略、以节点元数据 `gtbox_mapped_to` 防 `A→B→C` 链式/重复写，RichTextLabel 仅覆盖 normal/bold/italics/bold_italics，`mono_font` 保留等宽并追加 fallback；`_append_fallback` 仅在真实追加/已含 fallback 后标记；`--theme-font` 日志拆分 `dt_slots/pt_slots`（4.6.3 实测 `dt_slots=3 pt_slots=0`）；4.6 `IsOwnOverrideCfg` 拒绝内嵌引号/尾随内容、`LaunchAutoload` 拒绝引号/换行脚本路径并在写前置 `wrote=true` 清理半写；CLI 帮助与布尔开关说明更新。Debug **1735/1735**；4.4.1/4.6.3 组合真机通过（`font_fallback_patched=1`、无 Cyclic/ERROR、OCR 正常）；密码/编辑态/大文本保护为静态+断言验证（真实游戏样本无输入控件节点）。
- **G1 挂起创建 + Job 原子所有权底座（1.88.33/Round202）**：`OwnedChildProcess.TryStartSuspended` 用 `CreateProcessW(CREATE_SUSPENDED)` 创建自有子进程，先绑定 `OwnedJob`、捕获 `OwnedProcessIdentity`，再 `ResumeThread`，消除旧 `Process.Start`→`Assign` 的启动竞态；任一步失败只终止本次新建进程/关闭 Job；拒绝 `UseShellExecute=true`、无效 exe 返回原因。新增 4 条自测（挂起创建入 Job/身份/运行、TerminateJob、Dispose 幂等、shell/坏 exe 拒绝）；Debug selftest **1733/1733 PASS**。**仅合成底座**，默认游戏启动/内嵌路径尚未改动；G1 文本/命令桥与 G4 一体化状态机仍待（见 `docs/evidence/g1-g4-gap-2026-12-28.md`）。
- **Godot 主题默认字体 opt-in `--theme-font`（1.88.32/Round201）**：依据 ThemeDB 合成探针（4.4.1）结论——`ThemeDB.fallback_font` 只影响直接读取它的代码，真正能覆盖默认控件的是默认主题 `set_default_font`；显式 Latin-only 字体仍只能靠 `--fallback-all`。新增 `godotscript --theme-font`：设置 `ThemeDB.fallback_font` + 默认主题/项目主题(若非空) `set_default_font(_ensure_font())` + 给 RichTextLabel `bold_font/italics_font/bold_italics_font` 现有槽追加 fallback；启动早期执行，日志 `theme_font_applied default_theme=... project_theme=... rt_slots_patched=N`。真机：4.4.1 GoingFlat `default_theme=true project_theme=false rt_slots_patched=3`、无错误；4.6.3 温柔妹妹 `default_theme=true project_theme=true rt_slots_patched=3`、无 ERROR；组合 `--theme-font + --fallback-all + --text-map + overlay` 仍 `font_fallback_patched=1`、无 Cyclic、OCR 正常。**全局替换默认控件字体，会改变字形/度量/布局，默认关闭；不含显式控件字体（需 --fallback-all）；项目主题像素级效果与 bold/italic 视觉未单独对照**。
- **Godot 输入控件支持 + fallback 循环修复（1.88.31/Round200）**：`godotscript` 的 `--text-map`/`--dump-labels`/`--fallback-all` 白名单新增 `LineEdit`/`TextEdit`/`CodeEdit`（`text` 属性；字体键 `font`，Godot 4.4/4.6 TextEdit XML 仅声明 `font`；CodeEdit 继承 TextEdit 按其 `get_class()` 单独纳入）。修复 `--text-map` + `--fallback-all` 组合：映射后的节点字体是共享 `_cjk`，下一轮扫描会把 `_cjk` 追加为自身 fallback 触发 `ERROR: Cyclic font fallback.`；`_append_fallback` 现先判 `f == fb or fb.fallbacks.has(f)`、`arr.has(fb)` 再追加，只计真实 patch。4.6.3 温柔妹妹重测：`font_fallback_patched=1`、`Cyclic font fallback` 0、无 ERROR、OCR 读到 overlay 中文+`故事模式/读取进度`；合成探针：`LineEdit` 无 fallback OCR `圖fallback圖`，追加后 OCR `LineEdit 加fallback: 中`、`TextEdit 加fallback: 中`、`CodeEdit加fallback:中`。仅处理 `text`（不含 `placeholder_text`/secret 显示）；真实游戏 `LineEdit/TextEdit/CodeEdit` 节点未实机验收（合成+静态）；仍有 `RichTextLabel`/自定义绘制/主题级原生 hook 边界。
- **Godot RichTextLabel 支持（1.88.30/Round199）**：`godotscript` 的 `--text-map`/`--dump-labels` 扫描白名单现在包含 `RichTextLabel`；`--text-map` 替换时给其 `normal_font/bold_font/italics_font/bold_italics_font/mono_font` 五个字体键统一 `add_theme_font_override` 为 fallback 字体；`--fallback-all` 则遍历这五个 `get_theme_font(fk)` 给现有字体追加 fallback（按字体实例去重，保留原字体/原文）。合成探针（4.4.1 GoingFlat 引擎）：Barlow Latin 的 RichTextLabel 无 fallback 时中文前缀不显示（OCR `园fallback`），追加 fallback 后 OCR `2富文本加fallback：`；SystemFont 对照行 OCR `3 富文本SystemFon`；日志 `latin_before fallbacks=0 → latin_after fallbacks=1`。真实游戏样本（GoingFlat/温柔妹妹）当前未含 RichTextLabel，故产品路径为静态+合成验证，真实游戏 RichTextLabel 验收待补；`TextEdit/LineEdit`、位图字/i18n/主题级原生 hook 未做。
- **Godot 原字体 fallback 注入 `--fallback-all`（1.88.29/Round198）**：给白名单控件（Label/Button 等）的**现有 Font** 追加系统 CJK/ExtB/emoji fallback 链（保留原字体/原文，不替换节点；按字体实例去重；日志 `font_fallback_patched=N`），用于原始文本缺字兜底；仅白名单控件，不是完整主题/原生 hook。真机：4.6.3 温柔妹妹 `font_fallback_patched=1`、标题中文 OCR 正常；4.4.1 GoingFlat `font_fallback_patched=6→7`、年龄门 OCR 不变；G7 对照探针（Barlow 拉丁字体）无 fallback 时 OCR 仅 `1fallback`，追加 fallback 后读到 `中文吉`，SystemFont 对照正常。另修正 autoload 转换误删 `_append_fallback` 内 `return false` 的问题（只移除 `_process` 末尾那行）。
- **Godot 4.6.x 失败语义+组合稳健性（1.88.28/Round197）**：4.6.x autoload 启动若 60 秒内脚本未写 marker，CLI 现在返回失败（exit1）并如实提示“游戏可能仍在运行/override已删”，不再误报成功。4.6.3 安全组合真机：overlay + F8 面板 + 暂停/继续 + text-map + eval current_scene + F9 规则同跑——OCR 同屏 `GTBox 4.6.3同屏：中文吉` / `GTBox工具 (F8)` / `故事模式` / `读取进度`；点击暂停/继续→OCR `继续游戏`/`暂停游戏`、日志 `cheat_paused=true time_scale=0.0`→`false time_scale=1.0`；`eval_result=Node2D`；`text_map_replaced=4`；override 已删、无残留、未点击游戏剧情。
- **Godot 4.6.x override.cfg 安全收尾（1.88.27/Round196）**：`godotscript` 4.6.x autoload 启动前检查已有 override.cfg：仅识别 GTBox 自己格式（两行 `[autoload]` + `GTBoxBoot="*非空路径"`）并替换遗留文件（消息注明）；任何非 GTBox override.cfg 一律拒绝启动且**不改动文件**（exit1 提示备份/移除）。真机：外来 `[application]` override → exit1 原样不变；遗留 GTBox override（指向不存在脚本）→ 自动替换、overlay OCR `GTBox 4.6.3 stale修复：中文吉`、override 运行中已删、无残留。
- **Godot 4.6.x autoload 模式（1.88.26/Round192）**：`godotscript` 新增 Godot 4.6.x 支持：外部 `override.cfg [autoload] GTBoxBoot="*<脚本绝对路径>"` + Node 版脚本（`_ready`/`_root`/`current_scene`），启动后脚本写 marker，CLI 等 marker 后自动删除临时 override.cfg；原目录已有 override.cfg 时拒绝覆盖；不改 PCK/EXE。4.6.3 温柔妹妹真机：overlay OCR `GTBoX 4.6.3：中文吉` 与标题画面同屏；F8 面板/F9 热键/结果状态/eval/dump-labels/text-map（`故事模式/读取进度`，text_map_replaced=4）全部通过；4.4.1 GoingFlat overlay 回归通过。
- **Godot 运行时桥完整说明**：[docs/godot运行时桥-使用与验收-2026-12-28.md](docs/godot运行时桥-使用与验收-2026-12-28.md)（截至 1.88.25：godotscript 全部选项、实测验收矩阵、错误路径、字体/翻译/作弊能力、已知边界与证据索引）。
- **Godot dump+text-map 译文去噪（1.88.25/Round189）**：`--text-map` 同时生成 `TEXT_MAP_VALUES`（译文集合），`--dump-labels` 采集时跳过集合中的译文值，只保留原文模板；修复 Round188 发现的 14 条（9原文+5译文）噪声。真机组合回归：中文年龄门 OCR 正常，`labels.json` **9 条仅原文**（无译文、无 cheat 面板文本），日志 `labels_dumped=4→9`、`text_map_replaced=5`、`eval_result=1.0`。边界：若某原文恰好等于另一条的译文值会被跳过；仅单机离线自有游戏；仅 Godot 4.4.1。
- **Godot 规则热键收尾 + 全功能组合回归（1.88.24/Round188）**：`--cheat-rules` 保留 F8 为面板开关，key 仅允许 F1..F7/F9..F12；`key=F8` 明确报错 exit1；重复热键提示（多规则同时触发）。全功能组合回归（`--no-overlay --text-map --dump-labels --cheat-rules --eval-gd` 同跑 GoingFlat）：中文年龄门 OCR 正常；dump 14 条（9 英文原文+5 中文译文）且无 cheat 面板文本泄漏；`eval_result=1.0`；`text_map_replaced=5`；F9 热键→`time_scale=3.0`；F8 面板与中文年龄门同屏、状态`结果:<null>`。仅单机离线自有游戏；仅 Godot 4.4.1。
- **Godot 规则热键 F1..F12（1.88.23/Round187）**：`--cheat-rules` 每条规则可选 `"key":"F1".."F12"`（仅 F1..F12，重复键不禁止）；无需打开 F8 面板，按下沿触发一次并写日志 `cheat_rule_hotkey=<键> label=<规则>`，防连发（松开复位）；面板按钮/状态 Label 仍同步显示最后结果。真机 GoingFlat：`三倍速` 规则带 F9，年龄门时不开面板按 F9 → 日志 `cheat_rule_hotkey=F9 label=三倍速 / cheat_rule_result=<null> / cheat_rule_time_scale=3.0`；随后 F8 面板 OCR `结果:<null>`。仅单机离线自有游戏；用户表达式无沙箱；仅 Godot 4.4.1。
- **Godot F8 规则结果状态 Label（1.88.22/Round186）**：`--cheat-rules` 面板底部新增状态 Label（仅规则>0时，面板高度 `136+n×40+34`）：初始 `结果: 就绪`；规则执行成功显示 `结果: <值>`（如 `结果: Control`、`结果: Engine`），目标为空/解析失败显示 `错误: 目标为空` / `错误: 解析失败`；日志 `cheat_rule_*` 不变。真机 GoingFlat 3条规则：F8 后 OCR `结果：就绪`，点击主场景类→`结果：Control`，点击引擎类→`结果：Engine`。仅单机离线自有游戏，用户表达式无沙箱；仅 Godot 4.4.1。
- **Godot F8 自定义规则按钮 `godotscript --cheat-rules`（1.88.21/Round185）**：`--cheat-rules <JSON>`（最多8条，`[{"label":"按钮名","target":"engine|scene|current_scene|autoload:Name|node:Path","expr":"GDScript表达式"}]`，label≤32字符，expr非空；自动启用 F8 面板）每条规则生成一个按钮，点击时对该 target 执行一次 Expression 并写 `cheat_rule_start/cheat_rule_result/cheat_rule_error/cheat_rule_time_scale`（目标空/解析错只记日志）；面板随规则数增高（136+n×40）。真机 GoingFlat（3条规则）：F8 后 OCR 面板含 `三倍速/引擎类/主场景类`；点击日志 `主场景类→Control`、`三倍速→time_scale=3.0`、`引擎类→Engine`。仅单机离线自有游戏，用户表达式无沙箱，作弊/修改风险自担；无内置游戏规则/内存/回滚；仅 Godot 4.4.1。
- **Godot F8 工具面板暂停/继续（1.88.20/Round184）**：`--cheat-panel` 面板新增第二个按钮“暂停游戏/继续游戏”：暂停保存当前倍率并设 `Engine.time_scale=0.0`；暂停中调速只更新待恢复倍率（`cheat_speed_pending`）；继续恢复保存/待定倍率（`cheat_paused=false time_scale=...`）。真机 GoingFlat：F8 后 OCR `时间速度×1 / 暂停游戏`；点击暂停→`继续游戏`，日志 `cheat_paused=true saved_scale=1.0 time_scale=0.0`；暂停中调速→`时间速度 ×2.0`、`cheat_speed_pending=2.0`；点击继续→`暂停游戏 / 时间速度×2.0`，日志 `cheat_paused=false time_scale=2.0`。仅单机离线自有游戏；仅时间速度/暂停按钮，无游戏专属规则/内存修改/回滚；仅 Godot 4.4.1。
- **Godot F8 工具面板 `godotscript --cheat-panel`（1.88.19/Round183）**：启用后游戏内按 `F8` 显示/隐藏最上层工具面板（CanvasLayer 260，不参与 `--text-map`/`--dump-labels` 扫描）；面板含“时间速度”按钮循环设置 `Engine.time_scale` ×1→×2→×4→×8→×0.5，日志 `cheat_panel_built/cheat_panel_visible/cheat_time_scale`。真机 GoingFlat：按 F8 前仅年龄门；按 F8 后 OCR 出现 `GTBox 工具 (F8) / 时间速度 ×1`；点击按钮后 OCR `时间速度 ×2.0`，日志 `cheat_panel_visible=true / cheat_time_scale=2.0`。仅单机离线自有游戏，作弊/修改风险自担；仅时间速度按钮，无游戏专属规则/内存修改/回滚；仅 Godot 4.4.1 实测。
- **Godot 运行时代码执行桥 `godotscript --eval-gd`（1.88.18/Round182）**：`--eval-gd <GDScript表达式> [--eval-target scene|engine|current_scene|autoload:Name|node:Path]`。启动约2秒后（`current_scene`/`node:` 目标等主场景加载，最多至8秒）用 Godot `Expression` 对目标对象执行一次，结果/错误/`time_scale` 写入 `user://gtbox_runtime.log`；解析/执行失败只记日志不崩。实测 GoingFlat：`--eval-target engine --eval-gd "set('time_scale', 2.0)"`→`eval_time_scale=2.0`；`--eval-target autoload:Game --eval-gd "get_class()"`→`eval_result=Node`；`--eval-target current_scene --eval-gd "get_class()"`→`eval_result=Control`。仅单机离线自有游戏的 G3.5 执行层底座；Expression 仅单表达式（非完整语句），不用于联机/竞技/反作弊/DRM；无 F8 UI/CheatBridge IPC；仅 Godot 4.4.1 实测。
- **Godot 标签采集/翻译工作流（1.88.17/Round181）**：`godotscript` 新增 `--dump-labels <文件>`：运行时每300ms扫描 `Label/Button/LinkButton/CheckBox/CheckButton/OptionButton` 的 `text`，累积去重、按key排序，把 JSON 模板 `{"原文":"原文"}` 写到指定 UTF-8 文件（绝对路径，自动建父目录），日志 `labels_dumped=N`；可与 `--text-map` 同时用（替换后的译文不再计入原文）。实测 GoingFlat 22秒采集到9条（加载页4+年龄门5，含 `Before/Are you 18 or older?...`）；翻译 value 后可直接作为 `--text-map`。仅采集运行中见到的白名单控件文本，不含 RichTextLabel/自绘字/i18n，<300ms 的瞬时文本可能漏采。
- **Godot 运行时文本替换 + fallback 字体注入（1.88.15/Round178）**：`godotscript` 新增 `--text-map <JSON>`（`{"原文":"译文"}`，UTF-8 对象，非空字符串）。外部脚本每 300ms 遍历场景（最多6000节点），只对 `Label/Button/LinkButton/CheckBox/CheckButton/OptionButton` 的 `text` 做精确匹配替换，并仅给被替换节点加 fallback 字体（微软雅黑+Segoe UI Emoji+SimSun-ExtB）；可在加载/换页后替换新出现的文本，日志记 `text_map_replaced=N`。实测 GoingFlat 年龄门（`--no-overlay --text-map goingflat-zh.json`，5条）：OCR 读到 `开始之前 / 你已满18岁了吗？ / Going Flat 含成人内容，请确认。 / 是的，我已满18岁`；坏JSON/空映射 exit1。边界：仅精确匹配可见 Label/Button 文本，不处理 RichTextLabel/自绘文字/文本数据库/布局裁切，未做自动翻译。
- **Godot 4 外部脚本启动桥 `godotscript`（1.88.14/Round177）**：`GTBox.exe --cli godotscript --game <exe> --check|--generate|--launch [--overlay-text 文本] [--no-overlay] [--main-scene res://...] [--force]`。不写游戏目录、不改 PCK/EXE：生成 `data\godot-script\<游戏ID>\gtbox_boot.gd`，用 `exe --script <绝对.gd>` 启动；Godot 先加载游戏 autoload，脚本第 2 帧 `change_scene_to_file` 加载 `application/run/main_scene`，并在最上层 `CanvasLayer` 叠加中文/ExtB/emoji fallback 诊断标签（SystemFont 微软雅黑 + Segoe UI Emoji + SimSun-ExtB；可用 `--overlay-text`/`--no-overlay` 控制）。实测 GoingFlat 4.4.1：autoload 正常、主场景正常、OCR 同屏读到 `GTBox运行中：中文吉` 与 `Are you 18 or older?`；日志在游戏 `user://gtbox_runtime.log`。已实测支持 Godot 4.4.x（4.4.1，`--script`）与 Godot 4.6.x（4.6.3，临时 `override.cfg [autoload]` 指向脚本绝对路径，marker 出现后自动删除 override.cfg；该版本忽略 `--script`）；其它版本默认拒绝、`--force` 仅按 `--script` 尝试。`--text-map` 已在 GoingFlat 年龄门→CONTENT NOTE→主菜单三页动态替换中文验证；当前为启动参数级运行时桥/文本与字体注入底座，不处理 RichTextLabel/自绘字/布局裁切，尚无作弊功能。
- **fontprobe 直读 Godot `.fontdata`（1.88.13/Round176）**：`GTBox.exe --cli fontprobe --font <字体.fontdata> [--text ...|--sample] [--find-fallbacks] [--json]` 会只读解包 RSCC（v2 分块 zstd）或 RSRC 资源并提取内嵌 sfnt，再按 cmap 报告覆盖/缺失；不写回 PCK/字体。实测 GoingFlat 的 `NotoSansSC.fontdata`（13,290,728B→解压 17,773,492B、内嵌 TTF 17,772,298B）：`渲染𠮷𠀀𪚥龘靐😀🎮✔` 有 4 缺 6（ExtB×3、😀🎮、✔）；默认样本缺 7，`--find-fallbacks` 给出 Segoe UI Emoji 4/7、SimSun-ExtB 3/7 等候选（仍可能需要组合，只读 cmap）。
- **Godot 中文字体现状（Round169/175 实测）**：Going Flat 4.4.1 内置 `NotoSansSC` 可显示常用中文与部分复杂字，但不含扩展B（𠮷𠀀𪚥）及 emoji/✔；A1 `override.cfg [gui] theme/custom_font` 只能指定单一字体，不能自动补齐这些字符。审计探针证明 Godot 4.4.1 运行时给字体设置 `fallbacks=[NotoColorEmoji, 系统 SimSun-ExtB]` 可补齐（Emoji 彩色、ExtB 真字形、★）；负向拉丁字体不能显示中文。该能力尚未接入产品（`--script` 探针绕过游戏主场景；A2 autoload 注入仍未成功，不产品化）。
- **Ren'Py 覆盖层**：Ren'Py 8 默认优先 Noto/Source Han 中文字体；另有可选 ExtB（SimSun-ExtB `U+20000–U+2A6DF`）、Emoji（Segoe UI Emoji `U+1F000–U+1FAFF`）、符号（Segoe UI Symbol `U+2600–U+27BF`）原因子字体区段，各自 fail-open。字体文件只在本机运行时复制到 `game\gtbox_*.ttf`，不提交仓库/不打包安装包；Windows 系统字体仅本机建议，不承诺分发权。删除覆盖层请优先 `renpyoverlay --remove`（会一并清理四类字体）。已实测字形/彩色渲染仅覆盖本机 Ren'Py 8.4.1 合成测试工程与指定字体，其它 Ren'Py 版本/平台/全码位仍需实测。
- **Unity TMP**：`xunity --install` 默认按 `--tmp-cjk-font auto` 部署 Noto/Source Han 动态回退插件（`--tmp-cjk-font none` 可关闭；运行失败 fail-open）；实测仅部分 Unity 2021.3/TMP 1.4.0 等环境，详见 release notes 与 `docs/evidence`。

## 许可

GTBox 源代码采用 **MIT License**，详见 [LICENSE](LICENSE)。Copyright © 2026 FunnyGold。

请仅翻译你合法拥有的游戏；请勿传播盗版游戏或未经授权的译文。游戏文本、图片、音频、商标等权利归原作者 / 发行方所有。使用第三方组件、翻译服务与游戏修改功能时，请同时遵守其各自的许可与条款。
