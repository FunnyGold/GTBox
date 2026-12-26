# R123 新导入游戏实测：Ren'Py 与加密 Godot（2026-12-26）

> 范围：按用户“在 E:\Other\Game\F95Zon 导入了新的游戏，有空测试一下”的委托，仅测以下三个新导入候选：**SRankBreeder-6.5-win（Ren'Py）**、**[SLG.官中] 借金天国（Godot）**、**HakoniwaHaremColony 1.0.1（Godot）**。使用 `H:\Game\Other\GTBox\gtbox-cli.exe`，FileVersion **1.87.87.0**，ProductVersion **1.87.87+66d185ee7a7e5246e8444303f4badab83460fb8c**。不测魔女的侵袭；不改产品源码；不 commit/push；不写真实 H 数据。
>
> **安全做法**：三个游戏完整复制到审计区，所有 `info/extract/overlay --check/build` 只对副本运行；`GTBOX_DATA_DIR/APPDATA/LOCALAPPDATA/TEMP/TMP` 指向审计隔离目录。`extract` 会把 `.gtbproj` 写到游戏根，因此没有对原目录运行任何提取命令。原目录只做读取、列目录、复制与前后元数据核对。
>
> **本轮只完成识别、提取、覆盖层检查与一次 `--build` 尝试；没有启动任何游戏、没有注入到画面、没有 OCR、没有翻译/译文质量结论。** 三个样本均未取得“当前 1.87.87 中文实际显示”的正证；不能把历史 Godot/Ren'Py 覆盖层报告或本次 extract 数当作注入成功。

## 结论先行

1. **SRankBreeder 提取成功（Ren'Py）**：`info` 识别 Ren'Py（可提取/可回写）；`extract` **exit 0**，2.5 秒，扫 42 个脚本，提取 **10,828 条**：`message` 10,145、`runtime` 377、`ui` 306、`choice` 0。保存前合并 67 条 `_()/__()` 标记 UI 重复；保存项目里有 99 个重复原文组、额外 166 次重复，去重原文 **10,662**。项目源语言字段为 `en`；所有 10,828 条都含 ASCII 拉丁字母，CJK/Hangul/Kana 命中均为 0 → **抽取到的是英文源文，不是已译中文**。但游戏自身 `game/tl/` **已带 `schinese` 与 `korean` 两个语言包（各 40 个文件、各 20 个 `.rpy` + 20 个 `.rpyc`）**，说明这是“英文源可提取、游戏已有内置中文语言包”的样本，不是纯无中文样本；本轮没有核对内置中文的翻译完整度，也没有验证能否用 GTBox 覆盖它。
2. **借金天国：Godot 识别成功，但提取在加密 PCK 文件表处失败**：`extract` **exit 2**，0.5 秒，CLI 明确报 `借金天国.pck` **文件表加密（导出密钥）**，GTBox 无密钥，不生成文本/项目文件。`godotoverlay --check` 另报该构建**不支持 `--main-pack` 覆盖（导出禁用路径覆盖）**。原目录本已有 `.gtbox/cache/translation-cache.json`（2,545,616 字节，20,000 条，17,598 条值含中文），测试前后字节一致；它是缓存，不是 `.gtbproj`，`info` 仍显示“尚未提取”，不能当作本轮提取结果。
3. **HakoniwaHaremColony：同样被加密 PCK 文件表挡住**：`info` 识别 Godot；`extract` **exit 2**，0.5 秒，`harem-colony.pck` 文件表加密，无文本/无项目。`godotoverlay --check` 同样报**不支持 `--main-pack`**。外置 `readme_zh_cn.txt`、`manual_zh_cn.html`、简繁图片等证明分发物带官方中文说明/素材，但包内是否内嵌中文、覆盖多少、能否切换，**无法从未解密的 PCK 核验**。
4. **额外发现（可复现的 CLI 产品缺口，未修源码）**：SRankBreeder `extract` 成功并在副本根写出 `srankbreeder.zh-CN.gtbproj` 后，同一 GTBOX_DATA_DIR/APPDATA/TEMP 下运行 `renpyoverlay --game <副本> --check` 仍显示“**项目：还没提取**”；`--build --lang auto` **exit 1**，输出“**还没有项目：先跑一次 extract。**”，未生成 `game\gtbox_translations.rpy`。源码中该命令手工构造 `GameEntry` 却未调用 `ProjectStore.RegisterGame/RegisterGameRoot`，随后 `ProjectStore.Load(game.Id)` 的 `PathFor` 落回 legacy `data\projects\<id>.project.json`，找不到游戏根 `.gtbproj`。这是**独立 CLI 的工程解析问题**，不等于覆盖层写入/渲染本身失败；GUI 内嵌宿主是否同样受影响未测。

