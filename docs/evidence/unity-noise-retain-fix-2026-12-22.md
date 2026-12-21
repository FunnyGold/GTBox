# UnityAdapter 噪声规则收窄：保留真实短句/UI/对白（2026-12-22）

> task-127（ponytail-review P2 #5）。已先加载并遵循 skill `ponytail`：最小根因修复、只改 `UnityAdapter.cs` / `SelfTest.Unity.cs` / tools / 报告；未改其它引擎/版本/安装器/后端、未 commit/push/Release/签名、未联网、未碰原件/H 数据。验证均在隔离目录（只读 `bastion-r4`、`unity-task80\game`；独立 `data-noise-*`；`bin\cli-noise\`、`selftest-art-noise\`、`evidence\unity-noise-fix\`）。

## 0. 结论摘要

| 项 | 修复前（review P2 + 代码核对） | 修复后 |
|---|---|---|
| `Press X to continue.` / `Press Z to interact with objects.` | 任意非 I/A 单字母 token 即噪声 → 丢 | ✅ 保留（有句末标点/句子的单字母不按对象名处理） |
| `Visit example.com for more information.` / `Do you know what e.g. means?` | 任意 `[a-z]\.[a-z]` 即噪声 → 丢（网址/缩写 e.g.） | ✅ 保留（仅无虚词且无句末标点的点号拼接算噪声） |
| `Plan B failed, but we keep moving.` / `She graded it a C yesterday.` | 单字母 B/C 无条件噪声 → 丢 | ✅ 保留 |
| `Attack Enemy` | 全 TitleCase、无虚词、无句末标点、≤6 词即噪声 → 丢；且场景短句门槛也不收 | ✅ 保留（TitleCase 规则收窄 + `attack enemy` 明确短 UI 白名单，assets/level0 两路径都保留） |
| 原噪声样本 | — | ✅ 仍 0：`Face Color`、`LiberationSans SDF Material`、`NE-l`、`Text title`、`b card b`、`Main Camera`、`F care`、`b disc on`、`B - exit`、`tile (g)`、`Base Layer.switch view`、`Text (TMP)`、`Legacy Shaders/VertexLit`、`Glitch Intensity`、`Transition Progress`（scene/assets 两路径自测全 PASS） |
| Bastion 回归（只读提取） | 旧 `project-r4-extract.json`：226 条 / 223 唯一、警告 365 字 1 条、8 菜单直提、SourceLang=en | ✅ **226 条 / 223 唯一**，与原 226 条 **逐条无新增/无删除**；警告 1 条 len365；8 菜单全在；`b disc on` 等噪声 0 |
| A Small Village 回归（只读提取） | 旧 `project-sav-r4.json`：100 条 / 87 唯一、六菜单直提、SourceLang=en | ✅ **100 条 / 87 唯一**，与原 100 条 **逐条无新增/无删除**；六菜单全在 |
| selftest | 给定 HEAD 1.87.29 基线 1468/1468 | ✅ 当前共享树隔离 Debug **1473 / 1473 PASS，0 FAIL，45.7s**；新增 3 条保留/噪声 Check 全 PASS（共享树有并行改动，见 §2） |

## 1. 根因与最小修改（`src\GTBox.Core\Engines\UnityAdapter.cs`，+36/-11 行）

`LooksLikeUnityNoise(string s)`（被 `ScanBytes` 的 assets 分支与 `LooksLikeSceneText` 的场景分支共用；修改前调用方/测试均在本仓库 `UnityAdapter`、`SelfTest.Unity`）三条规则过宽：

1. **点号**：`if (Regex.IsMatch(s, @"[a-z]\.[a-z]")) return true;` 无条件把任何小写字母点小写当噪声（`Base Layer.switch view` 曾靠它过滤），误杀 `example.com`、`e.g.`。
   - 修改：把 `low/first/endsPunct/hasFunction` 计算提前；仅当 `[a-z]\.[a-z]` **且无 FunctionWords 且不以 `.!?…:：` 结尾**时算噪声。`Visit example.com for more information.`（for/more + `.`）、`Do you know what e.g. means?`（do/you/what + `?`）不再算；`Base Layer.switch view`（无虚词/无句末标点）仍噪声。
   - 同时增加同条件的 Shader/资源路径规则：`s.Contains('/') && !hasFunction && !endsPunct` → 噪声；保留 `Legacy Shaders/VertexLit`、`Particles/Standard Unlit`、`Naninovel/Camera Glitch`（A Small Village 调优时发现泄漏，见下）。
