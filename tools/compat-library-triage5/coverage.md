# H 安装版 library 80 条覆盖清单（只读盘点）

- 来源：`H:\Game\Other\GTBox\data\library.json`（只读；80 条，ExePath 均存在）；未修改库、原件或 H 数据。
- 判定口径：**已测**=既有 `docs/evidence/*2026-12-21/22*.md` 或本轮有真实启动/注入证据；**部分**=仅裸启、仅静态提取/安全副本诊断、或本轮受并发污染待复测（均不等于通过）；**未测**=未见运行证据（引擎分类来自库内 EngineId/EngineName，不代表已实测验证）。
- 统计：已测 **75** / 部分 **5** / 未测 **0**（合计 80）。

## 未测（0）

| # | 引擎 | 标题 | 说明 |
|---|---|---|---|

## 部分（5）

| # | 引擎 | 标题 | 判定依据 / 备注 |
|---|---|---|---|
| 22 | renpy | HeroPartyMustFall | RenPy HeroPartyMustFall：仅裸启失败（样本自带 traceback: could not find label start）；H 未验 |
| 23 | godot | InterdimensionalTFRogueWIN | Godot InterdimensionalTFRogueWIN：new-games-godot 仅静态（文本全在二进制资源，无可用安全副本），未真机 |
| 42 | godot | ZombieSurvivalGame-v0.2-windows | Godot ZombieSurvivalGame：godot-real-compat 仅静态（PCK 文件表加密提取 0 条），未真机 |
| 44 | bsscript | 鬼父～愛娘強制発情～ | BSScript 鬼父：game-compat-triage 仅裸启，样本自身保护认证失败；H 未测（不是产品黑屏证据） |
| 45 | godot | 魅魔庄园 - SUCCUBUS MANORV0.97 | Godot 魅魔庄园 Succubus Manor：仅静态（v1/Godot 3 安全副本被闸拦，未真机 H） |

## 已测（75）

