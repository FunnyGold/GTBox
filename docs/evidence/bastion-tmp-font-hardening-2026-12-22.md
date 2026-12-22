# Bastion TMP POC2 硬化（v0.3.0）：路径可配置、严格校验、fail-open 与产品化评估（2026-12-22）

> task-168；已重新加载并遵循 skill `ponytail`：最小硬化现有实验插件，只改 `tools\compat-new-unity-xunity\tmp-font-poc\` / tools README / 外部隔离副本 / 本报告与证据；**不改主产品/版本、不 commit/push/Release/签名、不联网、不碰原件/H 真实数据、不复制大字体进仓库**。旧 v0.2.0 成功证据与 DLL 保留在 `evidence\tmp-font\GtboxTmpCjkPoc2.v0.2.0.before-hardening.dll`；新硬化 DLL `GtboxTmpCjkPoc2.hardened.dll` 15360B。

## 0. 结论摘要

| 项 | 结果 |
|---|---|
| 代码硬化 | 移除硬编码 `Noto` 字体路径。解析顺序：**环境变量 `GTBOX_TMP_CJK_FONT` > 插件 DLL 同目录 `font-path.txt` 首条非注释行 > 无配置（Warn once + 不启用）**。只接受存在的普通文件、`.otf`/`.ttf`、大小 16 KiB–64 MiB、非符号链接/重解析点、文件名不含 bold/italic/oblique/black/heavy/thin/light/medium/semi/demi/extra 等非 Regular 字样；`FontEngine.InitializeFontEngine()` 与 `FontEngine.LoadFontFace(path,90)` 必须 Success(0)，face style（非空）必须含 `Regular`。 |
| fail-open | 无配置/缺文件/坏字体/非 Regular/大小超界/FontEngine 失败：**在创建任何 Harmony patch 之前** `WarnOnce` 一条 Warning 并返回，不安装前缀；Harmony 目标方法缺失、Patch/CreateFontAsset 异常：try/catch，`WarnOnce`，不向外抛；前缀内任何异常：`WarnOnce` 一次、`_active=false`、**返回 true 走 Unity 原生 `LoadFontFace(Font,int)`**；`_initDone` 防重入；`Apply`/`TryAddCharacters`/场景事件全 try/catch；只注册 fallback，不替换游戏原字体。 |
| 正常路径真机 | env `GTBOX_TMP_CJK_FONT=C:\Windows\Fonts\NotoSansCJK-Regular.otf`（无 font-path.txt）：`probe FontEngine.LoadFontFace(path,90)=Success (0)`、`font accepted: family=Noto Sans CJK style=Regular pointSize=90`、`Harmony patched ... fail-open prefix`、`TMP_FontAsset.CreateFontAsset(osFont)=ok patchCalls=2 patchSuccess=2`、`dynamic TMP_FontAsset: ... face=Noto Sans CJK/Regular pointSize=90 atlas=1024x1024`、`fallback registered: globalAdded=1 fontTables=5 textsUpdated=6`、`after text update: updated=6 missingChars=0 fallbackCharacters=23 patchCalls=5 patchSuccess=5`。**New Game 剧情 t=40.6/48/56/64 四帧 OCR**：`〔 C3T 译 〕 Ben: Oh. Well, there it Skip`（OCR 将 `【GT译】` 的「译/GT」读成 `C3T 译`/变体；**豆腐块 `囗`/`Ü` 全部消失**，`Ben:`、`Oh. Well, there it is.`、`Skip` 英文可读）；`afterClose {alive:false,exitCode:0,waitedSeconds:0.4}`。 |
| 缺字体 fail-open 真机 | 无 env；插件旁 `font-path.txt` = 不存在的 `C:\Windows\Fonts\GTBoxNoSuchRegular.otf`：日志 `source=plugin-dir font-path.txt` → 唯一 `[Warning] font rejected: file not found: ...; POC disabled (fail-open)`，**无 Harmony patched / CreateFontAsset 行**；游戏正常到 New Game 剧情（OCR 仍 tofu 基线 `囗 囗 DBen: 囗 gT 囗 囗 O Well, there it is. GTc 工 ]S ki`，证明未启用字体替换而非改坏）；`afterClose {alive:false,exitCode:0,waitedSeconds:0.4}`；BepInEx `[Error]` 行 0。 |
| 坏字体 fail-open 真机 | env `GTBOX_TMP_CJK_FONT` 指向 `evidence\tmp-font-hardening\bad-regular.ttf`（64 KiB 全零、扩展名/大小/文件名均过前置校验）；日志 `probe FontEngine.LoadFontFace(path,90)=Invalid_File_Format (2) size=65536` → 唯一 `[Warning] font rejected: FontEngine.LoadFontFace failed with Invalid_File_Format (2) ...; POC disabled (fail-open)`，无 Harmony patch/CreateFontAsset 行；游戏正常到 New Game（OCR 同上 tofu 基线）；`exitCode=0/0.4s`；`[Error]` 行 0。 |
| 构建/README/示例 | `dotnet build`（SDK netstandard2.1 + 0Harmony/Unity DLL）成功 **0 警告 0 错误，15360B**；新增 `tools\...\tmp-font-poc\README.md`、`font-path.example.txt`；更新 `build.ps1`（`-Project` 默认 POC2）；tools README 追加。配置示例不含自动启用的默认路径，示例注释仅提示 OFL Noto 可自备。 |
| 产品化结论 | **保持 experimental opt-in，不接主产品默认/安装器/版本**；用户显式设置 env 或插件旁配置提供自备 OFL Regular 字体；不捆绑/复制/不支持微软商业字体；若未来产品化需 manifest/显式 opt-in/版本检测/卸载恢复/支持矩阵与法务评审（见 §4）。 |

## 1. 硬化实现（`tools\compat-new-unity-xunity\tmp-font-poc\TmpCjkFontPoc2.cs`，v0.3.0）

- **路径解析** `ResolveConfiguredFont(out source)`：先 `Environment.GetEnvironmentVariable("GTBOX_TMP_CJK_FONT")`（Trim/去双引号）；否则读 `Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "font-path.txt")`，首个 `Trim` 后非空且不以 `#`/`;` 开头的行为路径；无配置/空文件 → `WarnOnce` 并返回。**无硬编码任何字体路径/族名列表（原 Noto 候选列表已删除）**。
- **校验** `ValidateAndProbeFont`：扩展名只 `.otf`/`.ttf`（不接受 `.ttc`/`.woff` 等）；文件名 lower 不含 `bold/italic/oblique/black/heavy/thin/light/medium/semi/demi/extra`；存在、非目录、非 `FileAttributes.ReparsePoint`；大小 `16 KiB..64 MiB`；`FontEngine.InitializeFontEngine()==Success`；`FontEngine.LoadFontFace(path,90)==Success`；`FontEngine.GetFaceInfo()` style 非空必须包含 `Regular`。全部通过才进入 patch/创建字体。日志记录 `font accepted: family=... style=Regular pointSize=90`。
- **fail-open 顺序**：`Awake` 全程 try/catch；所有校验失败/无配置 → 此时尚未 `new Harmony`，直接返回；仅校验通过后才创建 `_osFont`、解析 `FontEngine.LoadFontFace(Font,int)` 目标、安装 Harmony 前缀、置 `_active=true` 并 `TMP_FontAsset.CreateFontAsset(_osFont)`；若返回 null/异常：`_active=false`、`WarnOnce`、不抛。`_initDone` 防重复初始化。
- **前缀** `FontLoadPrefix(Font, int, ref FontEngineError __result)`：`if (!_active || _osFont==null || font==null || !ReferenceEquals(font,_osFont)) return true;`；内部 try/catch；调用 `FontEngine.LoadFontFace(_fontPath, pointSize)`；失败仅 `WarnOnce` 并返回该错误码（TMP 会走其原失败路径），**异常则 `_active=false`、`WarnOnce`、`return true` 让原 `LoadFontFace(Font,int)` 执行**；其它任何字体调用原样放行。
- **注册**：仅把 `_fallback` 加入 `TMP_Settings.fallbackFontAssets`、默认字体/已加载 `TMP_FontAsset.fallbackFontAssetTable`（原实测最小行为），不替换游戏原字体、不改 XUnity 配置/文件；`TryAddCharacters(txt,out missing)` + `ForceMeshUpdate(true,true)`；`Apply`/场景回调 `try/catch` + `WarnOnce`，`Update` 在 `_fallback==null || !_active` 时直接返回；`_loggedReady/_loggedGlyph` 防止日志刷屏。
- 代码注释含 `shortcut: POC2 only intercepts the OS dynamic Font instance it creates...`（仅本地实验/用户自备字体，不捆绑/分发）。

