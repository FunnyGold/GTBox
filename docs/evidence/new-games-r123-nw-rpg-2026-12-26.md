# R123 新导入游戏实测：F95Zon 三款 NW.js RPG（H1.87.87 / 只读原件 / 隔离副本）

- 时间：2026-12-26 14:33–14:52；时间盒内收口。测试者：newgames-nw-rpg（subagent）。
- 范围：用户新导入 `E:\Other\Game\F95Zon\RPG` 的三款 NW.js 游戏，均复制为 audit 隔离副本后，用 H1.87.87 `H:\Game\Other\GTBox\gtbox-cli.exe` 真跑 `info` / `extract`，再静态分析生成的 `.gtbproj`。可选 GoDot/Godot 样本未测；不测魔女的侵袭；未改产品源码、未 commit/push。
- 安全：未改原游戏目录（测试后原件顶层无新增 `.gtbproj`/`.gtbox`）；`GTBOX_DATA_DIR/APPDATA/LOCALAPPDATA/TEMP/TMP` 全部指到 audit；只在**副本根**生成项目（与 R120 观察一致：CLI extract 会把项目写到游戏根，因此必须用副本）。
- **H 运行态度**：本轮只做到 **CLI 提取 + 项目静态分析**。**未启动 H1.87.87 GUI、未创建 library.json、未点运行/嵌入/仅打开、未执行 translate/apply/import/overlay/OCR**。因此本文不主张任何“宿主/运行时画面/译后显示”的结论；三项运行时状态均为未实测。

## 结论（先看）

1. **三款都能被 H1.87.87 正确识别并成功 extract**：播种狂魔 = RPG Maker MV（`www/data/*.json`）；Kingdom of Collars、Going To The Caves NTR = RPG Maker MZ（`data/*.json`）。均报“可提取=True 可回写=True”。
2. **播种狂魔不是英→中候选**：原文已是汉化版，25,655 条中 25,011 条（97.5%）含 CJK；且自带旧 `.gtbox/cache/translation-cache.json`（20,000 条中文缓存）。本轮 extract 属**中文提取/覆盖回归**，不是英译中。新项目 `translated_nonempty=0`，extract 没有把旧缓存灌进项目；旧缓存哈希与原件一致，未被 extract 改动。
3. **Kingdom of Collars / Going To The Caves NTR 原文基本为英文**，是真实英→中候选；但提取层已暴露两类“非正文/脏数据”：Kingdom 的 System/事件注释类日文开发标签（656 条含 CJK，其中 644 条含假名）；Caves NTR 的 CommonEvents 开发占位文本（如 `this is event 1 lvl coruption`、`sex event is going`）。
4. **播种狂魔提取有可量化的假条目/噪声**：417 条 `choice` 中 **212 条（50.8%）** 是带 `|` 或 `if(v[...])` 的插件命令/参数（如 `ninja1|750|720`、`if(v[401]!==0)ninja1|520|592`、`en(v[634])榨乳`）；2,927 条 name 中 1,716 条含假名（System 1,204、CommonEvents 512，多为日语开发开关/变量名）；1,082 条 description 中 469 条含假名（CommonEvents 429，多为日文开发者备注/插件说明）。这些不是可读玩家正文，直接翻译会浪费并可能回写错位。
5. **重复**：CLI 已按原文合并大量重复（见矩阵），落盘项目内三款均无完全重复句；剩余仅空白归一化重复 15/2/0 条，继续游戏内合并收益极小。**跨游戏**：Kingdom∩CavesNTR 有 260 条归一化相同原文（217 name-name、31 message-message、8 description-description、3 choice-choice、1 description-name），主要是 RPG Maker 通用词（HP/Lv/MP/TP/EXP/Level/Fight/Escape/Save/Buy/Sell/Axe/Bow/Sword/Fire/Ice 等），可做翻译记忆复用；播种狂魔与两款英文样本只重合 `Lv/TP/EXP` 等 3–4 个技术 token，无英→中记忆价值。
6. **当前只验证到提取可行 + 噪声清单**；没有翻译/回写/显示证据，不能宣称“已完整翻译/已注入”。

## 实测矩阵

