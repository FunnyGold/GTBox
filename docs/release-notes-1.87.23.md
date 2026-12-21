# GTBox 1.87.23 更新说明（用户新导入游戏兼容性第 3 轮）

本版针对用户 2026-12-21 下午新导入到 `E:\Other\Game\F95Zon` 的真实游戏做系统 triage、修复和回归；旧库路径变化也一并处理。仍属本地版本，未 push GitHub、未发 Release、未签名。

## 1. 游戏库：新导入/移动游戏现在能正确发现、入库、显示
- **背景**：用户新导入约 47 个游戏目录（GoDot/VN/未玩/玩一半/完结/RPG），部分旧路径移动/改名；H 原库 45 条，1 条旧路径失效。lead 先备份 `H:\Game\Other\GTBox\data\library.json.bak-20261221-1551`，并用旧CLI临时刷新到73条验证；随后由本轮新代码重新扫描为 **80条/失效0**（旧45 Id保留）。
- **修复（EngineDetector/LibraryOps/LibraryCommand/Cli/MainViewModel文案 + SelfTest）**：
  - `ScanFolder` 不再静默丢弃 generic/自定义引擎：新扫描 F95Zon 得48个真实游戏根（原41）；6个自定义引擎目标（Bakin黄泉归来、Club Bifrost、Millhaven、HoleDweller44、wifes_bedroom、Ruins of Mist/WOLF）+ Genes_of_Glory 等不再消失；过滤掉 MTool/nw.exe、python.exe、createdump、bakinplayer、Ruins\Data\bow 等11个内部运行时/工具，不误收。
  - 嵌套目录标题取外层真实游戏文件夹名：`The Perfect Pair Shall Rise!`（不再`build`）、`RJ01534777-...`（不再`Game`）、`Byte - Desktop Pet`（不再`0.7.0 LIVE`）、`pokebreeder-update1-windows`、`My_Girlfriend_...`、`NTR_fates_Anamnesis_v0.5.5_v3`、`Whispers of the Dark Elf`等；旧条目Id/标题保持不动。
  - ExePath优先非通用真实主程序：Abyssal Erosion选`深淵の侵蝕.exe`而非`nw.exe`；过滤notification_helper/chromedriver/nwjc/console等配套exe；Project Hadal新库选`V0.2.5.exe`。
  - `library --relink`保守多级匹配（归一化标题→同引擎包含→exe名/目录叶→唯一具体exe→旧RootDir关系），歧义不降级；`library --add`对唯一失效旧条目原地重连保留原Id，重复扫描幂等（第二次新增0），不再把seeds变成双份；相对路径/尾斜杠规整。
  - `gtbox-cli info --game <外层目录>` 支持递归定位唯一嵌套游戏（Garden/NTR Hunter/Milkmaid/Perfect Pair）；分类目录多游戏时提示指定具体目录。
  - 自测新增14条（LibraryOps+ScanRecursion）；UI扫描共用入口，但本轮未单独真机点UI扫描按钮（CLI/harness已实测）。