2. **单字母**：原 `foreach rawWord` 只要出现非 I/A 的单字母就 `return true`，误杀 `Press X to continue.`、`Press Z…`、`Plan B failed…`、`She graded it a C…`。
   - 修改：仅在 **`!endsPunct`**（该行没有句末标点）时跑单字母对象名过滤；保留 `F care`、`b card b`、`B - exit`、`r door`、`b disc on`。首版曾用 `!hasFunction && !endsPunct`，实测漏掉 `b disc on`（因 `on` 属 FunctionWords），改为 `!endsPunct` 后恢复 0 噪声且 7 条仍保留；真句子里的 X/Z/B/C 不再误杀。
3. **TitleCase**：原 `split.Length <= 6 && !hasFunction && !endsPunct && 所有词首字母大写/数字` 把所有短 TitleCase 短语当对象名，误杀 `Attack Enemy`。
   - 修改：仅当其中含 **PropertyWords / ControlWords / FontWords / ObjectNameWords** 技术词时才按标题式对象/材质名过滤；新增 13 个只在 TitleCase 规则使用的 effect/shader 参数名 `ObjectNameWords`（`glitch,intensity,perform,screen,shifting,soft,particles,near,far,fade,transition,parameters,progress`）。首版只用既有词表时 A Small Village 泄漏 9 条（`Glitch Intensity`、`Perform Screen Shifting`、`Soft Particles Near Fade/Far Fade`、`Transition Parameters/Progress`、`Legacy Shaders/VertexLit`、`Particles/Standard Unlit`、`Naninovel/Camera Glitch`），用 slash 规则 + ObjectNameWords 后恢复 100 条无差异。代码已留 `shortcut:` 注释：新 shader/effect 对象名泄漏时补词表或改用组件上下文判定。
4. `ShortUiLabels` 增补 `"attack enemy"`：场景（levelN）短句门槛原要求虚词/句末标点/≥20 字母等，`Attack Enemy` 即使不再判噪声也过不了场景门槛；作为明确短 UI/指令按钮标签加入白名单（assets 分支也放行）。其它 6 条有句末标点，自然通过场景门槛。

未改动其它噪声规则（` SDF`、Atlas/Material、`TextMeshPro/`、`m_`、全大写/类型名、括号短后缀、`^[A-Za-z]-`、ControlPrefixes、emoji、props≥2、全技术词等保持原样）。

## 2. 自测 / selftest 与真实提取前后

**新增 3 条 Check（`src\GTBox.App\SelfTest.Unity.cs`，+39 行）**：
- `Unity：收窄噪声规则后保留真实短句/UI/对白 7 条（level 场景）`：临时 `Retain_Data\level0` 写入 7 条 + 15 条噪声，`adapter.Extract` 后 `keep.All(...)` → PASS（`缺保留` 为空）。
- `Unity：收窄噪声规则后原对象/属性/单字母/点号噪声仍过滤（level 场景）`：同 fixture 中 15 条噪声全部不在结果 → PASS。
- `Unity：收窄噪声规则后保留 7 条且原噪声仍过滤（assets 路径）`：独立 `Retain_Data\resources.assets` fixture → PASS（`缺保留:`、`漏噪声:` 均为空）。
- 旧有 Unity 断言（富文本警告保留标签、短 UI 白名单、原 11 类噪声、去重/真卡牌、对话脚本不强收、LZ4/UnityFS/识别/只读）继续 PASS。

**selftest 实际**：当前共享树 `dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --artifacts-path new-unity-xunity\selftest-art-noise` → 0 错误（23.15s）；`tests` junction + 全新隔离 `selftest-work-noise-1\{data,appdata,localappdata,temp}` 运行 `GTBox.exe --selftest` → **通过 1473 / 1473，全部通过，0 FAIL（45.7s）**（日志 `new-unity-xunity\evidence\unity-noise-fix\selftest-noise-final.log`）。给定 HEAD 1.87.29 记录 1468/1468；当前共享树含并行未提交改动（如 `SelfTest.EmbedDisplay.cs`、Generic/Godot 等由其它代理修改），本轮实际总数为 1473（本任务新增 3 条均 PASS；其余增量为并行改动）。最终 Core 编译 0 错误（仅补一处 `shortcut:` 注释后复核）。