## 隔离副本与原件不变核对

审计根：`H:\File\DeepSeek\gtbox-audit-20261224\r123-newgames\godot-renpy`。三份完整复制均保留（只作测试副本，不是交付给用户的游戏安装）：

| 样本 | 原目录（只读） | 审计副本 | 文件数 | 字节数 |
|---|---|---|---|---:|
| SRankBreeder-6.5-win | `E:\Other\Game\F95Zon\VN\[VN] SRankBreeder-6.5-win` | `copies\srankbreeder` | 4,548 | 3,236,127,306 |
| [SLG.官中] 借金天国 | `E:\Other\Game\F95Zon\SLG\[SLG.官中] 借金天国` | `copies\jiejin` | 17 | 2,511,141,545 |
| HakoniwaHaremColony 1.0.1 | `E:\Other\Game\F95Zon\GoDot\HakoniwaHaremColony 1.0.1` | `copies\hakoniwa` | 46 | 3,263,172,828 |

- `robocopy /E /COPY:DAT /DCOPY:DAT /MT:16` 三份并行复制；副本文件数/字节数与原目录完全一致。`copies\jiejin\.gtbox\cache\translation-cache.json` 存在且哈希同原件。
- 测试后重新枚举原目录：SRankBreeder 4,548 文件/3,236,127,306 字节；借金天国 17 文件/2,511,141,545 字节；Hakoniwa 46 文件/3,263,172,828 字节。**文件数、总字节、顶层名称/大小/mtime、借金天国缓存 SHA-256 与测试前完全一致**。证据：`tools/compat-other-games-r123/godot-renpy/snapshots/originals-pre.json` 与 `originals-post.json`。
- 隔离环境：每个提取/覆盖层测试独立 `env\<run>\{data,appdata,temp}`；运行后 `env\extract-srankbreeder\data\projects` 无内建工程文件，只有 `data\logs` 一行日志（70 字节），成功提取的业务工程仅在副本根 `srankbreeder.zh-CN.gtbproj`（按产品 Round106 外置权威源设计）。
- 我们仅启动 `gtbox-cli.exe` 同步命令，命令结束后按确切进程名检查无残留；未启动三个游戏的 exe，未发现/未杀用户进程。未编辑任何源码或真实 H 数据。

## 实测矩阵