## 2. 测试证据（本轮隔离真机，非 Round21 复用）

工具：`run_with_fresh_locallow.py`（备份真实 `LocalLow\Impy\Bastion`、改名+junction 全新目录、finally 恢复；每轮 `RESTORE real_exists=True orig_left=False`） + `run_e2e.py`（H1.87.35 后端 `bin\gtbox-r20.exe` 18821、独立 `data-tmp-font` 234 条/31 译、1920×1080、actions `21:click:1145,792;30:click:205,80;40:click:1125,832`）。所有证据在 `new-unity-xunity\evidence\tmp-font-hardening\`：

1. **`run-normal-env`（正常成功）**：env=Noto；times `16,21,25,30,35,40,48,56,64`；BepInEx 日志 `logs\LogOutput.run-normal-env.log`。关键行见 §0（`font accepted`、`CreateFontAsset(osFont)=ok`、fallback 注册、`missingChars=0 fallbackCharacters=23`）；t=40.6/48/56/64 四帧 OCR 均为 `〔 C3T 译 〕 Ben: Oh. Well, there it Skip`（无 `囗`/`Ü`，对白/英文/标记可读；OCR 将小号中文字形误识为 `C3T` 属 OCR 误差，实际原文为 `【GT译】`；本模型无图像输入，未人工目检）；`afterClose {alive:false,exitCode:0,waitedSeconds:0.4}`、`final {gameAlive:false,gameExitCode:0,backendAlive:false}`；BepInEx 0 Error（2 条既有 XUnity/HarmonyX `SetCharArray` Warning 未变）；wrapper 恢复真实 LocalLow。
2. **`run-missing-config`（缺文件 fail-open）**：无 env；`bastion-font-poc\BepInEx\plugins\GtboxTmpCjkPoc2\font-path.txt` = 不存在路径；times `16,21,25,30,35,40,48`。日志 `logs\LogOutput.run-missing-config.log`：`source=plugin-dir font-path.txt` → 唯一插件 Warning `font rejected: file not found ...; POC disabled (fail-open)`；无 Harmony/CreateFontAsset 行；OCR t40.61/48 为旧 tofu 基线 `' 囗 囗 DBen: 囗 gT 囗 囗 O Well, there it is. GTc 工 ]S ki`；`afterClose {alive:false,exitCode:0,waitedSeconds:0.4}`；`[Error]` 行 0。证明**插件旁配置被实际读取**、缺字体时未安装 patch、游戏正常。
3. **`run-bad-env`（坏字体 fail-open）**：无 `font-path.txt`；env=`...\evidence\tmp-font-hardening\bad-regular.ttf`（65536 字节全 0，路径文件名/size 均通过前置规则）。日志 `logs\LogOutput.run-bad-env.log`：`probe FontEngine.LoadFontFace(path,90)=Invalid_File_Format (2) size=65536` → 唯一 Warning `font rejected: FontEngine.LoadFontFace failed with Invalid_File_Format (2) ...; POC disabled (fail-open)`；无 Harmony/CreateFontAsset 行；OCR t40.63/48 同 tofu 基线；`afterClose {alive:false,exitCode:0,waitedSeconds:0.4}`；`[Error]` 行 0。证明**坏字体走真实 FontEngine 失败校验并 fail-open**、游戏不崩。
4. **隔离/清理**：真实 LocalLow 原文件时间/大小未变（00:14:57、00:45:09、00:49:19、00:49:09）；无残留 Bastion/后端进程；隔离副本 config `OverrideFontTextMeshPro=`/`FallbackFontTextMeshPro=` 仍空（未改 XUnity 配置）；旧 v0.1.0 插件移出、v0.2.0 证据 DLL 保留，现隔离副本只装硬化 v0.3.0；未改原件/H 数据/主产品。