| 游戏（原目录名） | 体积/文件 | 引擎 & CLI info | extract 结果（H1.87.87 真实 CLI） | 语言/覆盖观察 | 主要噪声/边界 |
|---|---:|---|---|---|---|
| `[RPG.汉化] 播种狂魔 ～残命时限～ ver1.0.8 + DLC` | 5,449.7 MB / 6,381 文件 | **RPG Maker MV (mv)**，`www/data/*.json`，可提取/可回写 | 扫描 188 个数据文件，**25,655 条**（message 21,229 / choice 417 / name 2,927 / description 1,082）；合并 17,031 条重复句；耗时 4.3s；`seedmaster.zh-CN.gtbproj` 9,684,755 B | **已是中文**：含 CJK 25,011（97.5%），纯 ASCII 128；含假名 2,587。项目 translated=0 | choice 技术参数 212/417；name 假名 1,716/2,927；description 假名 469/1,082；日文 SE/字体名/注释混入。未扫 Animations/Tilesets/ContainerProperties 3 个 JSON；21 个 Map 扫到 0 条 |
| `[RPG] Kingdom of Collars` | 1,091.6 MB / 1,752 文件 | **RPG Maker MZ (mz)**，`data/*.json`，可提取/可回写；`locale=en_US`、System 术语英文 | 扫描 282 个数据文件，**18,262 条**（message 15,679 / choice 424 / name 1,647 / description 512）；合并 7,592 条重复句；耗时 6.4s；`kingdom.zh-CN.gtbproj` 7,594,480 B | **英文为主**：含拉丁 17,555；含 CJK 656（name 605、description 51、message 0），含假名 644；8 条“message 含假名”实为英文句中的 `・` 标点，不是日文对白 | 656 条 CJK 是 System 开关/变量名、CommonEvents/Troops 的日文开发备注（如 `----ジャンプ許可----`、`▼▼初期ウラーリィ▼▼`、`### 弱点チェックで死亡 ###`）；7,424 条含 `\N[..]/\C[..]` 等转义、2,525 条含控制符、85 条 `%1` 占位；未扫 Animations/Tilesets 2 个 JSON；25 个 Map 扫到 0 条 |
| `[RPG] Going To The Caves NTR` | 4,230.0 MB / 4,726 文件 | **RPG Maker MZ (mz)**，`data/*.json`，可提取/可回写；`locale=en_US`、System 术语英文 | 扫描 68 个数据文件，**6,320 条**（message 4,732 / choice 241 / name 1,054 / description 293）；合并 11,950 条重复句；耗时 2.5s；`cavesntr.zh-CN.gtbproj` 2,285,904 B | **英文**：含拉丁 6,319；含 CJK 仅 2 条（Map001 的日文同意提示 `内容を確認し、\c[10]プレイに同意しますか？` 与 `また今度で！`） | CommonEvents 占 message 3,714/4,732；含明显开发占位（CommonEvents [10]–[15]：`sex event is going`、`its pass event`、`this is event 1..5 lvl coruption`、`+50 CORRUPTION AND -1 WILL`）；140 条全小写 ASCII message 中不少是正常对白的断行片段，不能全算噪声；Skills 里有开发模板说明；未扫 Animations/Tilesets 2 个 JSON；13 个 Map 扫到 0 条 |

> 注：表中“合并 N 条重复句”是 CLI 日志口径；项目文件中已看不到这些重复（`exact_duplicates.extra_occurrences=0`），说明 extract 已去重落盘、回写时按原文匹配所有出现位置。扫描文件数少于 `data` 实际 JSON 数，差额就是表中列出的未扫文件（均为 Animations/Tilesets/ContainerProperties，非正文主源）；0 条 Map 不等于游戏内容缺口（可能是空图/仅脚本事件），也不代表图片/插件文本已覆盖。

## 分项证据