| 游戏 | `info`（引擎/能力/初始项目） | `extract`（隔离副本） | 提取总数与类型/源语言 | 覆盖/噪声/缺口观察 | 注入/运行进度（严格） |
|---|---|---|---|---|---|
| **SRankBreeder-6.5-win** | exit 0；Ren'Py（`renpy`）可提取=True/可回写=True；“game/*.rpy 对白与选项”；项目尚未提取 | **exit 0**，2.5s；42 脚本；警告仅“已合并 67 条重复句” | **10,828**：message 10,145 / runtime 377 / ui 306 / choice 0；直接 `.rpy` 源 10,522 + `rpyc|` 标记 UI 306。项目唯一原文 10,662；`SourceLang=en`，全含拉丁字母、无 CJK/韩/假名 → 英文源 | 42 是非 `tl` 脚本（总 `.rpy` 82 = 42 + 40 个语言包 `.rpy`）。无 `.rpa` 归档，只有松散 `.rpy/.rpyc`。含开发者测试 label 对话、HUD 变量/按键/结束语等非剧情项；`choice=0` 与非 tl 源中 0 个 `menu:` 块一致，但动态/自定义选项未证明。已有 `tl\schinese`、`tl\korean` | **未到画面**。只读 `renpyoverlay --check` → 未安装，语言块 korean、schinese；`--build --lang auto` 尝试 **exit 1**“还没有项目：先跑一次 extract”（见产品发现），未生成覆盖层。未 seed 译文、未 apply 写入游戏、未启动、未 OCR |
| **[SLG.官中] 借金天国** | exit 0；Godot（`godot`）可提取=True/可回写=True；“.pck / exe 内嵌 pck…”；项目尚未提取 | **exit 2**，0.5s；“找到了 Godot 数据包，但读不了…文件表是加密的…GTBox 没有密钥…”；未写入项目 | **0 条/无项目**。无法枚举类型/语言/重复。独立读头：`借金天国.pck` 2,427,509,628B，magic GDPC、pack v3、Godot 4.6.3、flags=3（目录加密位）；exe 81,036,288B | 目录标签“官中”，`licenses/fonts/zh` 等有简繁资源；`はじめに.txt` 是日文原始下载说明。原 `.gtbox/cache/translation-cache.json` 测试前已存在：20,000 条、17,598 条值含中文、2.5MB，hash `bb86f618…`；不能算项目提取/内核文本证据 | **未到提取物/注入**。`godotoverlay --check`：支持 `--main-pack`=**否**，覆盖包未生成，安全运行副本未生成。未尝试 `--run-copy`、未启动 exe、未 OCR |
| **HakoniwaHaremColony 1.0.1** | exit 0；Godot（`godot`）可提取=True/可回写=True；项目尚未提取 | **exit 2**，0.5s；`harem-colony.pck` 文件表加密；未写入项目 | **0 条/无项目**。独立读头：`harem-colony.pck` 3,165,505,571B，magic GDPC、pack v4、Godot 4.7.1、flags=3（目录加密位）；exe 82,470,400B | 外置 `readme_zh_cn.txt`/`readme_zh_tw.txt`、`manual_zh_cn.html`/`manual_zh_tw.html`、manual 简繁图、Noto Sans SC/TC 许可 → 发行包带官方中文；游戏正文是否已中文化、翻译覆盖率与可切换性均因加密无法验证 | **未到提取物/注入**。`godotoverlay --check`：支持 `--main-pack`=**否**，未生成覆盖包/安全运行副本；未启动 exe、未 OCR |

## 1. SRankBreeder-6.5-win（Ren'Py，英文源 + 已携带中文语言包）

### 识别与提取

- `info` exit 0：`引擎：Ren'Py（renpy）  可提取=True  可回写=True`、`能力：支持提取与回写`、`说明：game/*.rpy 对白与选项`、`项目：尚未提取`；保存目录“未找到”（stateless CLI 正常提示，不应当作游戏没有存档）。
- 副本结构：`SRankBreeder.exe` 88,576B、`SRankBreeder.py`、`game/ lib/ renpy/`；`game` 有 `.rpy` 82 + `.rpyc` 82，无 `.rpa`/`.rpi`。`definitions/`、`scripts/`、`screens.rpy` 等是英文源；`game/tl` 是 korean/schinese 两个各 40 文件的语言包（各含 20 `.rpy`+20 `.rpyc`），`schinese` 约 3.1MB（含 `python_strings.rpy` 261,264B、`common.rpy` 24,476B、`options.rpy` 889B 等）。
- `extract`（默认 `--from en`）exit 0，2.5s：`扫描 42 个脚本，提取 10828 条对白/选项`、`已合并 67 条重复句（Ren'Py 覆盖层按字符串匹配，同一句只翻一次就能覆盖所有出现位置）`。42 个文件全部成功，无单文件解析失败告警。

### 项目统计（保存产物实测）