## 3. 未验 / 限制（如实）

- 本轮**未单独再跑** plugin-side `font-path.txt` 指向**有效**字体的成功全流程：env 正路径已实测成功，plugin-side 文件读取在缺文件 run 中实测生效；两者共用同一解析后的校验/加载路径，但配置正路径组合未单独真机跑（低风险未验项）。
- **hook 内部异常回退**（`FontLoadPrefix` catch return true）、Harmony 目标缺失、非 Regular 文件名/style 拒收、大小/重解析点拒收：代码已实现并 try/catch，但本轮真机只实际诱导了缺文件、`Invalid_File_Format (2)` 两类；其余为代码审查/逻辑验证，未逐一真机触发。
- POC 仍只验证 Bastion 隔离副本（Unity 2021.3 / TMP 1.4.0 / BepInEx 5.4.23.2 / XUnity 5.6.1）；其它 Unity/TMP 版本/平台/游戏未测，Harmony 前缀依赖内部签名，失败时应 fail-open 但未跨版本实测。
- 警告页正文仍为英文（XUnity 未覆盖正文，task-110 问题，非字体）；`TMP_Text_SetCharArray_Hook3` 既有 Warning 未变；Windows OCR 中文识别不完美（`C3T` 误识），截图 `shot-t*.png` 保留但本模型无图像输入未人工目检；POC 仅读取系统 OFL 字体路径，未复制任何字体文件进仓库/游戏。

