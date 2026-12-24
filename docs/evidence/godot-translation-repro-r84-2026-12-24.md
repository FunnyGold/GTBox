# Round84 真实 Godot 嵌入注入翻译缺失复现（Project Hadal / Going Flat，H1.87.67 release）：Hadal 4.5.1 gate阻止未生成overlay；Going Flat 覆盖包构建成功557.8MB/改21920处，但默认启动画面译文未证实（需切语言/抓窗口；不声称已生效）

## 0. 结论（如实分层，不冒充成功）

1. **Project Hadal（Godot 4.5.1）：`--main-pack` 覆盖包/嵌入注入不可用——H1.87.67 CLI兼容性gate阻止，未生成 gtbox_overlay.pck**。436段合成测试译文全部填入（`【译】原文`），CLI --build rc=1（1.47s），输出明确：`这是 Godot 4.5.1：.gdc/.scn/.res 的格式与 4.4 不同，覆盖包重新压缩后 Godot 会报 p_buffer[0] != 'G'（实测 4.5.1）。建议改用常规回写，或只翻译不含这些二进制的条目。`；游戏目录没有生成任何 overlay（原exe未改）。**不是崩溃，是保护性gate；Hadal 经 --main-pack 注入路径不可用。**
2. **Going Flat（Godot 4.4.1）：CLI 覆盖包构建成功**——22204段全部填合成译，`gtbox-cli.exe --cli godotoverlay --game "<GoingFlat.exe>" --build`独立data rc=0耗时17.182s，输出：`项目 22204 条，已翻译 22204；开始生成覆盖包… i18n/zh_CN.json：写入 21357 条译文（英文内置、不读 en.json，改为合并目标语言表；需在游戏内切换语言） assets/audio/music/tracks.json：25 处 assets/audio/voice/captions.json：538 处 已生成 gtbox_overlay.pck（557.8 MB，改了 21920 处文本；启动时加 --main-pack 使用，删掉该文件即卸载）（14.8s）`。**覆盖包实际文件 `E:\Other\Game\F95Zon\完结\Going Flat\gtbox_overlay.pck`，长度584,895,520 B（557.8MB），mtime2026-12-24 18:39:01，SHA256 `6366457447448E3EBA2F8853C076CE443E23214B330A943DB7B0A52A5E813C47`；原GoingFlat.exe未改（682,295,936B，mtime2026-12-21 12:46:58）；overlay保留在游戏目录（用户授权生成可留，不删原文件）。**
3. **画面译文是否生效：未证实/未验证（不能声称已生效）**。
   - **H GUI normal独立data尝试未触发 loading/启动**：R46 Success GODOT脚本（数据指向audit seeded Hdata，库条目Id2666=GoingFlat.exe路径MD5，已放同内容2666项目别名；H真实data未动）H PID32448 main0x380CA0；120s内无loading/无host/无GoingFlat进程；H日志仅`[18:41:42] INFO 列表只显示前 3000 条（当前筛选共 22204 条）；请用搜索缩小范围`；overlay mtime/hash未变（H未重建/未注入）；console checks loading-window=False/nativehost=False，H正常退出。**这是首轮runner/UI触发未成功（可能按钮名/选择项没点对），不是产品“构建失败”结论；H嵌入启动路径本轮未验。**
   - **CLI `godotoverlay --launch`（独立env）**：console明确 `已用覆盖包启动：gtbox_overlay.pck`、`Godot Engine v4.4.1.stable.official.49a5bc7b6...`、`OpenGL API 3.3.0 ... NVIDIA Tesla P4`；说明 --main-pack 参数被CLI发起/Godot开始启动；但后续未能稳定抓到游戏窗口并完成截图OCR（进程在截图前已不在/窗口未留住；已存截图`goingflat-launch-now-desktop.png`、`goingflat-now-desktop.png`等OCR仅读到背景DSH桌面/编辑器文字，**不是游戏画面**）。**首屏到底显示英文原句/中文译文/缺斤少两，未取得可用游戏窗口画面证据，故报告未验证。**
   - 从构建日志本身可见明确风险/缺斤少两线索：**英文内置，不读 i18n/en.json；21357条写的是 i18n/zh_CN.json（合并目标语言表），需在游戏内切换语言**；默认英文首屏/编译进.gdc的年龄门/提示文字可能仍原文；audio tracks/captions改动是否显示亦未验证。**覆盖包生成成功≠画面译文已生效。**

## 1. 种子/独立数据（保护H真实data）