- 工程：`srankbreeder.zh-CN.gtbproj`，**3,978,418 字节**，`Format=gtbox-translation`、`FormatVersion=1`、`EngineId=renpy`、`GameId=71125341899702d8d6c19c36d6b9fd45`、`SourceLang=en`、`TargetLang=zh-CN`、`Revision=1`；`Translated=0`、`Excluded=0`、`Failed=0`（全部待译，不是已翻译工程）。SHA-256：`926141ed6f110053b06a26b0cc307a0686fe010f5a009e05418e20346757d2b1`。
- 类型：**message 10,145；runtime 377；ui 306；choice 0**。保存产物按来源标记：直接 `.rpy` 源 10,522 条、`rpyc|` 标记（实际来自松散 `.rpy` 的 `_()/__()` 字符串）306 条。`rpyc|` 是覆盖层/去重命名约定，不代表本样本走了 rpyc 反编译。
- 脚本贡献：六个主线章节共 **9,792 条（约 90.4%）**：Chapter4 1,956、Chapter2 1,912、Chapter3 1,848、Chapter6 1,557、Chapter5 1,416、Chapter1 1,103；其余 1,036 来自 definitions/screens 等。`runtime` 主要来自 `game/screens.rpy`（text 静态字面量/`renpy.input`），`ui` 来自 `screens.rpy`、`options.rpy`、`gallery*.rpy`、`free_build.rpy` 等 `_()/__()` 字符串。
- 重复：保存前合并 67 条标记 UI 重复（由日志+保存总数推得合并前 10,895 条候选）；保存后仍 **99 组重复、额外 166 次**（`uniqueExact=10,662`，去首尾空白后同值）。直接源 10,522 条中唯一 10,376、重复额外 146 次；最高频 `Understood.`×8、`LOCKED`×7、`Yes.`×7、`Pov Change`×6、`Pool: OPEN.`×6、`Neto.`×6。这些多数是不同位置重复对白/状态 UI，不等同错误重复，但 Ren'Py 按字符串覆盖时同文案一次即可。
- 源语言/字符风险：`hasAsciiLetter=10,828`，`hasCjk=0`、`hasHangul=0`、`hasKana=0` → 现抽源文是英文。271 条首尾含空白（保存未 trim）、260 条含 `\n/\r/\t` 等反斜杠转义、752 条带 Ren'Py `{color}`/`[var]` 样式或插值标记、1 条含 printf 风格占位 → 译时需保护标签/占位/转义和空白；本轮未做翻译或回写，不能声称占位格式已验证。`text` 字段是全 10,828 条原文，不是独立句数。

### 明显噪声、边界与不能下的结论

- **死代码/开发测试文案混入**：`game/script.rpy` 的 `label test_body_progress:` 在 `if not config.developer: return` 下，含两句测试指示 “Smoke test seeded. Click BODY PROGRESS on Angelie's status (pink).” 与 “Then close, switch POV to Neto, and verify Neto's body shows blue.”；二者均进项目并被标为 `message`。这说明 10,145 条 message 不能直接当 10,145 条玩家可见剧情句；未测该 label 是否由快捷键可达。
- `runtime` 377 条混有真 UI 与状态/技术片段：例如 `END OF CHAPTER 1`、`Thank you for playing.`、`Click a dress to see it full size` 是可见文案；`v[config.version]`、`[skip_speed_display]ms`、`Shift+A` 是带插值/单位/键名的非纯正文，不应原样当独立剧情翻译。
- `ui` 306 条是 `_()/__()` 标记字符串（如 `S Rank Breeder`、`History`、`Skip`、`Auto`、`Save`、`Q.Save`、`Prefs`，以及 gallery 的 `_()` 文本）；并不等于全部自定义 screen 文本：源码内 `text`/`textbutton`/`label` 静态字面量走 runtime（377），而 f-string/变量/动态拼接、`text` 的非行首或复杂表达式、图片字、字体字形、音频字幕等不在本次证明范围。没有 OCR/逐屏对照，故“已提取全部玩家可见文字”未验证。
- `choice=0`：非 `tl` 源文件 grep `^\s*menu(?:\s+\w+)?\s*:` 命中 0 个；这不是明显的 menu 选项漏提信号，但自定义 screen/动态 `renpy.display_menu` 等未作全面排除（只证明当前源没有常规 `menu:` 块）。
- 当前 1.87.87 对已带 `tl\schinese` 的游戏会用哪个语言块/会不会与内置中文冲突未测。`renpyoverlay --check` 只列语言块 `korean、schinese`；`--lang auto` 按目标 zh-CN 通常会匹配 schinese（历史文档/源码说明），但这只是推断，本轮未走通 build，更未启动确认 config.language/中文显示。

### 运行/注入到哪步