### 1) 播种狂魔（MV，已有汉化 + 旧 GTBox 缓存）
- `info`：`引擎：RPG Maker MV（mv） 可提取=True 可回写=True`、`项目：尚未提取`、`存档目录：未找到`。
- `extract` 日志头：`data/System.json：扫到 1865 条`、`CommonEvents.json：扫到 23163 条`…；尾：`扫描 188 个数据文件，提取 25655 条文本（对白 21229，选项 417，名称/说明 4009）`、`已合并 17,031 条重复句`。
- 项目统计：`www/data/CommonEvents.json` 14,260 条（55.6%），`System.json` 1,547，`Map014.json` 569，`Map136.json` 366（167 个文件有文本）。
- 语言：has_cjk 25,011、has_latin 5,494（CJK+拉丁混排 5,085）、has_kana 2,587、ascii_only 128、non_ascii_no_cjk 516。message 含 CJK 21,172/21,229；message 含假名 402 条，抽检多形如 `【由依】\SE[間抜け3]`——假名来自日文 SE 资源名/说话人，而非未汉化正文；ASCII 多词 message 仅 4 条（`\SE[\V[41]]`、`ALL PERFECT`、`FULLCOMBO`、`CLEAR`）。→ 正文确为中文。
- 旧缓存：原件 `.gtbox/cache/translation-cache.json` 2,545,616 B，JSON 对象 **20,000 项**，形如 `"16d72a52…": "2F06ED72…"`、`"a1f190a5…": "费舍尔之家"`、`"2162439f…": "房子凉亭"`；原件与副本 SHA256 均为 `BB86F618677415E78D91C9F826ED3A23376496C6131EEED8F13D0B2F299E2C7B`（extract 后未变）。新项目 `translated_nonempty=0`，未见旧缓存并入；`.gtbox` 是原包自带的缓存痕迹，不是可用项目（`info` 仍报尚未提取）。
- 噪声例：
  - choice 技术参数 212 条：`ninja1|750|720`、`ninja1|1110|720`、`if(v[401]!==0)ninja1|520|592`、`if(v[402]!==0)ninja1|881|592`、`if(v[170]!==0)\V[170]`、`en(v[634])榨乳`；正常选项如 `显示/隐藏/有衣服/无服装`。一半选项槽不是玩家可读选项，属明显误提取/字段错位风险。
  - name 含假名 1,716：`---システムスイッチ（竜田定食）---`、`メニュー開閉`、`ウィンドウ再描画`、`装備_挿れる表示`、`連打ゲーム`、`エロCGの脱衣` 等，位于 `www/data/System.json`(1,204) 与 `CommonEvents.json`(512)，是开发开关/变量名。
  - description 含假名 469：`作業効率用のメモ`、`＝＝＝＝＝＝＝＝スクリプト`、`立ち絵を表示する`、`このコモンイベントを使う前に`、`CSS_カスタム画像変更 [アクター または パーティー]...`（最长 94 字符，CommonEvents 429 条），是事件/插件说明，不是游戏正文。
- 结论：汉化包的文本提取回归可用；但若对其“批量翻译/回写”，必须排除技术 choice、日文开发标签、插件命令参数，避免把原本中文正文回写坏。**未做 apply，未验证回写**。

### 2) Kingdom of Collars（MZ，英文主文 + 日文开发标签）
- `info`：`引擎：RPG Maker MZ（mz） 可提取=True 可回写=True`、`项目：尚未提取`。
- `extract`：`data/System.json：扫到 710 条`、`CommonEvents.json：扫到 1409 条`、`Map002.json：扫到 686 条`…；尾 `扫描 282 个数据文件，提取 18262 条文本（对白 15679，选项 424，名称/说明 2159）`、`已合并 7,592 条重复句`。
- 项目：kind 计数同矩阵；`CommonEvents.json` 1,193、`System.json` 688、`Map002.json` 554、`Troops.json` 511、`Map270.json` 371、`Skills.json` 360；251 个文件有文本。长度均值 65.98、最长 462（`Map002.json` 长对白）、多行 11,426 条；`<=2` 14 条。
- 语言：has_cjk 656（name 605、description 51、message 0）；has_kana 644（name 583、description 53、message 8）；`System.json` 557、`CommonEvents.json` 46、`Troops.json` 20 条 CJK，其余零散于地图。CJK name 位于 `System.json` 557、`CommonEvents.json` 30、`Troops.json` 18（`names_cjk_in_which_files`）；即 System 开关/变量开发标签（`OPイベ進行１`、`帰還時演出`、`戦闘チュートリアル１` 等）与事件注释，不是玩家对白；8 条 message 的假名来自英文句中的 `・`（列表符号、强调符、`\C[18]...\{ " \|Per \|・...`），不是日文段。→ **英文正文基本完整，未被本地化**，是真实英→中候选。
- 噪声/格式：7424 条含 `\N[1]`、`\C[6]`、`\SE[..]` 类转义；2525 条含 `\.`/`\|`/`\{` 等控制符；85 条含 `%1` 占位（Skills 描述 `%1 attacked!`）；长对白多行换行，翻译需保留占位与转义；`name` 中的 `Level/Lv/ＨＰ/HP` 等系统术语会与其它 MZ 游戏重合。
- 边界：只抽 `data/*.json`；插件目录 `js/plugins` 未作为文本提取（plugins.js 名称未匹配常规 `"name":"..."`，需后续确认，不影响本次识别为 MZ）；图片/字体/视频/音频未 OCR；未把“扫到 0 条”的 Map 视为缺失。