| 项 | Hadal | Going Flat |
|---|---|---|
| H真实项目 | `H:\Game\Other\GTBox\data\projects\ad1b90b0512e6f42ec45fbe6f7fb72a6.project.json` 180,309B；SHA256 `8bb4054e10938c964c808f752ac738d7228dad18e656510735772d5df550f0dd`；GameId ad1b90…；EngineId godot；436段全Kind=message，Original非空436，Excluded0，Translated空0 | `...\9e57bbece93ff0ec01e558f6a1fdc309.project.json` 7,286,879B；GameId 9e57…；EngineId godot；22204段（21924 message + 280 other），Original非空22204，Excluded0，Translated空0 |
| 审计独立data | `H:\File\DeepSeek\gtbox-audit-20261224\r84-godot-translation\work\Hdata\`：复制H `library.json`(50,127B)/settings/glossary/tags；**仅audit data**填译；H真实data未写 | 同audit `work\Hdata`；同库settings/glossary/tags；未改H真实data |
| 合成填译 | **436/436**，`Translated="【译】"+Original`；前缀非人类真实翻译；seeded文件189,724B SHA256`59094aa77426a65a4fc1cddfc2c0c58cbf4eab32d64f49a92c939ecf35b847e3` | **22204/22204**，同前缀；seeded文件8,095,958B SHA256`b8f541ed15a8004996c047ae4ee5f0e7ef1ab5edcfee4823d4abfa9a234bc626` |
| ID/别名重要发现 | 原项目文件名 `ad1b90...`=MD5(Project Hadal V0.2.5.exe路径)；H库实际条目 Id`2198a9e68d7151f2355b4544e596b6c8`=MD5(Project Hadal V0.3141.exe)；audit内同时写同内容 **2198别名** 让实际V0.3141加载该项目（原ad1b保留） | 原项目文件名 `9e57...`与H库条目Id `2666dcdd787afe4d8daecfd4b8d80d93`=MD5(GoingFlat.exe路径)不同；audit内同时写同内容 **2666别名** 供H/CLI实际加载（原9e57保留） |
| 备注 | 两处说明H真实库条目与现项目文件名不一致是既有状态；本代理只在audit独立data加别名，未改H真实data/library/项目 | 同左 |

## 2. 命令/输出关键证据（完整txt在轻证据）

- Hadal `cli-build-console.txt`：`项目 436 条，已翻译 436；开始生成覆盖包…` → Godot4.5.1 gate错误（上文原文）→ rc1，耗时**1467ms**；Hadal游戏目录无gtbox_overlay.pck。
- Going Flat `cli-build-goingflat-console.txt`：rc0耗时**17182ms**；修改分布 **i18n/zh_CN.json 21357条 + tracks.json25处 + captions.json538处 = 21920处**（不是全部22204段直接替换；保存在en英文内置表的说明明确）；生成557.8MB。
- Going Flat CLI --launch `cli-launch-goingflat-console.txt`：`已用覆盖包启动：gtbox_overlay.pck` + Godot Engine v4.4.1/OpenGL banner；进程/窗口未稳定捕获。
- H GUI首轮 `run-r84-h-godot-console.txt` / `hgui-summary.json` / `hgui-events.log` / `hgui-state-observe.json` / `H-audit-log.txt`：H PID32448 main0x380CA0；点击/loading未触发，无host/无game；H日志仅列表筛选22204；overlay mtime/hash保持18:39:01/636645…；H退出当前0。**不将该脚本触发失败判为产品结论。**

## 3. 未验/后续产品修复方向（给lead/chona）

- **Hadal**：4.5.1 `.gdc/.scn/.res` 覆盖包重建格式风险 gate 生效；需要产品修复方向=4.5+常规回写/原生桥/仅非二进制白名单条目策略；本轮未生成overlay，未进行H GUI嵌入启动，未验证任何译文画面。
- **Going Flat**：overlay生成已验证（路径/大小/SHA），但 **默认启动画面译文未证实**；需先解决/验证 ①H GUI首轮“注入运行”按钮/UIA触发是否正确（可能按钮名/选择项问题，脚本未成功点击/无loading）②游戏内切换到简体中文后真实窗口截图OCR确认 zh_CN 表是否生效 ③英文内置/编译字面量/.gdc年龄门及文本是否仍原文（缺斤少两）④tracks/captions改动是否显示；这些本轮均未完成，不冒充成功。
- 已存外部截图PNG（`goingflat-launch-now-desktop.png`、`goingflat-now-desktop.png`、`goingflat-launch-now-desktop.png`等）OCR仅读到DeepSeek/终端背景，**未抓到游戏窗口，不能当游戏画面证据**；外部audit完整PNG/console保留。未启动Godot原生桥实验、未改产品源码、未commit/push/Release；只操作自有H/GoingFlat，当前 **GTBox=0/GoingFlat=0/UTW=0/Game=0**；overlay文件保留游戏目录。

## 4. 证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\godot-translation-repro-r84-2026-12-24.md`；外部audit同副本`...\r84-godot-translation\godot-translation-repro-r84-2026-12-24.md` |
| 轻证据（repo，12文件/16,618B，无大PNG/overlay） | `tools\compat-godot-translation\evidence\library-r84\`：seed-stats.json、seed-stats-goingflat.json、cli-build-console.txt、cli-build-goingflat-console.txt、cli-launch-goingflat-console.txt、run-r84-h-godot-console.txt、hgui-summary.json、hgui-events.log、hgui-state-observe.json、hgui-hostlog.txt、H-audit-log.txt、overlay-facts.txt |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r84-godot-translation\`（work\Hdata seeded独立data、console、hgui evidence、PNG、OCR桌面txt） |
| H runner副本 | `tools\compat-godot-translation\r84-run-h-godot.ps1`（R46 Success GODOT副本，仅data路径指向audit Hdata；未改产品） |
| H实际版本 | 1.87.67.0 / prod1.87.67+2adc568f812966ba8f9f5084d2c429796a6bb461 / SHA2566F040EF0F45B22785EA2988FE0ADCC70ECCD448ADDD0259325B6B1318DE88EDF |