**只读真实样本提取前后**（新 Debug CLI `bin\cli-noise\gtbox-cli.exe`，独立 `GTBOX_DATA_DIR`，仅读 `bastion-r4` 与 `unity-task80\game`，不改原件）：
- **Bastion**：`扫描 57 个资源/块，提取 226 条`；`SourceLang=en`、226 条 / 223 唯一（旧 `project-r4-extract.json` 226 条 / 223 唯一），按 `(File, Original)` **diff 为空（0 增 0 删）**；警告富文本 1 条（365 字符）仍在；菜单 `Continue/Quit/New Game/High Scores/Gallery/Credits/Display Mode:/Full Window` 8/8 在；旧噪声 0。中间版本曾因单字母规则带 `hasFunction` 泄漏 `b disc on`（sharedassets10.assets），已修正并复测 226。
- **A Small Village**：`扫描 5 个资源/块，提取 100 条`；100 条 / 87 唯一（旧 `project-sav-r4.json` 100/87），diff 为空；六菜单 `NEW GAME/CONTINUE/SETTINGS`(mono)+`SCENE GALLERY/CREDITS/EXIT`(resources.assets) 全在；旧噪声 0。中间版本曾泄漏 9 条 shader/effect 参数名（见 §1），slash 规则 + ObjectNameWords 后 100 条零差异。
- 证据：`evidence\unity-noise-fix\extract-data-noise-bastion2.log`、`project-noise-bastion2.json`、`extract-data-noise-sav2.log`、`project-noise-sav2.json`、`prior-vs-final-diff.txt`（最终与旧提取 diff 为空）、中间泄漏记录 `project-noise-bastion.json`/`project-noise-sav.json`（用于说明调优过程，非最终）。

## 3. 未验 / 已知限制（如实）

- 本轮只做规则级自测 + 只读提取回归；未启动真实游戏/未重跑 Bastion 警告页真机（task-127 只要求提取回归，不声称真机）。XUnity/转义/字体链路未改。
- 规则仍是启发式：`Attack Enemy` 这类**短 TitleCase 且无虚词/无句末标点**的指令 UI 在场景文件里仍依赖 `ShortUiLabels` 白名单；其它未入词表的短指令（如 “Defend Village”）仍可能被场景短句门槛漏掉（assets 路径则会保留）。本轮仅按 review 7 条补 `attack enemy`，未泛化动词识别（避免引入 `Main Camera`/新噪声）。
- TitleCase 技术对象名识别靠 Property/Control/Font/ObjectNameWords 词表；新 shader/effect 参数名若未收录可能泄漏，代码已加 `shortcut:` 注释，需出现时补词或改组件上下文判定（未联网/未从间隙抓新样本）。
- 其它引擎/平台未测；CRLF/原提取既有行为未改。

## 4. 修改文件 / 证据索引

- `src\GTBox.Core\Engines\UnityAdapter.cs`（+36/-11 行：`ShortUiLabels` +`attack enemy`；`ObjectNameWords`；`LooksLikeUnityNoise` 三条规则收窄 + slash 规则 + 注释）；`src\GTBox.App\SelfTest.Unity.cs`（+39 行，3 条 Check）。
- 报告：`docs\evidence\unity-noise-retain-fix-2026-12-22.md`。
- 证据（`new-unity-xunity\evidence\unity-noise-fix\`）：`selftest-noise-final.log`、`extract-data-noise-bastion2.log`、`extract-data-noise-bastion2` 对应项目 `project-noise-bastion2.json`、`extract-data-noise-sav2.log`、`project-noise-sav2.json`、`extract-data-noise-bastion.log`/`project-noise-bastion.json`（中间版）、`extract-data-noise-sav.log`/`project-noise-sav.json`（中间版）、`prior-vs-final-diff.txt`；CLI `new-unity-xunity\bin\cli-noise\`。