- 到 `renpyoverlay --check`（只读）和 `renpyoverlay --build --lang auto`（在副本上的尝试）为止。**没有**修改副本项目译文、没有生成 `game\gtbox_translations.rpy`、没有执行 `apply`/`restore`/启动 exe、没有注入/截图/OCR。`--build` 因找不到工程直接退出，未进入覆盖层写入逻辑。
- 历史能力（仅背景，不是本样本正证）：`docs/RenPy运行时翻译覆盖层-2026-12-14.md`、`docs/按游戏校准与RenPy多语言-2026-12-14.md` 记载机制为 Ren'Py `translate <lang> strings` + 运行时 say/menu 字典，只替换字符串、受自定义 screen/动态文本/图片字限制；旧样本标题/菜单 OCR 成功不能算到 SRankBreeder 或 1.87.87 头上。

## 2. [SLG.官中] 借金天国（Godot，PCK 文件表加密）

- `info` exit 0：Godot（`godot`），可提取=True/可回写=True，说明 `.pck / exe 内嵌 pck：文本条目可重打包，.scn/.res 仅在不超长时原位替换`，项目尚未提取，存档目录未找到。副本有 `借金天国.exe` 81,036,288B、`借金天国.pck` 2,427,509,628B、`licenses/`、`はじめに.txt`、隐藏 `.gtbox/`。
- `extract` **exit 2**，0.5s。完整关键日志：
  - `正在提取：jiejin（Godot）`
  - `没有可读的 Godot 数据包`
  - `! ⚠ 找到了 Godot 数据包，但读不了：借金天国.pck：这个 pck 的文件表是加密的（导出时用了加密密钥）。GTBox 没有密钥，读不了里面的文件列表；只有游戏作者能提供。这不是格式版本问题，是作者主动加密。`
  - `没有提取到文本：未写入项目文件。`
- 独立读 PCK 前 40 字节：magic `GDPC`；`pack_format_version=3`；Godot 版本字段 4.6.3；`flags=3`，其中 bit0（`PackDirEncrypted=1`）置位。源码 `src/GTBox.Core/Saves/GodotPck.cs:120-131` 在 flags 检查处直接抛出上述“文件表加密”错误，因此 CLI 在读出任何条目路径前失败；0 条不是“游戏没有文本”，而是**读不了包**。exe 也可能正常嵌入 bootstrap，但 CLI 选中并可读头的是独立加密 PCK，错误明确，不应当作引擎识别失败。
- **原已存在的 `.gtbox/cache/translation-cache.json`**：原件测试前 2,545,616 字节，SHA-256 `BB86F618677415E78D91C9F826ED3A23376496C6131EEED8F13D0B2F299E2C7B`，mtime `2026-12-26T03:33:22.3098194Z`。解析为单层 map：**20,000 条，17,598 条值含中文，无空值，值长 1..466**；开头样例为“费舍尔之家”“房子凉亭”“房屋礼拜堂”“塔楼”等，像是先前工具留下的译文缓存。它不具 `.gtbproj` 格式签名、不在 `data\projects`、CLI `info` 仍显示“尚未提取”；本轮未写/未删它，原件与副本 hash 相同。是否来自旧版 GTBox/界面机翻未考证；**不能把该缓存或其中的中文当成本轮 1.87.87 的提取/注入正证**。
- **覆盖层门禁**：`godotoverlay --game <副本> --check` exit 0：`这个构建支持 --main-pack 覆盖：否（导出时禁用了路径覆盖）`、`覆盖包状态：未生成`、`安全运行副本：未生成`。这是独立于“文件表加密”的第二个限制：即使以后拿到可读 PCK，官方 `--main-pack` 路径对当前导出构建也会被拒；源码/历史文档所述替代路径 `--run-copy`（仅安全纯文本+i18n）**本轮未尝试**，且它仍先依赖可读项目，不能承诺对本样本可行。未启动、未 OCR；在 `extract` 阶段即失败，没有到译文/注入步骤。

## 3. HakoniwaHaremColony 1.0.1（Godot，PCK 文件表加密，外置官中说明）

