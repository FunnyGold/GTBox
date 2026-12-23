# 冷启候选静态只读调查（task-197，2026-12-23）

## 0. 结论（先看）

- **限定范围内没有“尚未运行过”的 Unreal Shipping 候选可供 chona 做 fresh Debug 极冷复测。** 只读扫描 `E:\Other\Game` 与 `H:\Game`（仅文件名/元数据；78s，61,707目录/1,266,697文件）仅发现 4 个真正的 UE `*-Win64-Shipping.exe`——全部在 `E:\Other\Game\魔女的侵袭` 四间 UTW，均按要求排除：**女巫之下 Beginnings** 是 Round20 已尝试且游戏自身 PAK Zlib 损坏崩溃；**黛博拉的房间**是 Round20 已实测（UnrealWindow 到 Language English 首屏，非全新）；**库洛的房间/泽恩的房间**虽然本代理未运行，但属任务明确列出的 UTW 已用/排除集合，不列为未运行候选。`H:\Game` 下**没有任何** `*-Win64-Shipping.exe`、`.ucas`/`.utoc` 或其它 Unreal 游戏目录（`H:\Game\Steam\...\Baldurs Gate 3\Data\*.pak` 44个大型 `.pak` 是 Larian 引擎 pak，不是UE；无 Shipping/.ucas/.utoc 证据）。**所以若必须“未跑过的UE”，结论是没有，建议如实告知lead/chona，不要拿已排除UTW或可疑repack硬凑。**
- 若允许**商业 Steam 已安装的大型单机游戏**（非UE，合法Steam安装，但从静态无法确认离线/DRM行为，且部分用户以前运行过→非真正OS级冷缓存），可作为 chona fresh Debug 冷启的**条件候选**：
  1. **Sid Meier's Civilization VI**（Firaxis/DirectX非UE；26.12GB；实际exe `...\Base\Binaries\Win64Steam\CivilizationVI_DX12.exe` 约20.4MB / `CivilizationVI.exe`约20.2MB）；合法Steam单机正版；有2KLauncher/LaunchPad（可能需2K账号/联网，直跑实际exe可绕但未验证）；**推荐优先级P1（若允许商业Steam且可接受可能需Steam/2K）**。
  2. **Baldur's Gate 3**（Larian Engine非UE；AppManifest SizeOnDisk 144.57GB；`...\bin\bg3.exe`106,809,920B / `bg3_dx11.exe`104,145,472B）；合法Steam单机；`bin\gold.2025-05-*.log`多条2025-05日志表明用户以前运行过（非真正全新冷缓存）；体量极大/冷启/shader开销大，可能需Steam/EULA/在线/云存档；**P1仅条件（若lead/user同意大商业游戏且Steam离线可用）**，否则过重/不够“fresh”。
  3. **Kenshi**（Ogre/MyGUI/Havok非UE；AppManifest11.47GB；`...\kenshi_x64.exe`36,718,592B）；合法Steam本地单机；但 `kenshi.log`/`save.log`/`Havok.log`/`save/` mtime2024-04 →用户以前运行过；Steamworks可能需Steam；**P2较大慢启候选，非fresh**。
  4. **Oxygen Not Included**（Unity Mono；2.85GB；`OxygenNotIncluded.exe`666,624B）；合法Steam单机；目录无Juij/BepInEx等可疑文件；未在报告出现，未见旧日志（是否用户跑过未知）；体量中小，冷启可能不算极慢；**P2安全备选（最干净）**。
  5. **The Scroll Of Taiwu**（Unity Mono；3.71GB；`The Scroll of Taiwu.exe`872,728B）；已有 `Logs/`/`Save/` mtime2024 →用户跑过；合法Steam单机；**P2/P3备选，不极冷**。
- **不建议/排除的商业Steam项**（静态证据）：
  - **Crusader Kings III**、**Victoria 3**：各自 `binaries/` 内有 `Juij_Steam.dll`/`Juij_Steam.json`/`Juij_Steam.config.json`/`Juij_Steam.log` 等 Steam 模拟/破解组件（HOI4同理 `SmokeAPI.dll`+`Juij_Steam.dll`）→**可疑crake/repack，排除**，即使它们11~14GB很诱人。
  - **Hobo: Tough Life**（9.5GB Unity IL2CPP，根有未知 `baselib.dll` 499,848B，类似其它可疑保护/loader）→不推荐/安全存疑，未核来源。
  - **Lethal Company**：根有 `BepInEx/`、`winhttp.dll`、`doorstop_config.ini`、`NVUnityPlugin.dll`、`mods.yml`、`_state` 等mod注入/改写（且联机合作）→排除。
  - **Astral Party / MahjongSoul**：IL2CPP + `baselib.dll` + 明显在线多人/麻将联网；**Draw & Guess** 在线联机；**Muse Dash** IL2CPP节奏/在线功能；均不推荐冷启。
  - **Hearthstone (Battle.net)**、**MapleStory (Nexon)**、**Minecraft (PCL2)**：需平台账号/网络登录，排除；**LDPlayerx64**安卓模拟器、**Lossless Scaling/wallpaper_engine**工具、Cheat Engine/MTool/Dxwnd等其它工具非游戏，排除。
  - **Enter the Gungeon(0.31GB)/Stardew Valley(0.64GB)** 太小且无大幅冷启价值；未选。
