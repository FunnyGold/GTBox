# Bastion TMP 更深 POC2：Harmony 将 OS 动态 Font 的 `FontEngine.LoadFontFace(Font,size)` 重定向到真实 Noto Sans CJK OTF 文件，成功动态创建 TMP 字体并让剧情中文标记可读（2026-12-22）

> task-166；先重新加载并遵循 skill `ponytail`：最小实验，只改 `tools\compat-new-unity-xunity\tmp-font-poc\` 外部隔离副本/证据/本报告；不改主产品/版本、未 commit/push/Release/签名、未联网下载未知二进制、未碰原件/H 真实数据、未复制大字体进仓库。**结果：POC2 成功。** 在隔离 `bastion-font-poc` 真机到 New Game 剧情，t=40.6/48/56/64 四帧 OCR 豆腐块消失，`【GT译】` 标记与对白文字已渲染为可读字形（OCR 对小号中文「译」有误识为 ST/GT，但不再有缺字 `囗`/`Ü` 方块，英文对白与 `Skip` 可读）；日志证明 `FontEngine.LoadFontFace(path,90)=Success`、`TMP_FontAsset.CreateFontAsset(osFont)=ok`、fallback 注册/字符填充成功、0 Error、正常关闭。

## 0. 结果摘要

| 项 | 实测 |
|---|---|
| 上一轮失败点（task-162） | `Font.CreateDynamicFontFromOSFont` 得到的 OS 动态 `Font` 传给 `TMP_FontAsset.CreateFontAsset(Font)`：TMP1.4.0 内部 `FontEngine.LoadFontFace(Font,90)` 失败（Player.log `Unable to load font face ... Include Font Data`）→ 返回 null → tofu 不变。 |
| 本轮 IL 新确认 | `FontEngine.LoadFontFace(Font, Int32)` 是**可 Harmony patch 的托管包装**（IL：`LoadFontFace_With_Size_FromFont_Internal(Font, Int32)`）；`FontEngine.LoadFontFace(String, Int32)` 与 `(Byte[], Int32)` 重载存在；TMP `CreateFontAsset(Font)` 及所有动态 glyph 取字路径（`get_sourceFontFile()/m_SourceFontFile` + `m_FaceInfo.pointSize`）都调用 `FontEngine.LoadFontFace(Font, Int32)` 同一个重载。 |
| 本轮方案 | **最小 Harmony 前缀**：只对插件自己创建的 `_osFont` 引用拦截 `FontEngine.LoadFontFace(Font, int)`，改为调用真实系统字体文件 `C:\Windows\Fonts\NotoSansCJK-Regular.otf` 的 `FontEngine.LoadFontFace(path, pointSize)`；随后照常调用 `TMP_FontAsset.CreateFontAsset(osFont)`（无需反射手填 TMP 字段）→ 设置 Dynamic、`ReadFontAssetDefinition()` → 加入 `TMP_Settings.fallbackFontAssets`、默认字体和所有已加载 `TMP_FontAsset.fallbackFontAssetTable` → 对 `TMP_Text` 先 `_fallback.TryAddCharacters(txt, out missing)` 再 `ForceMeshUpdate(true,true)`。 |
| 字体文件加载 | `C:\Windows\Fonts\NotoSansCJK-Regular.otf`，16,558,780 字节（系统已装 OFL Noto Sans CJK，未复制到仓库/游戏）；`FontEngine.InitializeFontEngine() = Success (0)`；**`direct FontEngine.LoadFontFace(path,90) = Success (0)`**。未使用 bytes 分支（path 已成功）；`using System.IO` 仅读路径/文件信息，无大文件写入仓库。 |
| TMP 创建与 fallback | `TMP_FontAsset.CreateFontAsset(osFont) = ok patchCalls=2 patchSuccess=2`；动态资产 `GTBoxPoc2CjkFallback`：`face=Noto Sans CJK/Regular pointSize=90 atlas=1024x1024`；`fallback registered: globalAdded=1 fontTables=5 textsUpdated=6`；`after text update: updated=6 missingChars=0 fallbackCharacters=23 patchCalls=5 patchSuccess=5`（后续 `ForceMeshUpdate`/动态取字继续走前缀并成功）。 |
| 真机 OCR 对比（剧情 t=40.6/48/56/64） | **POC1/无POC 基线**（task-110/162）：`DßT 囗 ÜBen: 囗 … T 囗 囗 O WeII, there it nGTCESki`（中文前缀豆腐块，对白被吞字）。**POC2 run3** 四帧一致：`〔 ST 译 〕 Ben: … 〖 ST 译 〕 Oh. WeII, there it is. 〔 GT 译 〕 。 Skip` —— **缺字 `囗`/`Ü` 方块消失**，`Ben:`/`Oh. Well, there it is.`/`Skip` 英文可读；`【GT译】` 的三个字符/括号已实际渲染（Windows OCR 把小号「译」误识为 `ST`/`GT` 属 OCR 识别误差，不是字体缺字；中文渲染由日志 + OCR 字符结构 + 截图证据支持；本模型无图像输入，未做人工目检，不声称 OCR 100% 正确）。 |
| 其它界面/警告页 | 警告页 t=16：`〖 GT 译 〗 Attention!`（标题带标记，原已可读）、正文仍英文 `This game is intended FOR ADULTS ONLY! …`（XUnity 管线问题，非字体）；主菜单/New Game 面板 t=21/25/30/35 与原 UGUI 中文正常一致，无新异常。 |
| 进程/关闭/隔离 | `afterClose {"alive":false,"exitCode":0,"waitedSeconds":0.4}`、`final {"gameAlive":false,"gameExitCode":0,"backendAlive":false}`；无残留 Bastion/后端进程；`RESTORE real_exists=True orig_left=False`，真实 LocalLow 原文件时间/大小未变（00:14:57/00:45:09/00:49:19/00:49:09）。BepInEx 日志 **0 Error**；2 条 Warning 都是既有 XUnity/HarmonyX `TMP_Text_SetCharArray_Hook3` 缺方法警告（task-103 已记录，与本 POC 无关）。 |
| 配置/许可/是否产品化 | 隔离副本 config `OverrideFontTextMeshPro=`/`FallbackFontTextMeshPro=` 仍空（**未改配置**，POC 全靠运行时 Harmony+动态字体资产）；POC2 DLL 仅放隔离副本 `bastion-font-poc\BepInEx\plugins\GtboxTmpCjkPoc2\`（POC1 目录移出 disabled）；Noto Sans CJK 为 OFL 系统字体，仅运行时读取系统路径、未复制/分发字体文件；POC2 代码只含路径/族名。**未进产品/版本**。 |

## 1. 只读 IL 依据（TMP 1.4.0 / UnityEngine.TextCoreFontEngineModule）

- `evidence\tmp-font\il-FontEngine-LoadFontFace.txt`：`FontEngine.LoadFontFace(Font, Int32)` 为托管方法，IL 调用 `FontEngine.LoadFontFace_With_Size_FromFont_Internal(Font, int)`（extern）；另有 `LoadFontFace(String)`, `LoadFontFace(String, Int32)`, `LoadFontFace(Byte[])`, `LoadFontFace(Byte[], Int32)`, `LoadFontFace(Font, Int32, Int32)` 等重载。
- `evidence\tmp-font\il-TMP-CreateFontAsset.txt`：`TMP_FontAsset.CreateFontAsset(Font)` → `CreateFontAsset(font, 90, 9, GlyphRenderMode 4165, 1024, 1024, AtlasPopulationMode.Dynamic=1, multiAtlas=1)`；完整重载开头 `InitializeFontEngine()` + `LoadFontFace(Font, pointSize)`；失败 `Debug.LogWarning("Unable to load font face for [...]. Make sure \"Include Font Data\" is enabled...")` 并 `return null`。
- `evidence\tmp-font\il-TMP-FontAsset-all.txt`：动态取字多个方法均 `get_sourceFontFile()/ldfld m_SourceFontFile` + `m_FaceInfo.pointSize` → `FontEngine.LoadFontFace(Font, Int32)`（如 `TryAddCharacters`/`TryAddGlyphsToAtlas` 路径），所以只需 patch `LoadFontFace(Font,Int32)` 一个重载即可同时让 CreateFontAsset 与后续动态 glyph 填充读取真实字体文件。
- 结论：**不需要手写反射构造 TMP_FontAsset/m_FaceInfo**；只需 Harmony 重定向 FontEngine 的 `Font`→`path` 加载（path 已在 POC2 日志返回 Success 0），TMP 自己按原 IL 创建/填充资产。如果要把该方法做成通用产品级方案，还需处理更多重载/TTC faceIndex/许可与字体回退策略（未做，仅 POC）。

## 2. POC2 实现（`tools\compat-new-unity-xunity\tmp-font-poc\`）

- `TmpCjkFontPoc2.cs`（`GtboxTmpCjkPoc2`，BepInPlugin `gtbox.poc.tmpcjk2` 0.2.0）：
  1. `Awake`：在 `Environment.SpecialFolder.Fonts` 找 `NotoSansCJK-Regular.otf`（候选 Medium/Bold），日志路径/字节；`FontEngine.InitializeFontEngine()`、`LoadFontFace(path,90)` 记录 ReturnCode（Success=0）；若 path 失败则尝试 bytes `LoadFontFace(byte[],90)`（本轮 path 已成功，bytes 未走）。
  2. `Font.CreateDynamicFontFromOSFont({"Noto Sans CJK SC","Noto Sans CJK JP","Microsoft YaHei","SimHei"},32)` 创建 OS 动态 `Font`（供 TMP 作为 sourceFontFile 与类型识别）；安装 Harmony `new Harmony("gtbox.poc.tmpcjk2").Patch(FontEngine.LoadFontFace(Font,int), prefix: FontLoadPrefix)`。
  3. `FontLoadPrefix(Font font, int pointSize, ref FontEngineError __result)`：仅当 `ReferenceEquals(font,_osFont)` 时调用 `FontEngine.LoadFontFace(_fontPath, pointSize)`（或 bytes）并 `return false` 跳过原方法；其它 Font 调用返回 true 原样走原生逻辑。
  4. `TMP_FontAsset.CreateFontAsset(_osFont)` → 成功；`name="GTBoxPoc2CjkFallback"`；`atlasPopulationMode=Dynamic`；`ReadFontAssetDefinition()`。
  5. `Apply`（Awake/场景加载/每 0.75s）：把 fallback 加入 `TMP_Settings.fallbackFontAssets`、`TMP_Settings.defaultFontAsset.fallbackFontAssetTable` 与 `Resources.FindObjectsOfTypeAll<TMP_FontAsset>()` 各自 fallback 表；对 `TMP_Text` 文本变化项：`_fallback.TryAddCharacters(txt, out missing)` 预填动态字形，再 `t.ForceMeshUpdate(true,true)`。日志输出 patchCalls/patchSuccess/missingChars/fallbackCharacters。
- `GtboxTmpCjkPoc2.csproj`：netstandard2.1，引用 BepInEx.dll、0Harmony.dll（HarmonyX 2.x，BepInEx core 自带）、UnityEngine/TextMeshPro/TextCore/TextRendering/UI 程序集；`build.ps1` 新增 `-Project` 参数（默认 `GtboxTmpCjkPoc2.csproj`），临时 artifacts 输出后复制 DLL 到指定外部路径；`dotnet build` **0 warning 0 error，3.70s，DLL 12,288 字节**（副本与 `evidence\tmp-font\GtboxTmpCjkPoc2.built.dll` 同为 12288B）。
- 隔离副本操作：旧 POC1 `BepInEx\plugins\GtboxTmpCjkPoc` 移至 `evidence\tmp-font\poc-plugin-v1-disabled`；只装 `GtboxTmpCjkPoc2\GtboxTmpCjkPoc2.dll`；config TMP 两键为空（未改）；日志/配置备份在 `evidence\tmp-font\backup\`；未改 `bastion-r4`/原件/H 数据/主产品。

## 3. 真机运行（`run3-poc2`）

命令（tools 目录下）：
`python run_with_fresh_locallow.py --backup evidence\tmp-font\locallow-poc2-b2 --fresh evidence\tmp-font\locallow-poc2-f2 -- python run_e2e.py --cli <iso>\bin\gtbox-r20.exe --game <iso>\bastion-font-poc --data <iso>\data-tmp-font --out <iso>\evidence\tmp-font\run3-poc2 --port 18821 --times 16,21,25,30,35,40,48,56,64 --actions "21:click:1145,792;30:click:205,80;40:click:1125,832" --close-at-end --wait-after-close 6`
（H1.87.35 后端 18821 使用独立 `data-tmp-font`，项目为复制路径重建 ID 后注入旧 r4 234 条/31 译；全新隔离 LocalLow，真实 LocalLow 备份/junction/恢复。）

- **BepInEx 日志**（`run3-poc2\BepInEx-LogOutput.log`，完整关键行）：
  - `[Info   :   BepInEx] Loading [GTBox TMP CJK Font POC2 0.2.0]`
  - `[TmpCjkPoc2] font file: C:\Windows\Fonts\NotoSansCJK-Regular.otf size=16558780 bytes`
  - `[TmpCjkPoc2] FontEngine.InitializeFontEngine() = Success (0)`
  - `[TmpCjkPoc2] direct FontEngine.LoadFontFace(path,90) = Success (0)`
  - `[TmpCjkPoc2] OS dynamic Font created: Noto Sans CJK SC`
  - `[TmpCjkPoc2] Harmony patched UnityEngine.TextCore.LowLevel.FontEngine.LoadFontFace with prefix`
  - `[TmpCjkPoc2] TMP_FontAsset.CreateFontAsset(osFont) = ok patchCalls=2 patchSuccess=2 firstDirect=Success (0)`
  - `[TmpCjkPoc2] dynamic TMP_FontAsset created: GTBoxPoc2CjkFallback face=Noto Sans CJK/Regular pointSize=90 atlas=1024x1024`
  - `[TmpCjkPoc2] fallback registered: globalAdded=1 fontTables=5 textsUpdated=6 why=awake`
  - `[TmpCjkPoc2] after text update: updated=6 missingChars=0 fallbackCharacters=23 patchCalls=5 patchSuccess=5`
  - `[TmpCjkPoc2] scene loaded: main menu` → `[TmpCjkPoc2] scene loaded: intro`
  - Error 行 0；Warning 2 条均为既有 `HarmonyX AccessTools... TMPro.TMP_Text.SetCharArray(int[],int,int)` / `XUnity... Could not hook TMP_Text_SetCharArray_Hook3`（不是本 POC）。Player.log 无 `Unable to load font`/ERROR/Exception。
- **OCR（Windows.Media OCR 中文）关键帧**：
  - t=16 警告页：`〖 GT 译 〗 Attention! This game is intended FOR ADULTS ONLY! …`（标题标记；正文仍英文）；主菜单 t=21.6/25/30.6/35：`〖 GT 译 〗 N ew … [GT 译 〗 Gall 10 〖 GT 译 〗 Sta rt …`（UGUI 正常）。
  - 剧情 t=40.6 / 48.0 / 56.0 / 64.0（4 帧，OCR 文本相同，截图像素大小 79,774B 稳定；原始 OCR 文件 `shot-t40.ocr-zh-Hans-CN.txt` 等）：
    `〔 ST 译 〕 Ben: … 〖 ST 译 〕 Oh. WeII, there it is. 〔 GT 译 〕 。 Skip`
    - 对比 POC1/无POC 基线：`DßT 囗 ÜBen: 囗 … T 囗 囗 O WeII, there it nGTCESki`（缺字方块 `囗`/`Ü`，`Ben:`/`Skip` 被方块吞没）。
    - POC2：**`囗`/`Ü` 豆腐块消失**，中文括号与「译」渲染让 OCR 读成 `ST 译`/`GT 译`（Windows OCR 对小号「译」的误识，原文为 `【GT译】`），英文 `Ben:`、`Oh. WeII, there it is.`、`Skip` 均可读；`missingChars=0` + `fallbackCharacters=23` 证明动态字形已加入 fallback 并用于渲染。
    - 4 帧剧情 OCR 一致且干净；截图文件 `shot-t40.png`/`t48`/`t56`/`t64` 已保存（79,774B），但本模型不支持图像输入，未人工目检截图，仅用 OCR 文本/日志/文件大小作证据；不夸称 OCR 对中文 100% 正确。
- **关闭/隔离**：`afterClose {"alive":false,"exitCode":0,"waitedSeconds":0.4}`；`final {"gameAlive":false,"gameExitCode":0,"backendAlive":false}`；无残留进程；wrapper 日志 `RESTORE real_exists=True orig_left=False`，真实 LocalLow 文件时间/大小未变。

## 4. 结论、边界与未验

- **POC2 在隔离副本上验证了：** TMP 1.4.0 的 `TMP_FontAsset.CreateFontAsset(Font)` 失败不是 API 不可用，而是 OS 动态 `Font` 无嵌入数据导致 `FontEngine.LoadFontFace(Font,int)` 失败；用 Harmony 把该重载（仅本插件创建的 `_osFont` 引用）改走真实系统字体文件路径 `LoadFontFace(String,Int32)`（Success 0）后，TMP 原生 CreateFontAsset 成功创建 `Noto Sans CJK/Regular` Dynamic 字体资产，fallback 注册与动态字形填充生效，真机剧情中文标记从豆腐块变为可读字形、英文对白恢复可读。
- **仍属本地实验 POC，不是产品功能：** 依赖本机已装 OFL `NotoSansCJK-Regular.otf` 路径（未复制字体）；依赖 Harmony 前缀对 `FontEngine.LoadFontFace(Font,int)` 的内部签名/行为（Unity/TMP 版本敏感，其它 TMP 版本可能需改）；未验证其它字体/其它场景/长时间运行/性能；未改 XUnity 或游戏文件。警告正文仍英文未进入 XUnity 管线（task-110 既有问题，字体不解决翻译）；`TMP_Text_SetCharArray_Hook3` 既有 Warning 不变。
- **许可/安全**：Noto Sans CJK 为 SIL OFL，POC 仅运行时读取系统已安装文件，未复制/分发字体；POC 代码/DLL 仅存隔离副本和 `tools\...`/证据（未进仓库大字体）；若产品化须设计用户自备 OFL 字体路径/许可声明/版本兼容，不能默认捆绑商业微软雅黑等；未联网下载任何二进制。
- **未验**：未在真实产品（H/发布版）集成、未做安装/分发；未用 bytes 分支（path 已成功）；未反编译/测试其它 TMP 版本；未人工目检截图；未确认 XUnity 与 POC2 在其他游戏无冲突（POC2 前缀只拦 `_osFont` 引用）。

## 5. 证据索引（`new-unity-xunity\evidence\tmp-font\`）

- `run3-poc2\BepInEx-LogOutput.log`（POC2 全日志，0 Error/2 既有 Warning）、`run3-poc2\summary.json`、`run3-poc2\shot-t16/21/25/30/35/40/48/56/64.png` 与 `*.ocr-en-US.txt`/`*.ocr-zh-Hans-CN.txt`、`run3-poc2\backend-*.log`、`run3-poc2.out`、`locallow-poc2-f2\Player.log`、`locallow-poc2-b2\`（真实 LocalLow 备份）、`backup\`（配置/旧日志/自动缓存备份）。
- 对照基线：`run2-poc\`（POC1 失败：Player.log Unable to load font face + tofu）、`run1b-config-only\`（纯配置无效）、`backup\LogOutput.before-poc-run.log`（XUnity 字体错误）。
- 反编译 IL：`il-FontEngine-LoadFontFace.txt`、`il-TMP-CreateFontAsset.txt`、`il-TMP-FontAsset-all.txt`、`il-XUnity-FontHelper.txt`。
- POC2 源码/构建：`tools\compat-new-unity-xunity\tmp-font-poc\{TmpCjkFontPoc2.cs,GtboxTmpCjkPoc2.csproj,build.ps1}`；构建出的 `GtboxTmpCjkPoc2.built.dll`（12288B）在 `evidence\tmp-font\`，隔离副本安装于 `bastion-font-poc\BepInEx\plugins\GtboxTmpCjkPoc2\`；POC1 旧插件已移至 `poc-plugin-v1-disabled`。