- `info` exit 0：Godot（`godot`），可提取=True/可回写=True，项目尚未提取，存档目录未找到。副本 46 文件/3,263,172,828B：`harem-colony.exe` 82,470,400B、`harem-colony.pck` 3,165,505,571B、`x86_64/`（D3D12 运行库）、`licenses/`、`manual/`、`manual_en/ja/zh_cn/zh_tw.html`、`readme_en/ja/zh_cn/zh_tw.txt`、manual 的简繁/英/日图。
- `extract` **exit 2**，0.5s。同样四行结构，PCK 文件名换为 `harem-colony.pck`，错误同为“这个 pck 的文件表是加密的（导出时用了加密密钥）…只有游戏作者能提供…不是格式版本问题，是作者主动加密。” → `没有提取到文本：未写入项目文件。`
- 独立读头：magic `GDPC`；`pack_format_version=4`；Godot 4.7.1；`flags=3`（bit0 加密目录位置位）。该 PCK 大小约 2.95GiB（3,165,505,571 字节），但文件表读不了，未尝试任何解密/暴力/密钥探测，也不应绕过作者加密。0 条表示“无法解包”，不是“无文本”。
- 外置语言证据：`readme_zh_cn.txt` 开头标题“箱庭后宫殖民地”及中文注意事项/启动方法/环境说明；`manual_zh_cn.html`、`manual_zh_tw.html` 以及 `manual/zh_cn/*.jpg`、`manual/zh_tw/*.jpg`；`licenses/NotoSansSC-OFL.txt` / `NotoSansTC-OFL.txt` 与 manual logo。这支持“该发行物提供官方中文文档/许可字体”，**不等于**已经验证游戏内文本全中文或运行时可切中文；包内无任何抽取结果可核验。目录名没有“官中”标签，仅有 readme/manual 证据，报告不把它升级为“游戏本体已官中化认证”。
- **覆盖层门禁**：`godotoverlay --check` exit 0，`--main-pack` 覆盖=**否**（导出禁用路径覆盖），未生成覆盖包/安全副本；未尝试 `--run-copy`。未启动 exe，未到菜单，因此无截图、无 OCR、无注入，也无法验证外置简中手册与游戏实际语言设置关系。

## 产品发现：`renpyoverlay` 独立 CLI 看不到游戏根外置 `.gtbproj`

**现象（仅隔离副本、1.87.87.0）**

1. `extract --game copies\srankbreeder` exit 0，在 `copies\srankbreeder\srankbreeder.zh-CN.gtbproj` 写出项目；隔离数据目录 `env\extract-srankbreeder\data\projects` 无工程副本（设计为游戏根权威源）。
2. 同一进程环境再次 `renpyoverlay --game copies\srankbreeder --check` exit 0，仍输出 `状态：未安装`、`项目：还没提取`、`语言块：korean、schinese`（与 extract 前一致）。证据：`logs/renpyoverlay-check-srankbreeder.log`、`logs/renpyoverlay-check-after-extract.log`。
3. `renpyoverlay --game copies\srankbreeder --build --lang auto` **exit 1**，唯一输出 `还没有项目：先跑一次 extract。`；之后 `copies\srankbreeder\game\gtbox_translations.rpy` 不存在（`Test-Path=False`）。证据：`logs/renpyoverlay-build-srankbreeder.log`。因此“覆盖层写不进去/不被 Ren'Py 加载”的原因在本轮尚未触及：失败在命令定位项目阶段。

**源码定位（只读，未修改）**