| # | 引擎 | 标题 | 判定依据 / 备注 |
|---|---|---|---|
| 1 | kirikiri | [Gal.官中] 对魔忍风雪-対魔忍ユキカゼ | Kirikiri 对魔忍风雪：game-compat-triage + kiri-aspect-fix（裸启/嵌入/比例修复/关闭） |
| 2 | mv | [RPG.AI汉化.NTR] 亨特里亚编年史3 v20 part 1 Henteria Chronicles 3 | MV 亨特里亚编年史3 v20 part1：round10 H1.87.32无并发内置MV宿主t10~45（foreign0，fg本H#5768除t30曾为explorer外壳瞬时前台，无外来GTBox/游戏），子窗1264×822，luma43.52/43.56/43.51/43.52，colors1276/1282/1292/1268，OCR稳定仅标题Henteria Chronicles 3 v20 part1（按钮文字未识别）；关闭479/481/481ms回原/ownPid/残留0；未点菜单/裸启/翻译未验 |
| 3 | mz | [RPG.AI汉化.NTR] 樱子被夺走的故事 - 桜子寝取られ譚 Ver2.0 | MZ 樱子被夺走的故事 桜子寝取られ譚 Ver2.0：round9 H1.87.31无并发内置宿主轮r3 t8~32干净通过（foreign0/own H；子窗1264×822，luma108.12/108.19/108.30/108.16，colors1882/1922/1933/1928，OCR仅标题“樱子被夺走的故事…Ver2.0”，按钮文本OCR未识别；左右各94列暗带/内容约1076×822=1.309与原生813×621同比例，黑边非拉伸）；关闭370/372/372ms回原/ownPid/残留0；裸启未跑、未点菜单/翻译未验 |
| 4 | mz | [RPG.AI汉化] 不洁圣女 アンホーリーメイデン - Unholy maiden v1.08 | MZ 不洁圣女 Unholy maiden v1.08：round8 H1.87.30无并发内置WebView2宿主到主菜单（t8~28，OCR New game/Continue/Load/Options），关闭490ms回原/ownPid/残留0；round8b像素行列分析确认容器1264×822仅为上下黑边(顶56+底55行纯黑)，实际画布1264×711=1.7778与原生1280×720一致，**P1撤回**；裸启未跑/未点New game/翻译未验 |
| 5 | mv | [RPG.官中] 全員寝取2-NTRエージェント Ver26.08.21 | MV 全員寝取2-NTRエージェント：H1.87.30确认P0（内置WebView2宿主近黑luma1.07/20色，OCR Error Uncaught TypeError reading gameTitle；裸启NW.js正常主菜单）；**H1.87.31+81ec004最终版复核通过**——内置宿主t8~t40五帧稳定中文主菜单OCR 开始游戏/继续游戏/设置（子窗luma59.71~59.96/1097~1108色，无gameTitle/Hakabox错误、foreign0/own fg），关闭339ms回原/ownPid/残留0；裸启正常，未点菜单/翻译未验 |
| 6 | mv | [RPG.官中] 种付勇者传2 種付け勇者伝2 官方中文版demo | MV 种付勇者传2 官方中文版demo（0.657GB）：round14 H1.87.37无并发内置WebView2宿主轮通过到语言选择屏——子窗Intermediate D3D Window 1264×822；t8/16/24/32 foreign0/own H#24220，H Responding=True CPU7.23→7.25s WS335.8→332.5MB；luma4.51/4.57/4.57/4.52、std21.5~21.9、dark0.9405、colors57/58/58/57（深色选择语言界面非黑屏/无error），整窗+子窗OCR `[RPG.官中] 种付勇者传2 官方中文版demo / Select Language / JP / EN / English / ZH-TW`；关闭380/382/382ms回原/ownPid/残留0；到语言选择屏，未点进游戏/翻译未验（早期仅裸启，本轮H已验证） |
| 7 | unity | [SLG.官中] IVAV -2nd Girl-_Ver1.2.0 | Unity Mono IVAV -2nd Girl-_Ver1.2.0（12.062GB）：round13 H1.87.36无并发轮通过——嵌入UnityWndClass title IVAV2 1264×711/1.7778（t+6.63s）；t8/16白亮启动/成人警告页 luma249.24/249.45、std≈26~28、colors168，OCR title + “This game is intended for adults. Minors are prohibited from playing this game.”；t24~60语言选择屏 luma5.59/std31/dark0.9594/43色稳定，整窗/子窗OCR 日本語/English（非黑屏，无error）；全程foreignGtbox=[]/own fg；游戏Responding=True CPU1.44→2.50s WS176→199.7MB；关闭861ms回原/ownPid=True/残留0；仅到语言选择屏/未点进游戏/未验翻译，无裸启 |
| 8 | kirikiri | [汉化] 被侵犯的勇者IV～ANOTHER STORY～（犯され勇者IV～ANOTHER STORY～） | Kirikiri 被侵犯的勇者IV：game-compat-triage（裸启/旧版 P0）+ launcher-embed-fix |
| 9 | mv | A Nursery Tale Story | MV A Nursery Tale Story：game-compat-triage（裸启/H 内置宿主/关闭） |
| 10 | unity | A Small Village_v0.7 | Unity A Small Village：other-engines-compat / unity-compat（真实注入与提取） |
| 11 | unity | Above The Immortality Realm | Unity IL2CPP Above The Immortality Realm：本轮 library5 裸启+H 注入通过（仅到标题页） |
| 12 | unity | Adelaide_Inn_v1.0 | Unity Mono+Naninovel Adelaide_Inn_v1.0（顶层无AutoTranslator/ReiPatcher）：round9 H1.87.31无并发轮干净通过（嵌入UnityWndClass 1264×711/1.7778；t8白亮启动luma245.68/33色→t16/24稳定菜单luma80.62/77.59、colors501/498，OCR THE INN/English/NEW GAME/CONTINUE/CG GALLERY/SETTINGS/CREDITS/EXIT/Copyright@2019 NTRMAN；foreign0/own fg、游戏Responding=True CPU1.41→6.16s；关闭1538ms回原/ownPid/残留0）；仅到菜单，未点/翻译未验 |
| 13 | unity | Adelaide_Remake_v1.01 | Unity Mono+Naninovel+预装ReiPatcher/AutoTranslator Adelaide_Remake_v1.01：round8b r3无并发干净轮通过——嵌入UnityWndClass 1264×711，t8~16过渡→t24~40稳定菜单luma115.8~116.7/1568~1571色，OCR v1.01（中文）/开始/回忆/赞助/仅限成人/Copyright@2021 NTRMAN；foreign0/own fg、Responding=True CPU0.67→5.97s、关闭980ms回原/ownPid/残留0；round8 r1/r2污染作废；菜单中文归因预装补丁或内置未验，未点菜单/翻译未验 |
| 14 | unity | Arrival of the Goddess v1.05 | Unity Mono+Naninovel Arrival of the Goddess v1.05（3.281GB）：round12 H1.87.34+裸启曾同暗屏（旧）；round22 task167 H1.87.37实际安装版真机复验通过（**仅H1.87.37实际复验，H1.87.38未重测**）：真实UIA注入→Naninovel 0字节Settings可逆自愈（0B Settings.json改名.gtbox-empty-bak-20261222-234148-902，备份留玩家LocalLow不自动清理；重建Settings 1051B SHA FBB30D37…85569F3；GlobalSave.nson 2103B原hash未动；Player.log无NRE）；t10暗→t16 luma21.19/117色可读Start→t24 luma46.62/std35.27/dark0.0092/255色 OCR Press or Click anywhere to Start/Language English/Arrival of the Goddess…，t32/38稳；关闭1512ms回原/ownPid/残留0；真实LocalLow已镜像还原为原0B Settings（旧备份留外部after-run-profile，真实Saves无bak）；**自愈仅对严格0字节Naninovel Settings；外置默认LaunchGame真机入口未验（当前UI无绑定，仅编译+helper单测）；未点Start/主菜单/正文/翻译/存档/缩放；证据 docs\evidence\arrival-h18737-verify-2026-12-22.md + tools\compat-arrival\evidence\selfheal-h18737\** |
| 15 | twine | Ashfall RPG v0.6.4 | Twine Ashfall：game-compat-triage（WebFile 宿主/OCR/关闭通过） |
| 16 | unity | CampWithMomExtend | Unity Mono CampWithMomExtend：round11 H1.87.33无并发轮干净通过（嵌入UnityWndClass 1264×711/1.7778；t8暗启动luma5.88/14色→t16 Loading luma0.25/12色→t24/32英文菜单luma88.10/88.11、colors755/746，OCR Language English/Start/Continue/Gallery/Config/Quit/©2021 NTRMAN；foreign0/own fg、游戏Responding=True CPU0.59→3.84s WS116→197MB；关闭1066ms回原/ownPid/残留0）；仅到菜单/未点/翻译未验 |
| 17 | unity | Chona | Unity Mono Chona：round10 H1.87.32无并发长采样t10~85（foreign0/own fg，游戏Responding=True但CPU t20起冻结1.33s/WS135.7MB恒定）；嵌入UnityWndClass 1264×711，t10 luma0.19/7色→t20~85恒luma0.28/std5.16/dark0.996/15色，OCR仅Chona/Loading，≥90s未到菜单；**P0确认**：同副本裸启同参数t6成人警告OCR→t≈18~20s标题屏 luma113.05/728色 OCR Chona/English/Click Anywhere to Start/NTRMAN，至58s稳定；H关闭1010ms回原/ownPid/游戏残留0；未改产品/裸启未验翻译 |
| 18 | unity | ChristaAndTonyo | Unity Mono ChristaAndTonyo：round11 H1.87.33确认P0——无并发长轮long2 t10~85（foreign0/own fg，游戏Responding=True但CPU t20起冻结3.84s/WS250.5→250MB）嵌入UnityWndClass 1264×711恒luma0.19/std3.53/dark0.9967/7色、OCR仅标题/无菜单≥约92s；短轮t8曾luma2.43/22色成人警告OCR后t16/24 Loading luma0.28/15色；同副本裸启同参数t≈8启动暗屏→t≈14s英文主菜单luma78.56/443色 OCR Language English/Start/Continue/Extra/Config/Credits/Exit/©2025 NTRMAN，stabil至56s→样本正常，H嵌入加载停滞P0确认；H关闭1123ms回原/ownPid/残留0 |
| 19 | godot | Corrupting_your_Guild_Demo_0.3 | Godot Corrupting_your_Guild_Demo_0.3（实际仅单exe 1,450,635,952B≈1.35GB Godot4.7.2内嵌PCK；库RootDir合集14.435GB为父目录口径）：round13 H1.87.36长轮warm通过——嵌入Engine title Corrupting my Guild 1264×696/1.816（t+8.45s）；t10~120整窗OCR稳定18+成人门禁“Corrupting my Guild ADULTS ONLY 18+ … I am 18 or older · Accept / Decline and exit”（t10/20/30/50/70/80/90/105/120子窗luma30/std24.31/dark0/120色；t40/t60子窗裁切被他方桌面前台覆盖，foreign仍0，非游戏内容不作数）；foreignGtbox=[]全程、t10/20/30/40/80/90/105/120 fg=自身（t50/60/70 fg外部应用瞬时，仅注记）；游戏Responding=True CPU33.47→35.56s WS370MB；关闭1415ms回原/ownPid=True/残留0。冷启动首轮（首次缓存前）t8~60仅H占位页，~68s才触发嵌入日志，关闭时gameGone=-1残留PID368由finally清理（仅冷启动/关在加载中，非稳态缺陷）；warm长轮无残留；仅到18+门禁未点Accept/未验正文/翻译，裸启窗口确证Engine/Corrupting my Guild 1264×711但截图OCR被他方窗口覆盖不作内容证据 |
| 20 | unity | GALs_Naughty_Room_v1.1.0 | Unity IL2CPP GALs_Naughty_Room：new-games-unity-rpg + new-unity-xunity（嵌入/标题语言页/关闭） |
| 21 | godot | Going Flat | Godot Going Flat：godot-i18n-goingflat* / godot-safe-copy-visual（i18n 汉化画面验证） |
| 24 | vxace | LonaRPG | VX Ace LonaRPG：game-compat-triage（裸启/H 嵌入/关闭通过） |
| 25 | mz | Mogitate Bearing Fruit v1.01 | MZ Mogitate：mz-host-blackscreen / mz-recheck（黑屏根因修复+回归） |
| 26 | unity | Mother's_Lessons_v1.0（杂兵七夜汉化版本） | Unity Mono+Naninovel+预装ReiPatcher/AutoTranslator Mother's Lessons：round6 H1.87.28 无并发重测 pass（嵌入1264×711，t24~50菜单OCR稳定，关闭983ms回主窗、残留0）；首轮污染作废 |
| 27 | godot | ponedec-pinkie | Godot ponedec-pinkie：godot-real-compat / godot-safe-copy-visual / native桥回归 |
| 28 | unity | Portals Of Phereon | Unity Mono+BepInEx Portals Of Phereon：round6 H1.87.28 无并发长采样t10~110 pass（中文免责声明OCR/455色，关闭1473ms回主窗、残留0；H1.87.27近黑未复现）；禁Doorstop副本clean r2亦pass |
| 29 | godot | Project Hadal V0.2.5 | Godot Project Hadal V0.2.5（库ExePath Project Hadal V0.3141.exe，原件目录592MB含V0.2.5/V0.3141）：round15 H1.87.38真实注入一轮（隔离副本library5\games\hadal，V0.3141原件hash45EE130E…同原件未改/未重打包）——H PID15660启动V0.3141（--resolution1264x711 --windowed）；**t8~24加载重（CPU6.7→21.83s、WS296.8→415.9MB、私有升1.2GB、游戏Responding=False）且foreignGtbox=1（它方debug GTBox pid25636）/fg=dwm或它方，不作有效帧**；**t32~60 foreign0、fg=本游戏#18224(t32)/本H#15660(t45,60)，嵌入Engine title Project Hadal rect328,140,800×600(4:3原生)稳定，luma45.02/std38.73/dark0.25/colors220恒定，游戏Responding=True CPU22.38→23.73s WS437/私2GB；OCR空（无可读标题/菜单文字）**；关闭1523ms回原/ownPid/残留0。仅1轮试测：确认H1.87.38可启动/嵌入/渲染/关闭原版Godot4.5 exe（历史闸拦是安全重写副本专属，非原版注入）；未确认标题/菜单/可玩/正文/翻译。 |
| 30 | unity | RH2-Win64-Release | Unity Mono RH2-Win64-Release（RuralHomecoming2）：round12 H1.87.34无并发干净通过（嵌入UnityWndClass 最终client1264×711/1.7778；t8暗底启动图luma18.33/27色→t16 Loading luma0.25/12色→t24/32英文主菜单luma71.45/71.35、std45.8、dark≈0.0004、colors514/520，OCR Language English/Rural Homecoming 2/Start/Continue/Gallery/Config/Credits/Quit/©2021 NTRMAN；foreign0/own fg、游戏Responding=True CPU0.55→3.53s WS117.7→194.5MB；关闭1069ms回原/ownPid/残留0）；仅到菜单/未点/翻译未验 |
| 31 | godot | Sachiko's Theory of Happiness | Godot Sachiko's Theory of Happiness（单exe约199MB，Godot4.7.0）：round14 H1.87.37无并发注入通过到标题/菜单——游戏SachikoNoKoufukuron.exe PID26980于t+5.64s嵌入Engine title='幸子の幸福論' 1264×711/1.7778；t8/16/24/32/45/60 foreign0/own fg（t8本游戏#26980，t16~60本H#12256）；t8启动图luma111.64/std24.19/20色 OCR Honey Jam → t16~60菜单luma38.02/std≈41.9/dark≈0.12/35色，整窗OCR Sachiko's Theory of Happiness+日文菜单乱序（含設定/終了），子窗OCR同类日文；游戏Responding=True CPU5.02→7.05s WS264MB；关闭917/917/917ms回原/ownPid/残留0；未点进正文/未验翻译；早期仅安全副本裸启，本轮H已验证 |
| 32 | vxace | sayoko | VX Ace sayoko：game-compat-triage（裸启/嵌入比例/关闭通过） |
| 33 | unity | Seasons of Loss | Unity Mono Seasons of Loss v1.03：round9 H1.87.31无并发轮干净通过（嵌入UnityWndClass 1264×711/1.7778；t10/20/30加载暗屏luma0.25/12色、OCR仅Loading，t45/60到英文主菜单luma25.74/25.75、colors446/428，OCR Language English/Start/Continue/Gallery/Config/Credits/Quit/©2022-2025 NTRMAN；foreign0/own fg、游戏Responding=True CPU0.95→5.91s WS118.6→323.4MB；关闭866ms回原/ownPid/残留0）；慢加载约30-45s确认到菜单，仅到菜单/未点/翻译未验 |
| 34 | unity | Seed My Wife | Unity Mono Seed My Wife：round10 H1.87.32无并发r3干净通过（t10/20/30/45，foreign0/own fg；嵌入UnityWndClass 1264×711/1.7778；暗色菜单luma8.72/std10.84/dark0.5627/colors59恒定，host/child OCR language English/START/Seed/EXTRA/CONFIG/CREDITS/QUIT；游戏Responding=True CPU2.81→2.92s WS214→213.8MB；关闭1134ms回原/ownPid/残留0）；r1/r2被Sunmeadow foreignGtbox=1污染作废；仅到菜单/未点/翻译未验 |
| 35 | renpy | seeds-of-chaos-0.4.16-pc | RenPy seeds-of-chaos：game-compat-triage（裸启/嵌入/关闭通过；正文未验） |
| 36 | electron | Sunmeadow Ranch-win32-x64 | Electron Sunmeadow Ranch：electron-sunmeadow*（真机启动/翻译注入/DOM/关闭） |
| 37 | unity | Tenants_of_the_Dead_v1.08 | Unity Mono Tenants_of_the_Dead_v1.08：round8b H1.87.30无并发长采样t12~145：t12仍近黑(luma0.26/10色)→t25已菜单(luma38.54/422色)→t40~145稳定~38.1~38.8/427~437色，OCR Language/NTR TENANTS OF THE DEAD/Start/Extras/Config/Credits；foreign0/own fg、Responding=True、关闭927ms回原/ownPid/残留0；裸启同参数t6~12暗→t18~54同菜单(~38.8~39.2/394~407色)。→慢加载非黑屏，P0候选撤回/通过（仅到主菜单） |
| 38 | unity | The Lust Voyage v1.04 | Unity Mono The Lust Voyage：round6 H1.87.28 无并发clean r2 pass（嵌入1264×711，t24~36英文菜单OCR，关闭975ms回主窗、残留0）；首轮t24/36有外来GTBox污染作废；裸启通过 |
| 39 | unity | The_Queen_v1.1 | Unity Mono+Naninovel The_Queen_v1.1：round11 H1.87.33无并发r2干净通过（嵌入UnityWndClass 1264×711/1.7778；t8启动暗屏luma0.19/7色→t16/24/32稳定菜单luma147.44/std46.54/dark0.0002/1177色，整窗OCR中文 `继续游戏/设置/制作人员/新游戏/中文/For Adults Only/©2021 TRMA`；foreign0/own fg（r2 t8 fg=本游戏#11012、t16+本H#21744；r1 t8曾fg=Mobhent作废），游戏Responding=True CPU0.73→4.09s WS96→220→201MB；关闭1018ms回原/ownPid/残留0）；菜单中文为游戏自带/不归因H，未点/翻译未验 |
| 40 | unity | The_Rural_Homecoming_v1.0 | Unity Mono+Naninovel The_Rural_Homecoming_v1.0：round10 H1.87.32无并发干净通过（嵌入UnityWndClass 1264×711/1.7778；t8暗luma0.19/7色但整窗OCR已读成人警告；t16/24/32稳定菜单luma38.94/38.97/39.01、colors425/430/434，OCR The Rural Homecoming v1.02/Start/Continue/Scenarios/Config/Credits/Quit/©2019 NTRMAN；foreign0/own fg、游戏Responding=True CPU0.84→6.45s；关闭2192ms回原/ownPid/残留0）；仅到菜单/未点/翻译未验 |
| 41 | renpy | TheHeroine-0.1.6.5-pc | RenPy TheHeroine：renpy-brokensky-theheroine（旧中文游戏回归） |
| 43 | mv | 無知っ娘マオと堕落の街 | MV 無知っ娘マオと堕落の街 Ver1.00（1.494GB）：round11 H1.87.33无并发内置WebView2宿主t8/16/24/32（foreign0/own H#3668；子窗Intermediate D3D Window 1264×822，luma55.27/55.26/55.10/55.18、std≈70.7、dark0.5114、colors1873/1874/1869/1874；host OCR多为噪声“丶哆”，子窗OCR日文乱序含 `堕…落…街…始…統…`，无可读菜单选项但非黑屏/无错误）；H Responding=True；关闭430/432/432ms回原/ownPid/残留0；无裸启/未点菜单/翻译未验，仅到标题画面线索 |
| 46 | godot | agent_feminine_0.5.0 | Godot 4.4.1 agent_feminine：new-games-godot / safe-copy-visual（已有真机/静态覆盖） |
| 47 | mz | [RPG.AI汉化] 连公主大人也能做到 | MZ 连公主大人也能做到：new-games-unity-rpg / mz-nw-compat（既有覆盖） |
| 48 | generic | [RPG.AI汉化] 黄泉归来的索瓦蕾 黄泉下りのソワレ | Bakin/generic 黄泉归来的索瓦蕾：new-games-vn-custom + generic-capability（真机+WOLF识别） |
| 49 | mz | [RPG.官中] Abyssal_Erosion_v0.2.4 | MZ Abyssal_Erosion：mz-nw-compat / mz-recheck（nw 兼容修复回归） |
| 50 | vxace | [RPG.汉化] 鲁克斯利亚遗迹 | VX Ace 鲁克斯利亚遗迹：new-engines2 + vxace-blackscreen-fix（P0 修复+回归） |
| 51 | mv | [RPG] Elf of Hypnolust ver2.0 | MV Elf of Hypnolust：new-games-unity-rpg（既有真机覆盖） |
| 52 | vxace | [RPG] HeNTeRia Chronicles Chap.1 | VX Ace HeNTeRia Chronicles Chap.1：new-engines2（既有覆盖） |
| 53 | mv | [RPG] Naughty Tales of Rabbits - A cuckold RPG | MV Naughty Tales of Rabbits：new-games-unity-rpg（既有真机覆盖） |
| 54 | generic | [RPG] The Ruins of Mist and a Lone Swordsman | generic/WOLF The Ruins of Mist：new-games-vn-custom + generic-capability（既有覆盖） |
| 55 | renpy | [VN] BrokenSky-V0.7.1-win | RenPy BrokenSky：renpy-newgames-fix / body-verify2 / brokensky-theheroine（正文中文正证） |
| 56 | renpy | [VN] FromWifetoWench-Ch.9.2-pc | RenPy FromWifetoWench：renpy-newgames-fix / body-verify2（正文中文正证） |
| 57 | kirikiri | [VN] Kagachi-Sama, I Will Comfort You - Remaster | Kirikiri Kagachi：new-engines2（裸启/H 注入覆盖） |
| 58 | generic | Millhaven-v0.10.23-windows | generic/pygame Millhaven：new-games-vn-custom / generic-capability（既有覆盖；>5GB 本轮排除） |
| 59 | unity | Bastion v6d - Win | Unity Mono Bastion：new-unity-xunity / bastion-*（XUnity 正文/警告页/回归，最深入样本） |
| 60 | godot | Broken_Dreams_CorrectionalC-v0.4.2-windows | Godot 3.6.2 BDCC：godot-runcopy-bdcc-warnings（启动根因修复+回归） |
| 61 | generic | Genes_of_Glory_v0.6.0.3_WINDOWS | generic/Construct3 WebView2 Genes_of_Glory：本轮裸启+H 注入通过（菜单 OCR/关闭回主窗/残留0） |
| 62 | generic | HoleDweller44 | GameMaker/generic HoleDweller44：new-games-vn-custom（既有覆盖） |
| 63 | godot | JustanNPC0.2 | Godot JustanNPC：既有报告/task-114 列为已覆盖（Godot 桥/新游戏报告出现；本轮未重测） |
| 64 | srpg | Netoria Tactics Revolution Femboy Carwyn Patch 2 | SRPG Studio Netoria：new-engines2（裸启/H 注入/关闭） |
| 65 | generic | wifes_bedroom_v1.5_win | GameMaker/generic wifes_bedroom：new-engines2 + wifes-json-tolerance（尾逗号修复+隔离验收） |
| 66 | generic | Club Bifrost | generic Club Bifrost：new-games-vn-custom / generic-capability（既有覆盖） |
| 67 | mz | [RPG.官中] NTR_Hunter-1.4.0 | MZ NTR Hunter：new-games-unity-rpg（P0 process is not defined 修复）+ mz-nw-compat |
| 68 | mv | [RPG] Family_Legacy_DLC | MV Family Legacy DLC：new-games-unity-rpg（既有真机覆盖） |
| 69 | mz | [RPG] lioras-price-of-dignity-windows-0-9-0-public | MZ lioras：new-games-unity-rpg / mz-nw-compat（既有覆盖） |
| 70 | mz | [RPG] The_MilkmaidV0.9.1.6 | MZ The Milkmaid：new-games-unity-rpg（既有真机覆盖） |
| 71 | mz | [RPG] This goddess corrupted our horny world 0.3 | MZ This goddess corrupted...：new-games-unity-rpg（既有真机覆盖） |
| 72 | mz | [VN] The Garden of Glass v1.02 | MZ The Garden of Glass：new-games-unity-rpg（既有真机覆盖；4.964GB 本次未重测） |
| 73 | mv | My_Girlfriend_Advanced_to_the_Dancer_Class_and_She_Buffs_Everybody | MV Sana v1.2 / My Girlfriend Advanced to the Dancer Class（0.504GB）：round9 H1.87.31无并发内置宿主轮r3干净通过（t8/16/24子窗1264×822，实际画布816×624居中上下黑99行/左右黑224列与原生816×624同比例；luma67.34/67.21/67.44，colors626/621/627，OCR Sana v1.2… / New Game / Continue / Options；foreign0/own H、H Responding=True CPU6.88s；关闭345/346/346ms回原/ownPid/残留0）；r1/r2部分污染作废；仅到菜单/未点/翻译未验 |
| 74 | mz | NTR_fates_Anamnesis_v0.5.5_v3 | MZ NTR_fates_Anamnesis：new-games-unity-rpg（既有真机覆盖） |
| 75 | godot | Byte - Desktop Pet | Godot 4.7.1 Mono Byte - Desktop Pet：godot-run-copy-sidecar + new-games-godot（Mono 旁置修复/真机） |
| 76 | godot | Mobhent-0.2.4-pc | Godot 4.7.2 Mobhent：godot-native-bridge-m4 + new-games-godot（真机/原生回填） |
| 77 | mz | pokebreeder-update1-windows | MZ PokeBreeder：new-games-unity-rpg（既有真机覆盖） |
| 78 | mz | RJ01534777-An_NTR_Plan_Even_a_Princess_Can_Pull_Off | MZ RJ01534777：new-games-unity-rpg（既有真机覆盖） |
| 79 | godot | The Perfect Pair Shall Rise! | Godot The Perfect Pair Shall Rise：既有报告/task-114 列为已覆盖（本轮未重测） |
| 80 | mz | [RPG] Whispers of the Dark Elf | MZ Whispers of the Dark Elf：new-games-unity-rpg（既有真机覆盖） |

> 备注：本清单只做证据对照；`部分` 项与未测项均不应在发布说明中写成已测通过。