- **全流程仅只读**：未启动任何游戏/GTBox、未复制/未清缓存/未编辑/未备份/未联网；只读取目录/文件元数据/AppManifest（及少量日志文件名时间），未运行/未逐一解析大型二进制；报告仅写本文件。候选的 Steam/DRM/离线可用性**未实际验证**（需chona fresh Debug真机试才知道），不夸大。

## 1. 搜索范围与方法

| 项 | 结果 |
|---|---|
| 扫描根 | `E:\Other\Game`、`H:\Game`（限定这两根，不扫全盘） |
| 方法 | Python `os.walk` 仅枚举路径/文件名/大小，剪枝 `H:\Game\LDPlayerx64`、`PCL2`、`H:\Game\Other` 各工具/GTBox目录与 `Battle.net\Battle.net` 平台本体；Steam `steamapps\common` 全部游戏目录只读枚举顶层exe/子目录exe；读取 `Steam\steamapps\appmanifest_*.acf` 的 name/installdir/SizeOnDisk（appmanifest字段LastUpdated未取到） |
| 扫描量/耗时 | **61,707目录 / 1,266,697文件 / 78.0s** |
| 匹配 `*shipping*.exe`/`Unreal/UE4/UE5` 的exe | **仅5条**：1条是 `UTW_Beginnings_Ver1_8\Engine\Extras\Redist\en-us\UE4PrereqSetup_x64.exe`(41MB UE4运行库安装器，不是游戏)，其余4条为UTW四间Shipping exe（全排除，见表） |
| 大于50MB的 `.ucas/.utoc/.pak` | 44条：4条UTW（Deborah等）+ 其余约40条均 `H:\Game\Steam\steamapps\common\Baldurs Gate 3\Data\*.pak`（Larian pak）；**H:\Game 无 `.ucas/.utoc`，无UE Shipping exe** |
| 是否有未运行UE | **没有可推荐项**；E盘UTW四间均排除（下详）；H盘无UE游戏 |

### 1.1 找到的UE Shipping（全部排除）

