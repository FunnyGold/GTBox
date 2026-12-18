# GTBox — 游戏文本翻译 / 汉化工作台

一个本地优先、可一键还原的 Windows 游戏汉化工作台：既支持静态提取/写回，也支持运行时注入与 GTBox 自研日区启动。定位与 [MTool](https://mtool.app) 相同（给没汉化的日文/英文游戏加中文），但实现路线不同：

| | MTool | GTBox |
|---|---|---|
| 原理 | 以注入/挂钩为主 | 静态提取 → 翻译 → 写回，另有可选运行时注入/内嵌宿主；日区启动只对用户自己启动的游戏进程使用 GTBox 自带 Hook |
| 改不改游戏 | 主要在内存里改 | 写回前自动备份可一键还原；MV/MZ 等走运行时路线；日区启动不改系统区域 |
| 杀软 | 需要注入器，容易误报 | 静态路线是纯文件读写；运行时/日区启动使用 GTBox 自己的注入组件，可能被部分保护程序/杀软拦截并明确报错 |
| 源码 | 闭源（业务逻辑 V8 字节码 + NWSEAL3） | 本仓库公开（MIT） |
| 云服务 | 强制账号 / 额度 / 会员 | 自带引擎，用自己的 API Key |
| 修改器 | 有（变量、无敌、穿墙…） | 有（存档编辑 + 作弊插件，同样不注入进程） |

> MTool 的逆向分析（REA / Ghidra 证据）保存在作者本地，未随仓库发布。

---

## 界面（2026-12 从零重构）

- 默认且唯一主窗口是新的 `ConstructivistShellWindow`（构成主义/包豪斯纸墨语言：墨色侧栏、红 GT 块、01–05 编号导航、直角粗墨边）。旧 `MainWindow.xaml`、旧 `HostOverlayWindow` 与旧 `MapPopupWindow` 已从工作区删除，仅在 Git 历史保留。
- 六个主页面：01 游戏库（搜索/状态筛选/真实进度卡片、自定义标签库/筛选、扫描文件夹进度条与取消、方形“更多”菜单：打标签… / 日区启动 / 删除仅移库）、02 翻译中心（四筛选+计数、搜索、译文行可直接改并失焦保存、进度卡、漏翻检查）、03 术语表（本游戏/通用、编辑、批量启用停用/锁定解锁/删除、导入导出/冲突/替换旧译法）、04 工具箱（外部文件、存档修改+作弊插件、PCK 工具、Unity 汉化包、原生内存、译文清洗全部真实页签）、05 设置（翻译引擎/运行参数/数据与备份/外观与字体/本地服务五分区）、06 更新与关于。
- 运行时覆盖层为新 `ConstructivistHostOverlayWindow`：Electron、Native、Runtime 三处宿主均使用它；含悬浮 GT 按钮（拖动/吸附/位置持久化/透明度/大小/自动淡出/隐藏按钮保留热键/自定义热键）、运行/状态/修改/日志/地图页、实时动作与状态、MV/MZ 快速修改器、地图网格摘要+事件筛选+坐标传送、04E 独立小地图浮窗、04K 首用引导。支持 `Ctrl+K`（或侧栏“命令面板”按钮）打开命令面板。
- 验证：最新 selftest **1325/1325**（Debug）/安装版隔离 selftest exit 0（1324/1324）；游戏库 UIA 验收 25/0/0 为跨两次实跑聚合；自研日区启动六项探针（原生 x64/x86、.NET Framework 4.8 x64/x86、.NET 8 x64/x86）全部通过，托管目标为实验性。详见 `docs\P0真机验收-2026-12-16.md` 与 `docs\证据`/`docs\evidence` 下最新报告。
- 控制入口：无参数启动新 Shell；`--new-frontend` 同；`--new-overlay-runtime-preview` 启动新覆盖层演示冒烟（env `GTBOX_NEW_OVERLAY_OPEN=1` 展开，`GTBOX_NEW_OVERLAY_TAB=run|state|cheat|log|map`，`GTBOX_NEW_OVERLAY_MAP_FILTER=0..4`，`GTBOX_NEW_OVERLAY_MINIMAP=1`，`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`）。

---

## 功能

- **多语言游戏**：翻译中心可按「源语言」筛选（日语/英语/中文…），批量翻译只翻指定语言；重复原文一键扫描并补齐译文
- **Godot .pck 原生读写**：v1/v2/v3 全支持，解包 → 翻译 → 打包，实测能与原包逐字节一致
- **本机翻译服务**：`127.0.0.1` 上的 HTTP 端点（`/translate`、`/v1/chat/completions`），可直接接 XUnity.AutoTranslator，让 Unity 游戏也能用 GTBox 翻译
- **外部文件翻译**：任何引擎只要能用外部工具导出 CSV/TSV/JSON/JSONL/PO/TXT，就能用 GTBox 翻完再导回（RM2K/2K3、Unity、Godot、SRPG Studio 都走这条路）
- **可撤销**：每次写回前自动备份，可一键还原；还能导出「便携还原包」zip，把游戏拷到别的电脑也能恢复原版
- **界面全部自绘**：标题栏、按钮、下拉框、复选框、输入框、滚动条、列表、表格、分组、右键菜单、提示、进度条、对话框，均无系统原生外观

**引擎识别（拖入 Game.exe 即自动判断）**

| 引擎 | 识别 | 提取 | 回写 |
|---|---|---|---|
| RPG Maker MV / MZ | ✅ | ✅ 对白/选项/角色/道具/技能/系统用语 | ✅ |
| Ren'Py | ✅ | ✅ 对白/选项（散装 `.rpy`；`.rpyc` 只读扫描，v1.63） | ✅ |
| TyranoBuilder / TyranoScript | ✅ | ✅ `data/scenario/*.ks` | ✅ |
| Kirikiri 2 / Z | ✅ | ✅ `.xp3` 内 `.ks` + 散装 `.ks` | ✅ 重打包（未修改条目字节级保留） |
| RPG Maker XP / VX / VX Ace | ✅ | ✅ 对白/选项/角色/道具/技能/系统用语（Ruby Marshal） | ✅ 字节级回写 |
| WOLF RPG Editor | ✅ | ✅ 只读（`Data.wolf` / `.dat`） | — |
| **Twine / SugarCube**（单文件 `.html`） | ✅ | ✅ passage 文案 + story JS 字符串 | ✅ 整份重写（v1.69） |
| **Electron**（`resources/app.asar`） | ✅ | ✅ `game/**/*.json`（跳过 i18n） | ✅ 重打包 asar · ✅ 外挂字幕（v1.68，不改文件） |
| **Godot**（`.pck` / exe 内嵌） | ✅ | ✅ `.scn/.res`、`.json/.csv/.txt`（跳过 i18n） | ✅ 文本条目重打包 + `.scn/.res` 定长替换（v1.62） |
| **Unity**（`*.unity3d` / `*.bundle` / `*.assets`） | ✅ | ⚠️ 实验性：只扫到 UI 文案/标签，正文常拿不到 | — 只读 |
| SRPG / RM2000-2003 | ✅ 识别 | — | — |
| 通用文本 | ✅ 兜底 | ✅ JSON/TXT/CSV/KS | JSON/TXT |

**翻译**

- 引擎：OpenAI 兼容接口（DeepSeek / OpenAI / Ollama…）、MyMemory（免费免密钥）、DeepL、LibreTranslate、Google、本地回显（离线测试）
- 批量 + 并发 + 失败重试 + 断点续翻
- 上下文翻译：可选「关闭 / 同一事件 / 整张地图」，按游戏内顺序合并送翻，保持人称与语气；整图模式批次更大、失败自动二分重试
- **只翻当前地图 / 连翻 / 翻到地图尾 / 翻译队列**（按游戏分组可折叠、组内上下移/置顶置底/拖拽排序、双击重命名、右键复制/停用/删除、执行历史可按游戏筛选并双击重跑）：地图下拉（默认取最近存档里的当前地图），可只翻一张、连翻 2/3/5/10 张、翻到地图尾，或把多组地图加入队列（翻译 / 回写两种任务、可跨游戏，队列持久化，可设"队列结束后自动回写"）；回写还能"只回写这张地图"
- 译文缓存（相同原文只翻一次，不重复花额度）
- 术语表（人名/地名强制译法，翻译前替换占位符，避免同一名字三种写法）
- 导出 JSON / CSV 给人工或 AI 校对，导入后继续回写

**安全**

- 回写前自动备份，列表里一键还原
- 原文已变化的条目自动跳过（避免游戏更新后把文件改成混合状态）
- 只读文件自动去只读；JSON 结构原样保留（不重排键、不改变缩进风格）
- RGSS（XP/VX/Ace）：**只替换字符串的长度前缀和内容**，其余字节（类名、ivar、链接、编码标记）一个字节都不动；尾部解析不完整的文件直接拒绝回写
- MV/MZ 可改用「运行时覆盖」：只生成 `GTBoxTranslations.json` + 一个只读插件，**不动 data**

**其它**

- 游戏库：封面/引擎徽标/最近启动，拖拽添加，目录扫描
- 存档备份与恢复（按游戏、带时间戳）
- 字体修复（MV/MZ）：检查游戏字体缺不缺中文字形，可换成指定字体并调字号，只放一个只读插件、随时还原
- **修改器**：MV/MZ/RGSS 存档编辑（金钱/等级/道具/开关/变量/坐标，带搜索/快捷填充、备份历史、写前备份可还原）+ MV/MZ 作弊插件 + VX Ace 作弊脚本（无敌/穿墙/不遇敌/加速 + 游戏内面板：金钱/恢复/传送/开关变量/道具技能；MV/MZ 用 js/plugins；XP/VX/VX Ace 用 Game.ini 指向扩展脚本（支持 Game.rgssad / Game.rgss2a / Game.rgss3a 加密包），均可一键卸载；已在真实 MV 与 VX Ace 游戏里验证）
- 命令行：`gtbox-cli` 支持 34 个子命令（extract / audit / translate / apply / restore / export / import / info / update / diag / rpa / marshal / font / lz / save / cheat / scripts / archive / external / pck / godotoverlay / renpyoverlay / embedcalib / clean / procscan / backup / project / assess / library / serve / overlay / xunity / xunity-serve / inject），可脚本化批量处理

**实测**：在真实商业游戏 *Fox Girls Never Play Dirty!*（RPG Maker MV）上提取 **85 441 条**文本（406 个 JSON，4.6 秒），
全量回写 85 441 处到 363 个文件（6.8 秒），回写后 JSON 仍合法、一键还原 0 残留。细节见 [`docs/自测报告.md`](docs/自测报告.md)。

---

## 快速开始

1. 解压 `GTBox-1.85.34-win-x64.zip`，双击 `GTBox.exe`
2. 把游戏的 `Game.exe`（或整个游戏文件夹）拖进窗口
3. 「翻译中心」→ 选目标语言与引擎 → 点流程条第 1 步「提取」
4. 先用「MyMemory（免费）」试翻看效果，满意后到「设置」填 DeepSeek API Key，换引擎全量翻译
5. **导出 JSON** 备份一份译文 → 点流程条第 3 步「回写」（会自动备份原文件）
6. 进游戏看效果；不行就「还原最近备份」

详细步骤与常见问题：见 [`docs/使用说明.md`](docs/使用说明.md)；实现细节见 [`docs/架构与实现.md`](docs/架构与实现.md)；测试记录见 [`docs/自测报告.md`](docs/自测报告.md)。

---

## 命令行

```powershell
gtbox-cli info      --game "D:\Games\MyGame"
gtbox-cli extract   --game "D:\Games\MyGame"
gtbox-cli translate --game "D:\Games\MyGame" --provider openai --from ja --to zh-CN --limit 200
gtbox-cli apply     --game "D:\Games\MyGame"
gtbox-cli restore   --game "D:\Games\MyGame"
gtbox-cli export    --game "D:\Games\MyGame" --out .\译文.json
gtbox-cli import    --game "D:\Games\MyGame" --in .\译文.json
```

`--provider`：`openai` / `mymemory` / `deepl` / `libretranslate` / `google` / `echo`。

全部 34 个子命令（`Cli.cs` 的 switch、`--cli help` 与下表一致）：

| 分类 | 子命令 |
|---|---|
| 主流程 | `extract` / `audit` / `translate` / `apply` / `restore` / `export` / `import` / `info` |
| 格式工具 | `rpa` / `marshal` / `font` / `lz` / `save` / `scripts` / `archive` / `pck` |
| 作弊与运行时 | `cheat` / `godotoverlay` / `renpyoverlay` / `embedcalib` / `overlay` / `xunity` / `xunity-serve` / `inject` |
| 维护与库 | `update --check` / `diag` / `clean` / `procscan` / `backup` / `project` / `assess` / `library` / `serve` / `external` |

`--cli help` 现在列出全部 34 个子命令（按主流程 / 格式工具 / 作弊与运行时 / 维护与库分组），每个子命令不带参数运行仍会打印各自的「用法：」提示。`external` 的列参数是 `--source-col` / `--target-col`（帮助里已同步修正）。

---

## 构建

需要 .NET 10 SDK（Windows 10+）。

```powershell
dotnet build GTBox.slnx
dotnet run --project src\GTBox.App          # 开发运行
.\publish.ps1                               # 发布自包含单文件 + zip 到 dist\
```

自测（不需要联网，不写注册表）：

```powershell
src\GTBox.App\bin\Debug\net10.0-windows\GTBox.exe --selftest   # 报告写到 data\logs\ 与 selftest.log
src\GTBox.App\bin\Debug\net10.0-windows\GTBox.exe --uidump     # 导出界面可视化树，用于无截图环境验证
```

---

## 目录

```
GTBox/
├─ src/GTBox.Core/            引擎适配、翻译管线、存储、备份（无 UI 依赖）
│  ├─ Engines/                MvMz / Renpy / Tyrano / Kirikiri / Generic / 只读扫描
│  ├─ Translation/            各家翻译引擎、缓存、术语表、导出导入
│  ├─ Storage/                游戏库、项目、备份
│  └─ CommandLine/            gtbox-cli 的实现
├─ src/GTBox.App/             WPF 界面（NET 10 + 自绘深色主题）
├─ src/GTBox.Cli/             控制台宿主 gtbox-cli.exe
├─ tests/fixtures/DemoMv/     一个可用的 MV 假游戏（自测/演示）
├─ docs/                      使用说明、架构、自测报告
└─ publish.ps1                一键发布
```

---

## 已知限制

- **WOLF 只能导出、不能回写**：`Data.wolf` / `.dat` 的写回需要 WOLF 自己的数据结构，尚未实现。
- **RGSS 的归档（`.rgssad` / `.rgss2a` / `.rgss3a`）已能读写**：`gtbox-cli archive --file Game.rgss3a [--list] [--unpack 目录]`、`--pack 目录 --out …`（v1/v2/v3 都支持，只做格式转换）；主流程仍按解包后的 `Data/*.rxdata|.rvdata|.rvdata2` 提取与回写。
- **XP/VX 的编码**：数据是 Shift-JIS / GBK 字节串，GTBox 按文件自动识别编码后回写；中文里目标编码表示不了的字会跳过该条并提示（不会写坏文件）。Ace 是 UTF-8，没有这个问题。
- **Kirikiri 的 `.xp3` 已能解包与重打包**，但：加密条目（`0x80000000` 标志）需要该游戏的解密方案，目前会跳过；重打包属于实验性功能，**务必保留原归档备份**（回写前会自动备份）。
- **Unity 只读**（实验性字符串扫描，IL2CPP 剧情拿不到）；**RM2000-2003 / SRPG Studio 未实现文本层**（走「外部文件」流程）。Godot 已能提取与回写（见上表）。
- **MV/MZ 的 `note` 字段（插件元数据）默认不提取**，可在 `ExtractionOptions.IncludeNotes` 打开；误翻可能影响插件行为，建议只在确认后开启。
- 大游戏（上万条）首次提取会占用较多内存（JSON 全量解析），已做行虚拟化，列表默认只显示 3000 条。
- 本工具能修字体：MV/MZ 可检查缺字并替换字体/调字号（见「设置 → MV/MZ 字体修复」）；woff/woff2 压缩字体无法离线判断字形覆盖，会提示"未知"。

## 许可

仅供个人学习与自用汉化。**请勿用于传播盗版游戏或商业用途**；翻译文本的版权归原游戏作者/发行方所有。

---

## 运行参数默认值（安装即生效）

| 参数 | 默认 |
|---|---|
| 并发请求 | 8 |
| 请求超时 | 120 秒 |
| 最大输出 tokens | 2048（OpenAI 兼容预设是 1024） |
| 每批条数 | 1（一行一个请求，最稳；想快改成 0/自动 或 8–20） |
| 每批字符上限 | 0（跟随引擎预设：OpenAI 兼容 12000、MyMemory 450；填 0 时按 2000 兜底） |

「整包翻译」按数据文件成批，不受「每批条数」限制。

## 下载

- 安装版（推荐，支持自动更新）：[GTBox-1.85.34-Setup.exe](https://github.com/FunnyGold/GTBox/releases/latest)
- 绿色版（解压即用，不自动升级）：[GTBox-1.85.34-win-x64.zip](https://github.com/FunnyGold/GTBox/releases/latest)

安装版会自己检查更新：启动 3 秒后静默比对 `gtbox-update.json`，发现新版弹窗显示说明，
一键下载 → SHA-256 校验 → 静默升级 → 自动重启。绿色版只会打开下载页，不会偷偷装到别处。

## 说明

本仓库包含全部源码（MIT 协议）；Release 里另有安装包、绿色版和更新清单。
更新清单格式见 Release 资产 `gtbox-update.json`（version / url / sha256 / size / notes / page）。

## 开发者/接手必读

- [交接文档](docs/交接文档.md) —— 发版流程、引擎矩阵、已踩过的坑、Godot / Electron 待办方案
- [架构与实现](docs/架构与实现.md)
- [自测报告](docs/自测报告.md)
