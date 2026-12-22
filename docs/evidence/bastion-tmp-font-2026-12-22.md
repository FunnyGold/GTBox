# Bastion TMP 中文字体可行性再攻（XUnity 5.6.1 / TMP 1.4.0，2026-12-22）

> task-162；已加载并遵循 skill `ponytail`：本轮**不改任何主产品代码/版本**，只在 `tools\compat-new-unity-xunity\` 增最小 POC 源码/构建脚本、在外部隔离副本 `bastion-font-poc` 做试验、写本报告；未 commit/push/Release/签名、未联网下载未知二进制、未碰原件/H 真实数据。**结论：纯配置不可行；自写最小运行时动态字体 POC 已编译并被 BepInEx 加载，但 `TMP_FontAsset.CreateFontAsset(OS dynamic Font)` 返回 null（TMP 1.4.0 提示该 OS 动态 Font 无法提取字体数据），OCR 剧情仍豆腐块；本轮没有成功方案，不夸大。**

## 0. 结论摘要

| 项 | 实测结果 |
|---|---|
| 隔离环境盘点 | `bastion-r4`（后复制独立 `bastion-font-poc`）：BepInEx **5.4.23.2**；XUnity.AutoTranslator **5.6.1**（ProductVersion `5.6.1+7f1f3b9e8fc7d93a97734773804ba9c8fdf57714`；Core.dll 653824B）；游戏 `Unity.TextMeshPro.dll` 370688B；XUnity 日志 `Version of TextMesh Pro: 1.4.0`。 |
| config 字体键 | `OverrideFont=Microsoft YaHei`、`FallbackFont=Microsoft YaHei`（UGUI）；`OverrideFontTextMeshPro=`、`FallbackFontTextMeshPro=` 均空；`EnableTextMeshPro=True`、`Language=zh`、`FromLanguage=en`、`Endpoint=CustomTranslate`、`Url=http://127.0.0.1:18821/`。 |
| 游戏数据内 CJK TMP 资产 | 只读检索 `Bastion_Data`（`probe_strings.py`）：只命中 `Unity.TextMeshPro.dll` 里的 `TMP Settings` 字符串；未发现 `Microsoft YaHei`/`SimHei`/`Noto Sans`/`Arial Unicode` 等 CJK 字体资产或独立 CJK TMP FontAsset；资源里只有既有拉丁/TMP 字体/材质（`LiberationSans SDF` 等），无中文字形回退。 |
| 系统 CJK 字体 | 存在（未复制进仓库/游戏）：**Noto Sans CJK** OTF（`NotoSansCJK-Regular.otf` 16,558,780B、Black/Bold/DemiLight/Light/Medium/Thin；OFL 许可）；Microsoft YaHei（msyh.ttc 等，商业）、SimHei、SimSun、DengXian、KaiTi、FangSong、Microsoft JhengHei、思源宋体等。 |
| XUnity 是否支持字体名→动态 TMP | ❌ **不支持**。Cecil 只读反编译 `XUnity.AutoTranslator.Plugin.Core.dll` → `Fonts.FontHelper.GetTextMeshProFont(String)`（`evidence\tmp-font\il-XUnity-FontHelper.txt`）：仅 (1) `Path.Combine(GameRoot, name)` 存在时按 **AssetBundle**（`AssetBundle.LoadFromFile/CreateFromFile`）加载；(2) 否则 `Resources.Load` 按资源名找 TMP 字体资产；Core.dll 无 `CreateFontAsset`/`CreateDynamicFontFromOSFont`/`fallbackFontAssets` 引用。`OverrideFontTextMeshPro`/`FallbackFontTextMeshPro` 期望**游戏根目录内 asset bundle 路径**或 Resources 内资产名，不是字体名/字体文件路径。 |
| 纯配置真机试验 | 隔离副本 `bastion-font-poc` 备份 config 后设 `OverrideFontTextMeshPro=Microsoft YaHei`、`FallbackFontTextMeshPro=Microsoft YaHei`（无 POC 插件），H1.87.35 后端 + 全新隔离 LocalLow。BepInEx 日志：`Attempting to load TextMesh Pro font from internal Resources API.` → `Could not find the TextMeshPro font asset: Microsoft YaHei` → `Could not load fallback font for TextMesh Pro: Microsoft YaHei`。OCR（`run1b-config-only`）：警告页标题 `〖 GT 译 〗 Attention!` 已带标记、正文仍英文 `This game is intended FOR ADULTS ONLY! …`（与空配置基线相同）；主菜单 `〖 GT 译 〗 N ew` 等 UGUI 标签可读（来自 `OverrideFont=Microsoft YaHei`，与 TMP 配置无关）。此轮点击时序偏早未进到 New Game 剧情，因此该次无剧情 OCR；但字体错误 + IL 已证明配置无效，不能算成功。 |
| TMP 1.4.0 运行时动态 API 是否具备 | ✅ 具备：`TMP_FontAsset.CreateFontAsset(Font)` 与 `(Font, int, int, GlyphRenderMode, int, int, AtlasPopulationMode, bool)`；`TMP_Settings.fallbackFontAssets`；`TMP_FontAsset.fallbackFontAssetTable`；`TMP_Text.ForceMeshUpdate(bool,bool)`；`UnityEngine.Font.CreateDynamicFontFromOSFont(string, int)` / `(string[], int)`；`UnityEngine.TextCore.LowLevel.FontEngine.LoadFontFace(String, Int32)` / `(Font, Int32)` / `(Byte[], Int32)` 均存在。 |
| 最小本地 POC 插件 | 已写（仅工具源码，未进产品）：`tools\compat-new-unity-xunity\tmp-font-poc\TmpCjkFontPoc.cs` + `GtboxTmpCjkPoc.csproj` + `build.ps1`；用本机 SDK netstandard2.1 参考包 + 游戏 `Managed` Unity/TextMeshPro/BepInEx DLL 编译成功，**DLL 7680B，0 错误 0 警告**；只放隔离副本 `bastion-font-poc\BepInEx\plugins\GtboxTmpCjkPoc\`（副本备份于 `evidence\tmp-font\GtboxTmpCjkPoc.built.dll`）。 |
| POC 实际运行 | ❌ **失败（未成功创建字体回退）**。BepInEx 成功加载：`Loading [GTBox TMP CJK Font POC 0.1.0]`；插件日志 `[TmpCjkPoc] OS dynamic Font created: Noto Sans CJK SC`；随后 Player.log：`Unable to load font face for [Noto Sans CJK SC]. Make sure "Include Font Data" is enabled in the Font Import Settings.`；插件日志 `[TmpCjkPoc] TMP_FontAsset.CreateFontAsset returned null`。未注册 fallback、未改变字体。 |
| POC OCR（`run2-poc`，全新 LocalLow，全流程到 New Game 剧情） | 警告页 t=16：`〖 GT 译 〗 Attention! This game is intended FOR ADULTS ONLY! …`（标题已标记、正文英文）；主菜单 t=21/25/30 标记可读；New Game 面板 t=30/35：`〖 GT 译 〗 Sta rt`、`[GT 译 〗 Gall 10` 等；剧情 t=40/48/56/64：`DßT 囗 ÜBen: 囗 … T 囗 囗 O WeII, there it nGTCESki` —— **豆腐块未消失**，与 task-110 无 POC 基线 `STDDBen: STDDOh. Well, there it is. GTCESki`（OCR 噪声差异）本质一致，**没有可读中文新字形改善**。 |
| 事实澄清 | 本隔离样本中警告页**正文一直是英文未替换**（XUnity 5.6.1 TMP 警告正文不进翻译管线，task-110）；豆腐块发生在 **New Game 剧情 TMP 文本**（已被 XUnity 替换成带【GT译】的文本，但缺中文字形）。TMP 字体问题解决的是字形显示，不会自动翻译未进入翻译管线的警告正文。 |

## 1. 只读盘点证据

- 版本：`BepInEx\core\BepInEx.dll` FileVersion `5.4.23.2`；`BepInEx\plugins\XUnity.AutoTranslator\XUnity.AutoTranslator.Plugin.Core.dll` FileVersion `5.6.1.0`、ProductVersion `5.6.1+7f1f3b9e8fc7d93a97734773804ba9c8fdf57714`、653824B；Plugins 数量/目录只读。
- config（备份 `evidence\tmp-font\backup\AutoTranslatorConfig.r4-before.ini`）：字体键见上表；运行前副本为原始 r4 配置（TMP 键空）。
- Managed DLL 列表（`bastion-font-poc\Bastion_Data\Managed`）：`Unity.TextMeshPro.dll` 370688B、`UnityEngine.TextCoreFontEngineModule.dll` 51224B、`UnityEngine.TextCoreTextEngineModule.dll` 194072B、`UnityEngine.TextRenderingModule.dll` 38936B、`UnityEngine.UI.dll` 246784B、`UnityEngine.CoreModule.dll` 1266712B。
- 系统字体（注册表 `HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts` + `C:\Windows\Fonts` 只读）：Noto Sans CJK Regular/Bold/DemiLight/Light/Medium/Black/Thin OTF、Microsoft YaHei（msyh.ttc 等）、SimHei、SimSun、DengXian、KaiTi、FangSong、Microsoft JhengHei、思源宋体等。POC 仅在运行时按字体族名引用 OS 字体，**未复制任何字体文件进仓库或游戏副本**；Noto Sans CJK 为 OFL，Microsoft YaHei 等为商业字体（POC 未分发其数据）。

## 2. XUnity / TMP API 只读反编译要点

- `ilprobe il XUnity.AutoTranslator.Plugin.Core.dll FontHelper`：`GetTextMeshProFont(String)` IL 先 `Paths.get_GameRoot` + `Path.Combine` + `File.Exists`；存在则日志 `Attempting to load TextMesh Pro font from asset bundle.` 并 `AssetBundle.LoadFromFile/CreateFromFile`；否则 `Attempting to load TextMesh Pro font from internal Resources API.` + `Resources.Load`，失败打印 `Could not find the TextMeshPro font asset: …` 并返回 null。未见任何 OS 字体/动态字体创建分支。IL 保存：`evidence\tmp-font\il-XUnity-FontHelper.txt`。
- Core.dll `find` 对 `CreateFontAsset`、`CreateDynamicFontFromOSFont`、`fallbackFontAssets` 均无命中 → XUnity 自身不做动态创建/全局 TMP fallback 注入。
- `TMP_FontAsset` 方法（`ilprobe methods Unity.TextMeshPro.dll`）：`CreateFontAsset(Font)`（IL 发现它转调 `CreateFontAsset(font, 90, 9, 4165, 1024, 1024, Dynamic=1, multiAtlas=1)`）、完整重载、`TryAddCharacters`、`HasCharacter`、`fallbackFontAssetTable`、`atlasPopulationMode`；`TMP_Settings.fallbackFontAssets/defaultFontAsset`；`TMP_Text.ForceMeshUpdate(Boolean,Boolean)`。IL 存 `evidence\tmp-font\il-TMP-CreateFontAsset.txt`、`il-TMP-FontAsset-all.txt`。
- `TMP_FontAsset.CreateFontAsset(Font, …)` 开头即 `FontEngine.InitializeFontEngine()` + `FontEngine.LoadFontFace(arg0, arg1)`；返回 false 时 `Debug.LogWarning("Unable to load font face for [...]. Make sure \"Include Font Data\" is enabled in the Font Import Settings.")` 并 `return null`。这正对应 POC 的 `Noto Sans CJK SC` 失败。
- `FontEngine` 另有 `LoadFontFace(String, Int32)`、`LoadFontFace(Byte[], Int32)`、`LoadFontFace(Font, Int32)` 等重载（`il-FontEngine-LoadFontFace.txt`）；TMP 1.4.0 的 `CreateFontAsset` 只暴露 `Font` 参数（无 string path 参数）。

## 3. 隔离试验过程与真实结果

**准备**：`bastion-r4` → 复制为 `bastion-font-poc`（原件/`bastion-r4`/H 数据未碰）；`data-bastion-r4` → `data-tmp-font`（因复制后 exe 路径改变导致项目 ID 改变，重建 `data-tmp-font` 后把旧 r4 项目 234 条/31 译注入新 ID 的 project 文件，后端 18821 可服务）；CLI `bin\gtbox-r20.exe`（H1.87.35 副本，仅作后端）；备份 config/翻译/日志到 `evidence\tmp-font\backup\`。

1. **纯配置（`run1b-config-only`）**：设两个 TMP 字体键为 `Microsoft YaHei`，无 POC 插件；全新隔离 LocalLow（wrapper 备份真实 `LocalLow\Impy\Bastion`→junction 空目录→运行→恢复，`RESTORE real_exists=True orig_left=False`）。`run_e2e.py` 使用 H1.87.35 后端 18821、全屏 1920×1080、times `8,12,17,23,31,36,46,56`、actions `12:click:1145,792;19:click:205,80;27:click:1125,832`。结果：游戏正常启动、到警告页；后端启动比上轮慢导致 12s 点击未命中（t=14/17/23 仍在警告页，t=31 起在主菜单），**未进入 New Game 剧情**。OCR：警告标题 `〖 GT 译 〗 Attention!`、正文英文、主菜单标记可读（均与无字体配置相同）。BepInEx 日志（`evidence\tmp-font\backup\LogOutput.before-poc-run.log`）：`Version of TextMesh Pro: 1.4.0.`、`Attempting to load TextMesh Pro font from internal Resources API.`、`Could not find the TextMeshPro font asset: Microsoft YaHei`、`Could not load fallback font for TextMesh Pro: Microsoft YaHei`。**结论：纯配置无效，警告正文/主菜单无改善。**
2. **POC 插件（`run2-poc`）**：恢复 config 基线（TMP 两键空），安装自写 `GtboxTmpCjkPoc.dll` 到隔离副本 `BepInEx\plugins\GtboxTmpCjkPoc\`；同样后端/隔离 LocalLow（新 backup/fresh 目录 `locallow-poc-b2`? 实际 `locallow-poc-backup`/`locallow-poc-fresh`），times `16,21,25,30,35,40,48,56,64`、actions `21:click:1145,792;30:click:205,80;40:click:1125,832`（推迟点击使时序命中）。结果：流程成功进入 New Game 剧情；插件被 BepInEx 加载并运行但字体创建失败（见 §0/下文日志）；OCR 剧情仍 tofu。`run2-poc.out` 含正常关闭与 `RESTORE real_exists=True orig_left=False`（真实 LocalLow 时间戳保持 2026/12/22 0:14:57、0:45:09、0:49:19、0:49:09 未变）。
3. **POC 源码/构建**：`TmpCjkFontPoc.cs`：`Awake()` → `Font.CreateDynamicFontFromOSFont({"Noto Sans CJK SC","Noto Sans CJK JP","Microsoft YaHei","SimHei","DengXian","SimSun"}, 32)` → `TMP_FontAsset.CreateFontAsset(osFont)` → 若成功设置 `AtlasPopulationMode.Dynamic`、`ReadFontAssetDefinition()`、`SceneManager.sceneLoaded` + 每 0.75s 把 `_fallback` 加入 `TMP_Settings.fallbackFontAssets`、默认字体和全部已加载 `TMP_FontAsset.fallbackFontAssetTable`，对 `TMP_Text`（文本变化时）调 `ForceMeshUpdate(true,true)`。C# 文件注释含 `shortcut:` 说明仅 POC/按 OS 字体族名/不分发字体文件。构建：最初尝试 in-box csc 引用 .NET Framework 失败（Unity DLL 引用 netstandard 2.1），改为 SDK netstandard2.1 csproj+本机 `NETStandard.Library.Ref 2.1.0`，`dotnet build --artifacts-path <临时>` 成功 0 警告 0 错误，输出 7680B；`build.ps1` 可复现（不产出到仓库内，输出按参数放外部隔离副本）。`dotnet.exe` 构建进程 4.15s 正常退出；期间 lead 观察到的 pid23672（SDK10.0.403 MSBuild，父进程 26532 已不在）不是本轮卡住的构建（我的 dotnet 已结束）。
4. **实际 POC 日志**（`bastion-font-poc\BepInEx\LogOutput.log`、`Player.log` 于 `evidence\tmp-font\locallow-poc-fresh\`）：
   - `[Info : BepInEx] Loading [GTBox TMP CJK Font POC 0.1.0]`
   - `[Info :GTBox TMP CJK Font POC] [TmpCjkPoc] OS dynamic Font created: Noto Sans CJK SC`
   - `Unable to load font face for [Noto Sans CJK SC]. Make sure "Include Font Data" is enabled in the Font Import Settings.`
   - `[Error :GTBox TMP CJK Font POC] [TmpCjkPoc] TMP_FontAsset.CreateFontAsset returned null`
   - 未出现 fallback 注册/字体替换日志；无 BepInEx Error/崩溃（只有本插件 Error 返回 null 后停止）。
5. **POC 后配置/副本状态**：隔离副本 `bastion-font-poc\BepInEx\config\AutoTranslatorConfig.ini` 已恢复为 `OverrideFontTextMeshPro=`/`FallbackFontTextMeshPro=` 空；POC DLL 仅保留在隔离副本插件目录（tests 用外部副本，不在仓库/产品/原件中）；`bastion-r4`、原件、H 真实数据未改；`data-tmp-font` 只是外部隔离数据目录。无残留 Bastion/后端进程。

## 4. 技术结论与下一步（未验/边界）

- **纯配置路线闭环为不可行**：XUnity 5.6.1 + TMP 1.4.0 下 `OverrideFontTextMeshPro`/`FallbackFontTextMeshPro` 只认 asset bundle 或 Resources 资产名；XUnity 不调用 `TMP_FontAsset.CreateFontAsset`。要纯配置解决必须提供与 Unity 2021.3/TMP 1.4.0 兼容、含 CJK glyph 的 TMP FontAsset asset bundle（由 Unity Editor+TMP 生成；`--tmp-font` 安装路径已存在）；本机无 Unity Editor、无现成匹配 bundle。
- **本轮运行时动态创建 POC 已尝试但失败在第一步**：`Font.CreateDynamicFontFromOSFont` 能创建动态 `UnityEngine.Font`（`Noto Sans CJK SC`），但 TMP 1.4.0 的 `TMP_FontAsset.CreateFontAsset(Font)` 内部 `FontEngine.LoadFontFace(Font, 90)` 对 OS 动态 Font 失败（要求 Font Import Settings 的 Include Font Data；OS 动态 Font 无嵌入字节）→ 返回 null。不能把“具备 CreateFontAsset API”当成“可由系统字体名运行时创建成功”；本轮 OCR 豆腐块未改善，**没有可交付成功方案/POC**。
- **可能的后续（均未在本轮验证，需另立任务）**：
  1. 首选：在 Unity 2021.3.13f1+TMP1.4.0（或匹配版本）工程把合法 CJK 字体（如 Noto Sans CJK SC/OFL，需确认许可）做成 TMP FontAsset asset bundle；在隔离副本用现有 `--tmp-font`/手动 BepInEx\fonts + 配置验证剧情中文可读。
  2. 更深的本地 POC：`FontEngine.LoadFontFace(String path, Int32)` 或 `(Byte[], Int32)` 已在本机程序集中存在（`FontEngine.LoadFontFace(Font,Int32)` 对 OS 动态 Font 失败）；理论上可由插件读取合法 OS 字体文件字节/路径加载 face，再构造 `TMP_FontAsset`（反射设置 faceInfo/atlas/material/动态 population）或 Harmony 替换 `FontEngine.LoadFontFace(Font,Int32)` 路径映射，并把生成的 asset 加入 `TMP_Settings.fallbackFontAssets`。TMP1.4.0 无公开 string-path 的 `CreateFontAsset`，此路线需更多代码/兼容性验证，本轮未做，不能保证成功。
  3. 若只需翻译文本而非字体：警告正文未进 XUnity 管线是另一问题（task-110 已记录），字体 POC 即使成功也不会自动翻警告正文。
- **许可/安全**：POC 未复制/分发商业字体；Noto Sans CJK 为 OFL（可考虑作为后续 bundle 字体但需自行打包并遵守 OFL 声明）；Microsoft YaHei/SimSun 等为商业字体，不应随产品分发。动态加载 OS 字体属本机运行时引用；若未来做产品化需单独设计用户自备字体/许可提示。本轮未联网下载任何二进制。
- **未验**：没有成功渲染中文的 OCR 对照（POC 失败）；没有验证 FontEngine 按文件路径/字节创建或 Harmony 路线；未做真实 XUnity 读取 `\\` 转义真机回归（沿用 task-125/151 风险）；未查其它游戏/其它 TMP 版本。

## 5. 证据索引（`new-unity-xunity\evidence\tmp-font\`）

- 反编译 IL：`il-XUnity-FontHelper.txt`、`il-TMP-CreateFontAsset.txt`、`il-TMP-FontAsset-all.txt`、`il-FontEngine-LoadFontFace.txt`。
- 配置/基线备份：`backup\AutoTranslatorConfig.r4-before.ini`、`backup\GTBox-r4.txt`、`backup\LogOutput.before-poc-run.log`（含 XUnity TMP 字体加载错误）、`backup\_AutoGeneratedTranslations.r4.txt`。
- 试验运行：`run1-config-only.out`（首轮后端未启动，复制路径 project ID 不匹配；游戏未启动，失败原因非字体；仅保留记录）、`run1b-config-only.out` 及目录（纯配置 OCR/日志）、`run2-poc.out` 及目录（POC OCR/截图/日志）、`locallow-config-*`/`locallow-poc-*`（全新隔离 LocalLow 备份与 Player.log）、`manual-backend*.out/err`（手动检查后端命令用错参数，仅诊断）。
- POC DLL：`GtboxTmpCjkPoc.built.dll`（7680B，外部隔离副本同源）；源码/构建：`tools\compat-new-unity-xunity\tmp-font-poc\{TmpCjkFontPoc.cs,GtboxTmpCjkPoc.csproj,build.ps1}`。