| 游戏/绝对exe路径 | exe大小 | 目录/引擎证据 | 状态/排除原因 |
|---|---:|---|---|
| UTW Beginnings 1.8：`E:\Other\Game\魔女的侵袭\女巫之下\UTW_Beginnings_Ver1_8\UTW_Beginnings\Binaries\Win64\UTW_Beginnings-Win64-Shipping.exe` | 94,660,096B | UE4（Engine/Content/Paks/UTW_Beginnings-WindowsNoEditor.pak7,098,726,559B+PDB） | Round20已尝试；游戏自身PAK Zlib `Z_DATA_ERROR/corrupted` 崩溃（非H）；已用/不可用 |
| UTW Deborah's Room 0.1：`E:\Other\Game\魔女的侵袭\黛博拉的房间\Deborah's Room 0.1\UTW_Gothic\Binaries\Win64\UTW_Gothic-Win64-Shipping.exe` | 136,591,360B | UnrealWindow；`UTW_Gothic-Windows.pak`70,396,692B+`.ucas`1,888,184,752B+`.utoc`；Round20真实实测 | **已测**（warm嵌入Language English首屏）；非未运行 |
| UTW 库洛的房间：`E:\Other\Game\魔女的侵袭\库洛的房间\PC\UTW_Gothic_KurosRoom_Ver_0_5_2\UTW_Gothic\Binaries\Win64\UTW_Gothic-Win64-Shipping.exe` | 136,587,776B | UnrealWindow `UTW_Gothic`；`.ucas`2,442,968,624B+`.pak`71,847,764B+`.utoc` | **任务明确列UTW已用/排除集合**；本代理未实测不冒称已测/未跑 |
| UTW 泽恩的房间：`E:\Other\Game\魔女的侵袭\泽恩的房间\UTW_Gothic\Binaries\Win64\UTW_Gothic-Win64-Shipping.exe` | 137,013,248B | UnrealWindow；`.ucas`2,740,217,584B+`.pak`70,552,285B | 同上，任务排除集合；未实测 |

（UTW四间外的其它E:\Other\Game候选已在此前实际triage或安全跳过；本次只读不再复测。已测列表：Arrival/Corrupting/Bastion/EroDungeons/Maze Cave2/COC2/Sunmeadow/Magical Monstergirls/IsekaiNTRInn/ERAGame-era-ntr/UnisonCode/UTW Deborah&Beginnings/WOLF変態兎頭巾&Ruins/FromWifetoWench(VN Ren'Py)/HeNTeRia Chap1(VXAce)等；安全跳过：SiNiSistar2/OkazuMaker/八星帝HSP/対魔忍官中/AnimationDL等。）

## 2. 其它大型/慢启候选（非UE，Steam已安装商业游戏；按推荐度）

| 优先级 | 候选/绝对exe路径 | exe大小 | 目录大小/引擎/安全静态证据 | 是否曾运行过/注意 |
|---|---|---:|---|---|
| **P1条件** | **Sid Meier's Civilization VI**：`H:\Game\Steam\steamapps\common\Sid Meier's Civilization VI\Base\Binaries\Win64Steam\CivilizationVI_DX12.exe`（另有同目录`CivilizationVI.exe`DX11 20.2MB、`FiraxisBugReporter.exe`2.4MB、`2KLauncher\LauncherPatcher.exe`7.4MB、`LaunchPad\LaunchPad.exe`1.9MB） | 约20.4MB（DX12）/20.2MB（DX11） | AppManifest `SizeOnDisk` **26.12GB**；Firaxis/DirectX非UE（`Base\Binaries\Win64Steam`、DLC/ArtAssets）；合法Steam正版安装目录（无Juij/SmokeAPI/BepInEx等可见crack/mod）；本地单机策略游戏，大型慢启候选 | 未见本代理报告/日志；是否用户运行过未知；2KLauncher/LaunchPad可能要求2K账号/联网/更新，直跑实际exe是否离线可启**未验证**；Steam DRM可能存在，需chona实测。**若允许商业Steam且Steam离线可用，推荐优先试它（26GB大但比BG3可控）。** |
| **P1条件** | **Baldur's Gate 3**：`H:\Game\Steam\steamapps\common\Baldurs Gate 3\bin\bg3.exe`（或`bin\bg3_dx11.exe`；另有`Launcher\LariLauncher.exe`） | 106,809,920B（bg3.exe）/104,145,472B（bg3_dx11.exe） | AppManifest `SizeOnDisk` **144.57GB**；Larian Engine（Data下大量Larian `.pak`，如Gustav.pak13.19GB、Voice.pak15GB等；非UE无Shipping/ucas）；合法Steam安装；单机大RPG；最可能真正冷启很慢/加载重 | `bin\gold.2025-05-*.log`多条2025-05日志→**用户以前运行过**（非OS级全新冷缓存）；144.6GB体积/启动/内存/Steam/EULA/云存档/在线要求重；仅lead/user明确同意且Steam离线可用时考虑，否则不优先 |
| **P2** | **Kenshi**：`H:\Game\Steam\steamapps\common\Kenshi\kenshi_x64.exe` | 36,718,592B | AppManifest **11.47GB**；Ogre引擎（`OgreMain_x64.dll`、`MyGUIEngine_x64.dll`、Havok/PhysX/OIS64等）、非UE；合法Steam；本地单机沙盒RPG，较大慢启 | 根有 `Havok.log`/`MyGUI.log`/`kenshi.log`/`save.log`/`save/` mtime2024-04-24等→用户以前运行过（非fresh）；`Steamworks.NET.dll`/`steam_api64.dll`/`steam_appid.txt`→可能需Steam；无可见crack/mod |
| **P2（较干净）** | **Oxygen Not Included**：`H:\Game\Steam\steamapps\common\OxygenNotIncluded\OxygenNotIncluded.exe` | 666,624B | AppManifest **2.85GB**；Unity Mono（`UnityPlayer.dll`+`MonoBleedingEdge`+`OxygenNotIncluded_Data`）；合法Steam；本地单机基地建设；目录顶层未见baselib/Juij/BepInEx/crack | 未见旧日志/报告（用户是否运行未知但不冒称全新）；体积较小冷启可能不够慢，但安全/干净，可作**不碰商业大型/Steam问题的备选** |
| **P3** | **The Scroll Of Taiwu / 太吾绘卷**：`H:\Game\Steam\steamapps\common\The Scroll Of Taiwu\The Scroll of Taiwu.exe`（另有`TaiwuLauncher.exe`138KB） | 872,728B | AppManifest **3.71GB**；Unity Mono（UnityPlayer.dll+MonoBleedingEdge、Data）；合法Steam单机；无可见crack | 根有`Logs/`/`Save/`/`Mod/` mtime2024→用户以前运行过；3.7GB中小，不极冷 |
| **不推荐/安全注意** | **Hobo: Tough Life**：`H:\Game\Steam\steamapps\common\Hobo Tough Life\HoboRPG.exe` | 653,824B | AppManifest **9.5GB**；Unity IL2CPP（GameAssembly.dll/UnityPlayer.dll）+根**`baselib.dll` 499,848B**未知保护/loader（与其它可疑baselib样本相似）；`Logs/` mtime2024-12 | 未知loader/可能防护，按安全规则不列首选；未验证 |
| 排除 | **Lethal Company**：`...\Lethal Company\Lethal Company.exe` | 666,624B | 1.34GB Unity；根有 **BepInEx/、winhttp.dll、doorstop_config.ini、NVUnityPlugin.dll、mods.yml、_state** →mod注入/改写；联机合作 | 排除（mod/在线） |
| 排除 | **Crusader Kings III** `binaries\ck3.exe`87,857,784B / **Victoria 3** `binaries\victoria3.exe`87,176,192B / **Hearts of Iron IV** `hoi4.exe`51,017,848B | 约51~88MB | CK3 14.26GB、Vic3 11.08GB、HOI4 5.68GB；Clausewitz引擎非UE；但 **binaries有 `Juij_Steam.dll`/json/log（HOI4另 SmokeAPI.dll、Juij_Steam.dll、Juij_免责声明）→Steam模拟/破解repack** | **可疑crack，排除** |
| 排除 | Astral Party `AstralParty.exe`653KB / MahjongSoul `Jantama_MahjongSoul.exe`661KB / Draw & Guess / Muse Dash / Battle.net Hearthstone / Nexon MapleStory / PCL2 Minecraft | — | 前3有`baselib.dll`/IL2CPP或在线联机；Hearthstone/MapleStory/Minecraft需平台账号/联网；LDPlayer模拟器；Lossless Scaling/wallpaper_engine工具；Enter the Gungeon0.31GB/Stardew Valley0.64GB太小 | 排除/不推荐 |