- **隔离旧库备份实测**：直接 `library --add E:\Other\Game\F95Zon --depth 6` → `扫描48 新加入35 重连旧条目1 库80`；再add → 新加入0/库80；`--check` 80条/失效0；旧45 Id全部保留，seeds旧Id保留。
- 报告 `docs\evidence\library-paths-2026-12-21.md`，工具 `tools\compat-library-paths\`。

## 2. Godot 安全运行副本：复制旁置 DLL/数据目录（修复新样本 Byte 启动失败 P0）
- **真实缺陷**：新导入 `Byte - Desktop Pet` 4.7.1 Mono 旧1.87.22 `--run-copy` 只复制 exe+pck，缺 `geqo.windows.template_release.x86_64.dll` 与 `data_DesktopPets_windows_x86_64\`；启动弹 `.NET assemblies not found / Unable to find .NET assemblies directory`，WM_CLOSE无效，stderr `GDExtension dynamic library not found: res://addons/geqo/geqo.gdextension`；完整目录对照正常启动 DesktopPets 1152×648。
- **修复（`GodotRunCopy.cs`）**：在 exe+pck 外，只读原游戏目录并复制旁置运行文件：顶层非 pck/临时/覆盖层文件（DLL/json/ini等）及其子目录（data_*、Mods、Wallpapers、Licenses、saves等），跳过符号链接、.git、.pck（上面单独处理）、.lnk、*.tmp、gtbox_overlay/gtbox-run；副本内保存数据隔离不改原件；meta.Copied记录相对路径。
- **修复后实测（新Debug CLI+隔离data）**：Byte `--run-copy` 27.1s exit0，副本含 Byte.exe/pck + `geqo...x86_64.dll` + `data_DesktopPets_windows_x86_64\` + Mods/Wallpapers/Licenses + meta；真实启动22s出现 `EULA Menu` 窗口（不再 .NET assemblies 错误框），CloseMainWindow后自然退出0。仍保留部分非致命 ResourceCache 日志。
- **新Godot样本triage（H1.87.22隔离，报告 new-games-godot-2026-12-21.md）**：
  - `agent_feminine` 4.4.1 内嵌 pck v2 flags=0x3 **目录加密**→extract exit2无项目；安全副本不可行（不破解）。
  - `Broken Dreams BDCC` 3.6.2 pckv1→46801条，但真正安全文本仅 DonationInfo.json 210条（.txt Kind=other不写，.tscn/.tres二进制/资源，非正文）→run-copy生成但未启动验。
  - `JustanNPC` 4.7.0 pckv4：975条全.gdc/.scn/.res→安全文本0，正确拒绝且无残留目录。
  - `Going Flat` 4.4.1内嵌682MB：extract23451条，run-copy写i18n/en.json 21357+tracks/captions 21920处，但**启动窗口/OCR仍全英文**（默认/`--language en`），标记确在PCK但运行时未生效；疑标准Godot i18n实际加载编译`.translation`而非源JSON，**此问题未修复，安全副本对这类i18n的“已写入”不能视作已生效**。
  - `Mobhent` 4.7.2内嵌pckv4：8849条（JSON8693+gdc156），run-copy写46文件7987处（静默少706条未匹配），启动正常Mobhent1616×939、门槛OCR与原件一致、关闭exit0；正文中文未验。次轮代码已补旁置复制但本次triage对Mobhent是旧版仅exe+pck（它无旁置所以仍启动）。
  - `Perfect Pair` 4.6.0 pckv3：590条仅4条安全（CREDITS/template_save），正文全在二进制；未启动。
  - 安全跳过提示把.tscn/.tres也统称.gdc/.scn/.res，且有已填译文静默少写（706/4/1），建议后续分扩展名报告+未匹配告警。
- 报告 `docs\evidence\new-games-godot-2026-12-21.md`，工具 `tools\compat-new-godot\`。

## 3. 新MZ P0（NTR Hunter 黑屏）与画面比例适配
- **P0 真机**：`NTR Hunter-1.4.0`（MZ）在1.87.22内置WebView2宿主点击注入运行后71s仍黑，OCR标题+`ReferenceError process is not defined`；trace：`NekoGakuen_SteamworksAPI.js:3596` 使用NW.js `process.env.USERNAME`、2762行 `require('./greenworks')`。裸NW.js正常（长等49s，主菜单OCR New Game/Continue/Options/Quit Game）。
- **修复（MvMzInjector/RuntimeHostWindow/RuntimeHostView）**：仅当MZ的plugins.js启用`NekoGakuen_SteamworksAPI`时，在WebView2最早文档脚本注入只读最小 `window.process` 垫片（env.USERNAME/OS、platform/arch/versions/argv/execPath/mainModule.filename/cwd）；**故意不定义require/greenworks/Steam功能**，插件靠自身`typeof require==='function'`守卫跳过原生模块。保留上一版焦点修复（ShowActivated=false+FocusGameWebView）。
- **P0真机回归（隔离Debug，真实H流程）**：NTR Hunter host t+0.83s，58.56s观测：meanLuma **9.85→100.21**、darkRatio **.9378→.1271**、颜色 **46→924**；OCR含 `NTR Hunter-1.4.0 New Game Continue Options`；trace **0处ReferenceError/process is not defined**；关宿主406/408/408ms、returned=True、残留0。
- **MZ canvas比例适配**：新增 `WebViewMzStretchShim`——在RMMZ核心最早脚本记住原始 `Graphics._defaultStretchMode`，包装`SceneManager.run`仅在原函数仍等于RMMZ原生实现且返回false时改为返回true；游戏/插件已自定义（PokeBreeder/VisuMZ）不碰、不写CSS/不二次缩放。
  - `连公主`设计1200×960：修前原生1200宽纵向上下各裁~69px；修后视口1264×822内canvas 1028×822（x126..1153，左右黑边118），realScale0.85625完整显示不裁，luma144.30/1761色；OCR菜单有乱码仅辨片段，未人工目视。
  - `PokeBreeder`：luma93.33/2192色、OCR含PRESS START；截图SHA256与修前H证据逐字节相同→未被二次缩放。
  - `Abyssal`：luma32.15/264色、OCR深渊侵蚀/开始游戏/按任意键继续；主亮带与修前一致未二次缩放。
  - 回归 `Mogitate` luma155.38/1536色但本轮OCR为空（Title OCR未确认，需关注）；`MV nursery` luma65.64/697色 OCR标题/新游戏/继续游戏/回想；`Twine Ashfall` luma43.34/293色 OCR正常；关闭均174–221ms回主窗无残留。
- **未解决/边界**：NTR Hunter设计1280×720因VisuMZ已覆盖stretch函数，shim有意不碰，客户区可见内容1264×720、左右各裁约8px(1.25%)未全解；Whispers/Anamnesis816×624仍原生居中偏小；Garden/lioras左右8px残留；Steamworks/成就/联机降级未测；仅Debug验证。报告 `docs\evidence\mz-nw-compat-2026-12-21.md`，工具 `tools\compat-mz-nw\`。

## 4. 新Ren'Py P0/P1：提取污染/翻译后打不开、归档对白不生效、自带tl重复翻译冲突
### 4.1 根因（新导入真机）
- `BrokenSky`(Ren'Py8.4.1，松散.rpy)：旧提取22032条把颜色`#78ebff`、资源路径`gui/slider/horizontal_[prefix_]thumb.png`、`l_bust_%s.png`、`call_idle.png`等当译文；逐条填测试译后旧apply改写27个.rpy（如`color "【GT译】#78ebff"`），补丁副本裸启动26.9s无窗口/log停在Loading error handling → **翻译后打不开**。
- `FromWifetoWench`(Ren'Py8.3.4，339脚本全在game\scripts.rpa)：旧apply只写98条UI，74380条对白/选项未落盘仍rc0；且该游戏自带`game\tl\None\common.rpym`已定义Quit等，旧overlay重复注册→Ren'Py异常`A translation for "Quit" already exists at game/tl/None/common.rpym:1114`。
### 4.2 修复
- `RenpyAdapter.cs`：按Ren'Py语句块上下文提取——跳过screen/style/transform/image/layeredimage/init/python/define/default等块；硬过滤颜色、资源路径/扩展名、printf/模板占位、URL、代码标识符；保留真实say/menu及`_()/__()`人类UI标签。**Apply不再改写任何.rpy/.rpa**，只规划/写GTBox覆盖层；旧项目历史遗留颜色/路径条目在回写阶段也拒绝；`LastPatchFailed`标记真实失败，CLI Apply仅在真实失败时非0。
- `RenpyTranslationOverlay.cs`：对白/选项（松散.rpy、.rpa内.rpy、.rpyc文本）改为在覆盖层用`init 999 python`安装`config.say_menu_text_filter`字典（利用Ren'Py8.3.4/8.4.1源码Say.execute/Menu.execute均调用该filter），运行时按原文解码匹配，**不改rpa、不依赖翻译ID**；包装旧filter；UI仍走`translate <lang> strings`；生成前扫描游戏自带`tl/<lang>`源码old+编译产物pickle字符串，重复项保留跳过（Quit等不再重复）；卸载/预览/原子写保留。
- 接线：`RuntimeTranslationPrep.PrepareRenpy`、`RenpyOverlayCommand`、`Cli.Apply`统一走新WriteForProject；`SelfTest.cs`旧就地写回断言同步新语义+新增过滤/去重/旧项目防御/归档字典断言；`SelfTest.RenpyRpa.cs`旧“不会写回归档”警告断言更新为归档只读/覆盖层提示。
### 4.3 真实验证
- **BrokenSky**：新提取21234条（旧22032；新项目颜色0/资源扩展0/格式占位0；UI121/122，唯一少日期格式串）；填测试译文apply rc0 2.6s→覆盖层3,067,052B（对白/选项唯一15217+UI113，跳过自带tl已定义8条）；**27个原始.rpy SHA256前后全一致**；H1.87.22真实注入：t+1.86s重嵌，t+9.46s Ren'Py换窗标题`【GT译】Broken Sky`→H t+11.12s自动重找重嵌；OCR到`[GT译] Broken Sky`+`*IMPORTANT NOTICE*`；关闭gameGone/hostGone/mainForeground=2107ms、residualGamePids=[]、无traceback。裸启也到中文标题主窗。**主菜单后续项/正文对白OCR未取到**（回车不能关提示页），如实标未验。
- **FromWifetoWench**：新提取74147条（旧74478）；apply rc0 5.5s→覆盖层8,289,501B（对白/选项唯一61864+UI86，跳过自带tl已定义11条含Quit）；`scripts.rpa` SHA256=`50ac80d6…a049`未变；隔离裸启成功：窗口标题`【GT译】From Wife to Wench`，t+46.9s主菜单OCR`[GT译] From Wife to Wench / Support Quality Netorase / PATREON / Chapter 9.2`；**无Quit already exists、无traceback**。**H注入实跑未完成**（脚本因检测到并发GTBox实例自行中止，未强绕）；**正文中文对白OCR未取到**，如实标未验。
- **selftest**：最终集成在仓库根+全新隔离数据 **1421/1421 PASS**（修正旧断言转义/旧归档警告预期后；一次旧data瞬时glossary.json占用重跑通过，已如实记）。TheHeroine等旧Ren'Py样本本轮未重跑。
- 报告 `docs\evidence\renpy-newgames-fix-2026-12-21.md`，工具 `tools\compat-renpy-newgames\`。

## 5. 新导入其它引擎 triage（只读/隔离，不冒充验收）
报告 `docs\evidence\new-games-vn-custom-2026-12-21.md`（工具 `tools\compat-new-vn-custom\`）：
- **BrokenSky**：H1.87.22干净副本嵌入成功、Ren'Py换窗后自动重嵌、关闭2215/2990/2215ms无残留；最终标题OCR因撞换窗未取到（修复版见§4）。
- **Kagachi（Kirikiri1.3.3/KAG3.32）**：真实H嵌入类名`TVPMainWindow`（非TTVPWindowForm）子窗rect1096×822/client1096×822=4:3，宿主1264×822内容区左右各84px居中无拉伸；OCR仅IPPA/maker logo未到菜单；关宿主3296ms无残留，未发现新P0。
- **TheHeroine移动后**：CLI info仍识别Ren'Py；本轮未重测（前轮已验）。
- **Ruins of Mist**：真引擎WOLF RPG Editor（Data\BasicData\*.dat/CommonEvent.dat/Game.dat/DataTL dump），检测器只认根BasicData/Data.wolf→误报generic；generic只从DataTL dump提取58600条，非运行数据，改dump不生效；**未新增WOLF识别/适配**（后续）。
- **Bakin黄泉归来**：RPG Developer Bakin2.6.0.5（BAKIN Launcher+bakinplayer.exe+bakinengine.dll+BKNPAK data.rbpack1.945GB），generic提取23857条主要是已有中文MTool映射+运行日志/说明，非实时文本；**不支持**。
- **GameMaker GEN8**：HoleDweller44（data.win；generic仅242条mod说明）与wifes_bedroom（data.win+dialogue json+lang；1483条，其中dialogue_priestess/livestream因尾随逗号JSON解析失败；names.json噪声）；真对白/UI主要在data.win，**不支持完整提取/注入**。
- **Club Bifrost**：自研C/C++ AHFS封包（archive1.63GB+uncensored0.80GB，Vox.dll音频库）；generic extract0条rc2，**不支持**。
- **Millhaven**：Nuitka编译Python+pygame/pygame_gui/python313，47089个.enc密文；generic仅747条主题颜色/第三方库翻译，**无剧情文本/不支持**。
- **Netoria Tactics（SRPG）、鲁克斯利亚遗迹/HeNTeRia（VX Ace）**：引擎识别正常，本轮未真机/未提取回归，如实未验。
- **generic能力提示**：多个样本info仍报“通用文本 可提取=True 可回写=True”严重高估（实际只提日志/颜色/说明，改了不生效）；本轮library只解决generic可见/入库，**尚未改generic能力文案/提取过滤**，列为后续。

## 6. 新导入 Unity/MV/MZ triage 摘要（H1.87.22，报告 new-games-unity-rpg-2026-12-21.md）
- 新MZ 11个+MV3个全部H真实内置宿主出正常标题/画面（除NTR Hunter已修复）；裸NW首次可读画面37–53s，H下Abyssal 91s才出标题（慢加载，非黑屏挂死）；关闭MZ/MV宿主415–741ms、无残留。
- Unity `Bastion`(2021.3.13f1 Mono，Assembly-CSharp.dll，无BepInEx/XUnity)与`GALs_Naughty_Room`(Unity6000.0.71f1 IL2CPP，GameAssembly.dll) 裸启与H嵌入均成功（UnityWndClass子窗1264×711=1.778等比），关闭1.2–1.3s无残留；**未安装XUnity/BepInEx、未验证Unity运行时翻译**（Bastion停18+确认页、GALs标题）。
- 画面比例：Abyssal/Goddess实测等比缩放1264×711（此前裁21%初判作废）；真正P1：连公主/RJ 1200×960上下各裁~69px（本版§3修）、Garden/lioras1280×720左右各~8px、Whispers/Anamnesis816×624偏小；Milkmaid是否拉伸待目视；PokeBreeder自带stretch。
- 长加载：此前30–34s黑/白/LOADING只是慢加载（裸NW37–53s；H Abyssal 91s出标题）。
- 报告/证据：`docs\evidence\new-games-unity-rpg-2026-12-21.md`、`tools\compat-new-unity-rpg\`（已清24GB隔离游戏副本，仅留脚本/证据约51MB）。

## 7. 最终交付（待构建补齐）
- 待构建后记录Debug/H版本、selftest、UIA冒烟、H库最终刷新（80条/0失效）、commit、dist。


## 8. 最终交付记录（2026-12-21 19:34）
- 代码提交 `cab61be83ef17a1e71f3fa336eddb0a3eb4b5a64`（1.87.23，干净工作树构建）；docs收尾提交后续补记。
- Debug 1.87.23+源码构建0错误；仓库根+全新隔离数据 selftest **1421/1421 PASS**（另一次旧数据目录遇 glossary.json 瞬时占用中止为362/363，换全新数据后全过）。
- H 安装版（Setup 来自干净 commit cab61be）GUI/CLI **1.87.23+cab61be8…**；H 安装版 selftest **1420/1420 PASS**（selftest-20261221-193100.log）；发布UIA门禁 **95/95 PASS、6/6页、5/5设置节、exit0**（round27-uia-smoke-H18723）；H真实data top-level metadata smoke未变。
- **H真实游戏库已用新CLI从原备份重建**：保留 `.bak-20261221-1551` 原始45条；`library --add E:\Other\Game\F95Zon --depth6` → **扫描48/新加入35/重连旧条目1/最终80条/失效0**；新条目正确外层标题/ExePath（Byte - Desktop Pet、The Perfect Pair Shall Rise!、RJ01534777-…、Abyssal→深淵の侵蝕.exe、Garden of Glass、Whispers等）；6个自定义引擎以generic可见；旧45 Id保留（seeds旧Id保留/Title旧值不改）；临时73条状态备份 `.bak-20261221-1551-expanded73`。H真实游戏文件未改（仅library.json更新+备份）。
- 产物：GTBox-1.87.23-Setup.exe 238,485,924B；zip 262,048,271B；两处dist保留 **1.87.22/1.87.23**；主仓库与dev/main clean。**1.87.19–1.87.23 均未 push GitHub / 未 Release**（公开最新仍v1.87.18）；未签名。
- 最终H1.87.23仅做了H selftest+发布UIA冒烟；NTR Hunter/连公主/BrokenSky/FromWifetoWench等修复的真机回归是在隔离Debug快照/隔离H1.87.22+新源码验证的（见各报告）；最终H安装版对每个新游戏的逐一真机复跑未单独执行，如实列未验。