### 3) Going To The Caves NTR（MZ，英文 + CommonEvents 开发占位）
- `info`：`引擎：RPG Maker MZ（mz） 可提取=True 可回写=True`、`项目：尚未提取`。
- `extract`：`data/System.json：扫到 ...`（末尾 Map051–Map056 均 0）；尾 `扫描 68 个数据文件，提取 6320 条文本（对白 4732，选项 241，名称/说明 1347）`、`已合并 11,950 条重复句`。合并量很大（≈原始出现 18,270 次中的 65.4%），说明该游戏大量复用短句/系统句。
- 项目：`CommonEvents.json` 4,195（66.4%）、`System.json` 347、`Skills.json` 260、`Armors.json` 174、`Map037.json` 169、`Map015.json` 146；44 个文件有文本。message 4,732 中 CommonEvents 3,714、其它文件 1,018。长度均值 28.37、最长 95、多行 74 条。
- 语言：has_latin 6,319、ascii_only 5,602、non_ascii_no_cjk 716、has_cjk 2（Map001 两条日文同意提示，见矩阵）、has_kana 2。→ 原文英文，仅 2 条日文残留。
- 开发占位/噪声：
  - CommonEvents [10]–[15]：`sex event is going`、`its pass event`、`this is event 1 lvl coruption`…`this is event 5 lvl coruption`、`+50 CORRUPTION AND -1 WILL`（`this is event` 5 条、`lvl coruption` 5 条；另有 `sex event is going`/`its pass event` 各 1 条；`+50 CORRUPTION AND -1 WILL` 1 条）。这些是事件调试/占位文本，却能扫入 message，批量翻译会浪费/误显示。
  - 140 条全小写 ASCII message（`..more valuable than gold.`、`for calling me a stupid pervert!`、`or go explore the caves alone.` 等）多数是 CommonEvents 将长对白拆行的正常片段，**不能全部当噪声**；仅上面明确占位短句可确定。
  - `Skills.json` description 存在 `Below are spaces for when you would like to display\nthings above skills when you open the menu.` 这类插件作者说明；`%1` 占位 58 条、转义 364 条（`\c[3]+5 strength\c[0]` 等）需要保护。
  - 名称类 1,054 条中有 303 条来自 CommonEvents（未逐条判定是否玩家可见）；System 347 条为系统术语/开关标签。
- 边界：同 MZ，仅数据 JSON；地图/插件脚本、图片文本未覆盖；未翻译未回写。

## 重复文本与跨游戏可合并性
- 游戏内（落盘项目均为去重后集合，`exact_duplicates` 全为 0）：
  - 播种狂魔 25,655 条；CLI 已合并 17,031 条重复出现；空白归一化后仍 0 组重复（`whitespace_normalized_duplicates.repeated_groups=0`）。
  - Kingdom 18,262 条；CLI 已合并 7,592 条；归一化后仅 15 组/15 条额外（多为尾随空格/换行差异），继续合并收益可忽略。
  - Caves NTR 6,320 条；CLI 已合并 11,950 条；归一化后仅 2 组/2 条额外。
  - 因此“重复文本可合并”的主体已被 CLI 自动完成；无需二次人工合并。若要核对 CLI 的合并数，需回到原始 JSON 重扫（本轮未另写重扫器，采用 CLI 日志口径）。
- 跨游戏（对三份项目 `Original` 做空白归一化后精确比较）：
  - `Kingdom ∩ Caves NTR = 260` 条：217 name-name、31 message-message、8 description-description、3 choice-choice、1 description-name。样例：`HP, Lv, MP, No, TP, Axe, Bow, Buy, EXP, Gun, Ice, Yes, Claw, Crow, Fire, Hide, Huh?, Luck, Save, Sell, Stun, Whip, Wind, Ah..., Armor, Charm, Earth, Equip, Fight, Guard, Ice I, Knife, Level, Light, Sleep, Spear, Staff, Sword, Water, What?, Attack, Cancel, Cestus, Dagger, Elixir, Escape, Ice II, Knight`。占 Caves NTR 6,320 条的 4.1%、Kingdom 18,262 条的 1.4%。适合作为共享译文记忆（尤其通用战斗/物品/菜单词），但 `Guard/Attack` 等在不同上下文可能有语气/词性差异，应只按原文精确命中并允许上下文复核。
  - `Kingdom ∩ 播种狂魔 = 4`：`Lv, TP, ＴＰ, EXP`；`Caves NTR ∩ 播种狂魔 = 3`：`Lv, TP, EXP`；三者共有 3（`Lv, TP, EXP`）。播种狂魔的 20,000 条中文缓存/既有译文对这两款英文游戏几乎没有可直接迁移的句子级记忆；反之两款英文游戏共享 260 条通用术语可优先做一个共享术语表/翻译记忆。
  - 注：`kingdom` 与 `cavesntr` 原文的语言/文本编码存在全角/半角差异（如 `ＨＰ` vs `HP`、`ＴＰ` vs `TP`），精确比较已包含这些差异；若做大小写/全半角归一化，通用术语重合还会更多（本轮未扩算）。