- `src/GTBox.Core/CommandLine/RenpyOverlayCommand.cs:45-51` 新建 `GameEntry { Id = LibraryStore.ComputeId(det.ExePath), ... }`，没有调用 `ProjectStore.RegisterGame(game)`/`RegisterGameRoot(...)`；随后 `:64`（`--check`）与 `:85`（`--build`）直接 `ProjectStore.Load(game.Id)`。
- `src/GTBox.Core/Storage/Stores.cs:412-423` `ProjectStore.PathFor` 只有在 `GameRoots` 注册表命中该 `gameId` 时才走 `RootDir\<Title>.<TargetLang>.gtbproj`；未注册回退 `Path.Combine(AppPaths.ProjectsDir, gameId + ".project.json")`。`RegisterGameRoot` 注释 `:359` 明确说只对注册真实游戏根生效。`RenpyOverlayCommand` 因此找不到由 `extract`（会注册根目录）保存到游戏根的外置权威工程。
- 影响和建议：这是 `renpyoverlay --check/--build` CLI 子命令对外置工程路径的回归/遗漏，可能也影响其它直接 new `GameEntry` 而未 `RegisterGame` 的专用 CLI；本轮只确认 Ren'Py standalone CLI。修复方向（未实施，留给 lead/产品）：命令在 `ProjectStore.Load` 前注册 `game.RootDir/Title/TargetLang`，或统一用已注册的 `Resolve`/外置工程解析入口；并加自测：extract（外置 `.gtbproj`）→ renpyoverlay --check 能读到 N 条、--build 能写覆盖层。GUI 的 Ren'Py RuntimeTranslationPrep 走完整游戏库注册，不能据本结果断言 GUI 同样失败。

## 证据索引与环境

仓库证据目录：`tools/compat-other-games-r123/godot-renpy/`（均为本轮隔离实测输出/摘要，未改产品代码）：

- `logs/info-{srankbreeder,jiejin,hakoniwa}.log`：三次 `info` 原始输出（exit 0）。
- `logs/extract-srankbreeder.log`：2.5 秒提取全日志（42 文件逐项计数、10,828、合并 67）；`logs/extract-{jiejin,hakoniwa}.log`：两次 exit 2 加密错误。
- `logs/renpyoverlay-check-{srankbreeder,after-extract}.log`：extract 前后 check 均“项目：还没提取”；`logs/renpyoverlay-build-srankbreeder.log`：build exit1；`logs/godotoverlay-check-{jiejin,hakoniwa}.log`：`--main-pack`=否。
- `renpy-project-stats.json`：提取项目全量统计（类型/来源/重复/字符/样例/启发式等）；`artifacts/srankbreeder.zh-CN.gtbproj.gz`：原始外置工程 gzip（解压 SHA-256 应与上面的 `926141ed…` 一致）。原始未压缩项目保留在审计副本根。
- `pck-headers.txt`：两个 Godot PCK 前 40 字节与版本/flags 独立核对记录；`jiejin-preexisting-gtbox-cache.txt`：原先已存在缓存的元数据（未复制缓存内容）。
- `snapshots/originals-pre.json`、`originals-post.json`：三个原目录前后文件数/字节/顶层 mtime/缓存 hash 核对。`logs/copy-*.log`：robocopy 退出码 1（复制成功）。

审计区保留详细输出：`H:\File\DeepSeek\gtbox-audit-20261224\r123-newgames\godot-renpy\{copies,logs,snapshots,env,evidence-renpy-project-stats.json}`；三个游戏副本仍在该审计区，原件未改。实验室 `GTBOX_DATA_DIR` 等仅在命令进程内指定，没有写入真实 H 的 GTBox 数据目录。

## 对用户问题的直接回答与后续（需另开轮次/授权）

- “测试新导入的游戏”：**SRankBreeder 可识别并成功提取英文源 10,828 条，但未到翻译/显示；两款 Godot 均在 PCK 文件表加密处失败，0 条不是无文案，而是没有作者密钥读不了，且当前构建 `--main-pack` 覆盖被导出设置禁用。** 三款均没有本轮“注入后画面中文”的完整正证，不能将其列入已支持完整提取+注入的引擎游戏清单。
- 后续优先级：① 产品修复 `renpyoverlay --check/--build` 找不到外置 `.gtbproj`（独立小改动+自测），再对 SRankBreeder 副本用少量 UI/正文标记译文验证 `--lang schinese/None` 与真实画面（注意它已自带中文语言包，只能证明覆盖机制，不是从无到有汉化）；② Godot 加密包需要作者提供可读导出/翻译表/授权方案，GTBox 当前无密钥无法提取，不建议靠猜密钥/破解；③ 若仅需“用户可读中文”：SRankBreeder 已有内置 schinese 可优先在游戏内设置检查，Hakoniwa 可先阅读随附中文手册/尝试游戏内语言选项（本轮未启动验证）；借金天国可从原 `.gtbox` 缓存线索另查其既有翻译来源，但不要把它当本轮成果。