## 4. 产品化评估（仅评估，本轮不接主产品）

**推荐：保持独立 experimental opt-in 工具，不进入 1.87.x 默认/自动安装；若未来产品化，应作为显式勾选/显式 CLI 参数的“TMP 中文字体助手（实验）”，用户自备 OFL 字体。** 不捆绑、不下载、不复制 Microsoft YaHei/SimSun 等商业字体；UI 只提供路径选择与许可提示。

1. **用户自备字体/OFL**：推荐用户自行安装或选择 OFL 许可的 Regular `.otf`/`.ttf`（本机可用系统已装 `NotoSansCJK-Regular.otf`，但产品不应假设各机有；README/示例提供 OFL 来源与许可说明；不打包字体）。只接受 Regular（拒 Bold/Italic/Light/Medium 等）与 16KiB–64MiB 合理文件；`.ttc` 集合不做（faceIndex 复杂度高，POC 明确拒绝）。
2. **与 GTBox 安装器/BepInEx/XUnity 集成所需改动（未做）**：
   - CLI/UI 显式 opt-in（默认关），仅在用户指定字体后拷贝 **本插件 DLL**（约 15KB，非字体）到目标游戏的 `BepInEx\plugins\GtboxTmpCjkPoc2\`，写唯一小配置 `font-path.txt`（或设置进程级 env）；不修改 `AutoTranslatorConfig.ini`（我们实测 TMP 键保持空也能工作）、不改 XUnity/游戏文件。
   - **版本/环境检测**：读 `Bastion_Data\Managed\Unity.TextMeshPro.dll` / BepInEx 版本、尽量从 TMP 资源/类型确认 TMP 版本（实测 1.4.0）与 Unity 2021.3 环境；插件启动时已用 `AccessTools.Method` 查 `FontEngine.LoadFontFace(Font,int)`，找不到即 Warn fail-open；安装器可在写入前做同样的 IL/方法探测，并在不匹配时拒绝启用并给诊断（支持矩阵：Windows x64、BepInEx 5.4.23.2+XUnity 5.6.1、Unity 2021.3/TMP1.4.0 已测；其它版本“实验/未验证”）。
   - **卸载/恢复**：记录安装的插件文件/配置路径（manifest 或安装日志）；卸载时退出游戏/后端、删除 `GtboxTmpCjkPoc2\` 插件目录与 `font-path.txt`、不触碰 XUnity 配置/游戏原件；若曾改任何 XUnity 配置需从备份恢复（本 POC 不改，保持最简单）。隔离副本测试须保留 wrapper 对真实 LocalLow 的备份/恢复。
   - **诊断与安全**：安装器/插件输出明确状态（未配置/文件缺失/格式失败/版本不支持/已启用）；BepInEx `LogOutput.log` 可定位 `TmpCjkPoc2` 行；缺/坏/异常一律 fail-open 不阻断游戏；不得覆盖用户现有插件或修改游戏完整性文件；不要在仓库/打包中携带大字体。
   - **测试矩阵**：至少覆盖目标游戏的新装/升级、BepInEx 5.6.1+XUnity 5.6.1、仅 UGUI、TMP 不同版本、字体缺失/损坏/非 Regular、离线环境、卸载后恢复；每轮 OCR 不只看主菜单（UGUI 本来可读），须看 TMP 剧情/警告页。
3. **风险**：
   - **API/版本风险**：Harmony 前缀依赖 TMP1.4.0 内部实现（`CreateFontAsset(Font)` 与动态 glyph 加载都调 `FontEngine.LoadFontFace(Font,int)`）；Unity/TMP 升级可能导致签名变化、前缀不生效或行为差异。已做方法存在检查 + 全程 try/catch fail-open，但跨版本仍需真机验证。
   - **字体/许可风险**：用户自备字体许可由用户/产品文档明确；不捆绑商业字体；OFL 字体再分发需遵守 OFL（保留版权/许可声明，不改名等）；POC 仅按路径读系统文件，不分发。
   - **渲染/体验风险**：fallback 只补缺字（不替换原字体），但不同字体混排可能字号/基线/粗细不一致；动态 atlas 运行时按字符生成（本测 23 个字符，长文本/多语言可能增长内存/卡顿）；TTC 不支持；Windows OCR 小号中文误识，勿把 OCR 当完美渲染验收。
   - **游戏完整性/反作弊**：BepInEx 插件注入本身可能被部分游戏/平台视为修改或触发完整性/反作弊；当前只面向单机兼容性实验，产品化需法务/兼容性评估；不得用于在线受保护游戏。
   - **维护成本**：XUnity 已有 `TMP_Text_SetCharArray_Hook3` 警告说明当前 TMP 1.4.0 覆盖本身不完整；本 POC 只解决字形不解决警告正文未翻译；两套机制（XUnity + 本插件）版本耦合，产品默认接入需持续回归。
4. **结论**：本轮硬化证明“用户自备 OFL 字体 + 显式配置 + 动态 fallback”在隔离 Bastion 可行且缺/坏字体 fail-open 安全；但基于上述版本/许可/维护风险，**继续留在 `tools\compat-new-unity-xunity\tmp-font-poc\` 作为实验 POC，不接主产品默认、版本号/安装器不改**；后续如需产品化，另立显式 opt-in 小功能任务（manifest/安装/卸载/版本检测/支持矩阵/许可文案），不在本轮偷渡。

## 5. 改动文件 / 证据索引（`new-unity-xunity\evidence\tmp-font-hardening\`）

- 改：`tools\compat-new-unity-xunity\tmp-font-poc\TmpCjkFontPoc2.cs`（硬化 v0.3.0，约 +180 行→15KB 编译产物）、`GtboxTmpCjkPoc2.csproj` 沿用、`build.ps1`（`-Project` 默认 POC2）、`tools\...\README.md` 追加 task-168；新增 `tools\...\tmp-font-poc\README.md`、`font-path.example.txt`；本报告 `docs\evidence\bastion-tmp-font-hardening-2026-12-22.md`。**未改任何产品源码/版本/安装器/其它引擎。**
- 证据：`GtboxTmpCjkPoc2.hardened.dll`（15360B）、`bad-regular.ttf`（65536B 全零测试坏字体）、`logs\run-normal-env.out`、`logs\LogOutput.run-normal-env.log`、`logs\run-missing-config.out`、`logs\LogOutput.run-missing-config.log`、`logs\run-bad-env.out`、`logs\LogOutput.run-bad-env.log`、`run-normal-env\`、`run-missing-config\`、`run-bad-env\`（summary.json、shot-t*.png、OCR txt）；`locallow-normal-b/f`、`locallow-missing-b/f`、`locallow-bad-b/f`（备份/fresh LocalLow）；旧版 `evidence\tmp-font\GtboxTmpCjkPoc2.v0.2.0.before-hardening.dll`、Round21 证据 `evidence\tmp-font\run3-poc2\`。