### 2.1 给 chona/lead 的实施建议（仅候选，不启动验证）

1. **若必须“未跑过UE”**：本轮结论是 **没有**；不要用UTW库洛/泽恩（任务明确排除且本代理未验证）、也不要用损坏的Beginnings或已测Deborah。
2. **若可以为 fresh Debug 用商业Steam大型单机**：静态上最合适先试 **Sid Meier's Civilization VI DX12实际exe**（26.12GB、Firaxis、大启动、目录无crack证据）；需接受Steam/2KLauncher可能联网/账号、可能直接exe不能离线启动的未知；其次才考虑 **Baldur's Gate 3**（144.57GB/已有用户2025日志/Steam/EULA，资源极重，不够fresh）。
3. **若希望尽量不卷入Steam/大商业风险**：先试 **Oxygen Not Included**（2.85GB Unity Mono，目录干净、单机；但冷启未必极慢）；Kenshi/Taiwu有大用户运行痕迹且Steamworks。**任何实际启动由chona fresh Debug/lead决定，均需独立数据、不复制/不备份、不碰真实用户存档（若使用Steam商业游戏尤其注意存档/云归档属主用户数据）**。
4. 以上均未启动/GUI未触；`Baldurs Gate 3`/`Kenshi`/`Taiwu`旧日志仅证明用户曾运行（不证明H跑过）；`Civ VI`/`Oxygen Not Included`无旧日志证据不等于从未运行。Steam/DRM/离线可启性、是否需账号及冷启时长均**未验证**，需真机实测；本调查只给静态优先级与安全标记。

## 3. 只读与排除声明

- **全程只读**：未启动任何游戏/GTBox（没有任何launch/execute/start命令，只有目录枚举/元数据/文本报告解析）；未复制/备份/清缓存/编辑任何文件；未联网；未改产品/版本；仅新增本报告 `docs\evidence\cold-candidate-scan-2026-12-23.md` 及外部审计静态清单 `H:\File\DeepSeek\gtbox-audit-20261223\logs\{scan-unreal-roots.txt, steam-game-inventory.txt, steam_inventory.py}`。
- 范围限制：只扫 `E:\Other\Game` 与 `H:\Game`；跳过了平台本体/工具/模拟器目录（不是游戏）；未扫C盘用户目录/其它盘；目录大小来自Steam AppManifest `SizeOnDisk`（不是本代理递归求和）；exe大小来自`stat`；引擎由目录结构/文件名/既有知识静态判定，未解析二进制；旧日志mtime只能推断用户以前运行过，不能证明“绝对从未运行”；未验证Steam/DRM/在线/EULA/杀软。
- 已测/安全跳过名单来自 `H:\File\DeepSeek\GTBox\docs\evidence\library-actual-triage{16..21}-2026-12-23.md` 等；本报告只读该目录清单/报告，不修改产品/文件。结尾：**无未跑UE；商业Steam大型候选条件推荐Civ VI/BG3，较干净备选Oxygen Not Included。**