## 运行/宿主状态（如实）
- 本代理**没有启动 H GUI**，没有创建/修改 `data/library.json`，没有运行 `--hosttest`、嵌入模式、附加或“仅打开”；没有任何 H 窗口或游戏进程由本代理留下（仅运行过 CLI，CLI 已退出；robocopy 已全部退出，审计目录内无 robocopy 残留）。
- 因此：H1.87.87 的列表发现、运行对话框选项、启动到游戏标题/正文、宿主 overlay、译文显示、OCR 均**未实测/无结论**；不能把本轮 extract 成功写成完整翻译或注入成功。RC 运行侧可直接用隔离副本 + 上述 `.gtbproj` 继续测（每款已生成项目在副本根）。
- 未做：`translate`、`import`、`apply`、`export`、`audit`、`overlay`；未对原游戏任何文件写入；未改产品源码；未 commit/push。

## 证据与复现路径
- 审计副本与生成项目（均在本代理作用域 `H:\File\DeepSeek\gtbox-audit-20261224\r123-newgames\nw-rpg`）：
  - `copies\seedmaster\seedmaster.zh-CN.gtbproj`（9,684,755 B；另有原包自带 `.gtbox\cache\translation-cache.json`，哈希见上）
  - `copies\kingdom\kingdom.zh-CN.gtbproj`（7,594,480 B）
  - `copies\cavesntr\cavesntr.zh-CN.gtbproj`（2,285,904 B）
  - `logs\*-info.log`、`logs\*-extract.log`、`logs\copy-*.log`、`logs\deep-probe.txt`（完整 CLI 输出；extract 日志是 PowerShell `*>` 的 UTF-16LE，info 日志为 UTF-8）。
  - `env\{seedmaster,kingdom,cavesntr}\{data,appdata,localappdata,temp}`：隔离的 `GTBOX_DATA_DIR`/`APPDATA`/`LOCALAPPDATA`/`TEMP`；日志显示仅 `data\logs\gtbox-20261226.log`，项目文件均在各自副本根。
- 仓库证据（仅新增于 `H:\File\DeepSeek\GTBox\tools\compat-other-games-r123\nw-rpg`，未改产品源码）：
  - `analyze_project.py`、`deep_probe.py`：只读分析脚本（输入为三份 `.gtbproj`）。
  - `seedmaster-analysis.json`、`kingdom-analysis.json`、`cavesntr-analysis.json`：每款总条数/类型/语言/长度/噪声计数/样例/最长样例。
  - `deep-probe.json`：假名名/注释、技术 choice、CavesNTR 占位与断言样例、跨游戏 260/4/3 交集及样例。
  - `raw-logs\`：上述 CLI/分析日志的仓库内归档副本。
- 报告：`docs\evidence\new-games-r123-nw-rpg-2026-12-26.md`（本文）。

## 后续建议（未实施）
1. 对播种狂魔：优先把 `choice` 中 `|`/`if(v[..])`/`en(v[..])` 等技术插件参数标为排除或非文本，不要送翻译；System/CommonEvents 的日文开关变量名/开发备注同理。验证回写应只针对真实中文正文的小样本并做备份/哈希核对，避免破坏原汉化。
2. 对 Kingdom / Caves NTR：可进入翻译小样本回归；Caves NTR 先过滤 CommonEvents 占位的 8 条调试文本与插件作者说明，再统计有效对白；两者共享 260 条通用术语可建共享翻译记忆/术语表（按原文精确命中）。
3. 时间盒内未做的 H 运行侧验证（隔离启动→列表/运行方式→标题/正文/译文画面）留待后续单独窗口测试，并注意同时只占一个重窗口、只清理自己的 PID。
