# Unity/XUnity P2 修复（Round18）：UnityAdapter 斜杠/单字母规则再收窄 + UnityXUnity 孤立 `\r` 转义（2026-12-22）

> task-151；已重新加载并遵循 skill `ponytail`：最小完整改动、先读现有规则/调用方/测试、必要自检、`shortcut:` 注释、回执说明。写作用域仅 `src\GTBox.Core\Engines\UnityAdapter.cs`、`src\GTBox.Core\Translation\UnityXUnity.cs`、`src\GTBox.App\SelfTest.Unity.cs`、`src\GTBox.App\SelfTest.XUnity.cs`、`tools\compat-new-unity-xunity\README.md` 与本报告；未改其它引擎/版本/安装器/后端，未 commit/push/Release/签名、未联网、未碰原件/H 数据。验证仅在隔离目录（只读样本 `bastion-r4`、`unity-task80\game`；独立 `data-r18-*`/`p2-fix-test`；`bin\cli-r18\`、`selftest-art-r18\`、`evidence\unity-xunity-p2-fixes\`）。

## 0. 结论摘要

| 项 | 修复前（review Round15 + 代码核对） | 修复后 |
|---|---|---|
| 斜杠标签 `Save/Load`、`BGM/SFX`、`OK/Cancel`、`Yes/No`、`Play/Stop` | `s.Contains('/') && !hasFunction && !endsPunct` 一律噪声；且无空格单 token 也过不了 `LooksLikeProse`（words<2） | ✅ 全部保留：加入 `ShortUiLabels` 白名单（5 个成对按钮标签，大小写不敏感）；旧 slash 噪声（`Legacy Shaders/VertexLit` 等）仍过滤 |
| 无标点单字母提示 `Press X`、`Key Z`、`Plan B`、`Stage B`、`Sample B file` | `!endsPunct` 下任何非 I/A 单字母即噪声；`Press X`/`Key Z` 还会被 TitleCase 技术词规则里的 `x`/`z` PropertyWords 命中；场景短句门槛也不收无标点短句 | ✅ 全部保留（level 场景 + assets 两路径）：非首位独立大写字母（不含 A）视为按键/等级提示，不按对象名；TitleCase 技术词规则忽略单字母技术词；场景短句门槛新增「含非首位 B–Z 独立大写字母且可读」放行；`Sample B file` 自然通过 |
| 上轮 7 条真实句子 | `Press X to continue.`、`Press Z to interact with objects.`、`Visit example.com for more information.`、`Attack Enemy`、`Plan B failed, but we keep moving.`、`Do you know what e.g. means?`、`She graded it a C yesterday.` | ✅ 仍全部保留（scene/assets 断言全 PASS） |
| 旧 15 条噪声 | `Face Color`、`LiberationSans SDF Material`、`NE-l`、`Text title`、`b card b`、`Main Camera`、`F care`、`b disc on`、`B - exit`、`tile (g)`、`Base Layer.switch view`、`Text (TMP)`、`Legacy Shaders/VertexLit`、`Glitch Intensity`、`Transition Progress` | ✅ 仍全部 0（scene/assets 断言全 PASS） |
| 真实提取回归（只读） | 旧 `project-r4-extract.json` 226 条/223 唯一；`project-sav-r4.json` 100 条/87 唯一 | ✅ **Bastion 226/223**、**A Small Village 100/87**，按 `(File, Original)` **diff 0 增 0 删**；警告 1 条 365 字 + 8 菜单全在；六菜单全在；`SourceLang=en` |
| UnityXUnity 孤立 `\r` | `Escape` 只处理 `\r\n`→`\n` 与 `\n`；孤立 `\r` 原样写出为裸 0x0D，`Import` 的 `ReadAllLines` 把它当换行拆两行→译文截断/条目丢失（review 9 边界 2 mismatch） | ✅ `Escape` 将孤立 `\r`→字面 `\r`（`\\r`），`Unescape` 还原为 CR；CRLF 保持既有语义归 LF；`\\`/`\n`/`\r`/`\=` 单遍互逆；导出文件不含裸 CR（`noNakedCr=True`） |
| 转义边界单测 | 旧 P1 覆盖尾1/2反斜杠、`\=`、字面 `\n`、换行等 | ✅ 新增：尾三反斜杠、双反斜杠+等号、单反斜杠+等号（3/3）；字面 `\n`、真实 LF、孤立 `\r` 保留、CRLF→LF（4/4，无裸 CR） |
| 旧 XUnity 缓存回归（真实样例） | — | ✅ `regress_escape_cli.py` 用新 CLI：Bastion 旧缓存 3 行 + A Small Village 旧缓存 45 行 Import/Purge/Export/再 Import **ALL_PASS=True**（行为与上轮一致） |
| selftest | 给定约 1476（HEAD 1.87.33 记录 1476/1476） | ✅ 当前共享树隔离 Debug **1483 / 1483 PASS，0 FAIL，66.2s**；Unity 原 3 条保留/噪声断言（扩到 17 保留条）与新增 2 条 XUnity 转义断言全 PASS；其余增量为并行改动 |

## 1. UnityAdapter 再收窄（`src\GTBox.Core\Engines\UnityAdapter.cs`，+13/-3 行）

根因回顾（上一轮规则）：`LooksLikeUnityNoise` 中
- `if (s.Contains('/') && !hasFunction && !endsPunct) return true;`（L376）— 把无空格斜杠按钮标签也判噪声；且 `LooksLikeProse` 要求至少两个空格分词，无空格单 token 无论如何被拒。
- `if (!endsPunct) { 任意非 I/A 单字母 → return true; }` — `Press X`/`Key Z`/`Plan B`/`Stage B`/`Sample B file` 因含独立大写字母被当对象名；`Press X`/`Key Z` 还会被 TitleCase 规则的 `x`/`z ∈ PropertyWords` 命中。

最小修复：
1. `ShortUiLabels` 增加 5 个成对按钮标签：`save/load`、`bgm/sfx`、`ok/cancel`、`yes/no`、`play/stop`（`IsKnownUiLabel` 大小写不敏感、放行 scene/assets 两路径）。注释保留 `shortcut: 斜杠成对标签…走白名单；新组合出现时补词或扩展短标签模式`。
2. 单字母循环改为带下标：`if (wi > 0 && char.IsUpper(cw[0])) continue;` — 非首位的独立大写字母（如 `Press X`、`Key Z`、`Plan B`、`Stage B`、`Sample B file` 的 X/Z/B）视为按键/等级提示而非对象名；首位对象名（`F care`、`B - exit`）与小写单字母（`b card b`、`b disc on`、`r door`）仍过滤。
3. TitleCase 技术词条件把 `lw.Length >= 2` 作为前提：`Press X` / `Key Z` 不再因单字母 `x`/`z` 命中 PropertyWords；`Scale X` 等由既有 `props >= 2` 规则继续过滤。
4. `LooksLikeSceneText` 末尾加短提示放行：`letters2 >= 4 && words.Skip(1).Any(w => w.Length == 1 && w[0] is >= 'B' and <= 'Z')`。**不含 A**：中间版本曾用 A–Z，导致 Bastion `level7` 重新引入 `Text monster A` / `Image monster A`（228 条）；排除 A 后恢复 226 条且 diff0（`Option A` 本已由白名单/正则覆盖，`Image monster A`/`Text monster A` 属对象名后缀）。注释已说明原因。

最终 `LooksLikeUnityNoise` 仍保留原有噪声规则（` SDF`、Atlas/Material、GUID、短括号、`^[A-Za-z]-`、ControlPrefixes、emoji、全技术词、props≥2、TitleCase 技术词、全大写/类型名等）；仅上述三处收窄。

## 2. UnityXUnity 孤立 `\r`（`src\GTBox.Core\Translation\UnityXUnity.cs`，+4/-2 行）

- `Escape(s)` 现为：
  `s.Replace("\\", "\\\\").Replace("\r\n", "\n").Replace("\n", "\\n").Replace("\r", "\\r").Replace("=", "\\=")`
  —— 先转义原反斜杠；CRLF 仍按原设计归一为 LF（保持既有行为，不改变 CRLF 往返语义，测试单列）；剩余**孤立 `\r`** 转义为字面 `\r`（不会在文件里写裸 0x0D）；换行写 `\n`；`=` 写 `\=`。
- `Unescape(s)` 单遍左到右：`\\`→`\`、`\n`→LF、**`\r`→CR**、`\=`→`=`；`\\r`（字面反斜杠+r）仍只还原成字面 `\r` 两字符，不会误当 CR；`\n` 字面同理。
- `TrySplitEntry` 未改（按成对反斜杠跳过；`\r` 是 `\`+`r` 成对跳过，`\\=` 仍为转义反斜杠+分隔符；`\\\=` 为字面 `\=`）。`Export`/`Import`/`Purge` 调用方与既有行为不变：Purge 只删 key==value、真译文保留；CRLF→LF 是已有语义（review 已注明“按设计归 LF”），isolated CR 不再截断。

## 3. 自测 / selftest 实际

**`SelfTest.XUnity.cs` 新增 2 条 Check（+48 行）**：
1. `XUnity 转义往返：尾部三个反斜杠、双反斜杠+等号、单反斜杠+等号一致 — count=3 matched=3 entries=3`：`tail\\\`→`尾\\\`、`Has \\=`→`译：Has \\=`、`End \=`→`末 \=`；Export 3 条→Import 3 条全等。
2. `XUnity 转义往返：字面 \n / 真实换行 / 孤立 \r 保留 / CRLF 归 LF，导出无裸 CR — count=4 entries=4 added=4 noNakedCr=True`：`Lit\nKey`（字面）、`Line1\nLine2`（LF）、`CR1\rCR2`（孤立 CR）、`Win1\r\nWin2`（CRLF）；导出文本去除 `\r\n` 行尾后无任何 `\r`，含 `CR1\rCR2` 转义；Import 后字面 `\n`/LF/孤立 CR 值逐字一致，CRLF 源归为 `Win1\nWin2` 且无 CRLF 残留。原 P1 的 5 条转义断言（尾1/2反斜杠、`\=`、字面 `\n`、混合文本、`\\=`切分、真实旧缓存 Import/Purge）及所有旧测试继续 PASS。

**`SelfTest.Unity.cs` 扩充原 3 条断言（+8/-2 行）**：`keep` 由 7 条扩为 **17 条**（原 7 条 + 新 10 条：`Save/Load`、`BGM/SFX`、`OK/Cancel`、`Yes/No`、`Play/Stop`、`Press X`、`Key Z`、`Plan B`、`Stage B`、`Sample B file`）；`keepNoise` 保持旧 15 条；level 场景与 assets 两 fixture 均断言 17 条全保留、15 条全 0 → 三条 Check 全 PASS（assets 详情节 `缺保留:；漏噪声:` 均空）。

**selftest 实际**：当前共享树 `src\GTBox.App` 用 `--artifacts-path new-unity-xunity\selftest-art-r18` Debug 构建 0 错误（20.54s）；`tests` junction + 全新隔离 `selftest-work-r18-1\{data,appdata,localappdata,temp}` 运行 `GTBox.exe --selftest` → **通过 1483 / 1483，全部通过，0 FAIL（66.2s）**（`evidence\unity-xunity-p2-fixes\selftest-r18-final.log`）。给定基线约 1476/HEAD 1.87.33 为 1476；当前共享树有并行未提交改动（Electron/EmbedDisplay/Injection 等由其它代理修改），本任务新增 2 条 XUnity 断言、Unity 原 3 条断言扩充，实际总数 1483；无失败。最终 Core 代码只在测试后加一行 `shortcut:` 注释（无行为变化），本轮已核 Core/Cli/App 0 错误。

## 4. 只读提取回归（Bastion / A Small Village）

新 Debug CLI `bin\cli-r18\gtbox-cli.exe` + 各自全新 `GTBOX_DATA_DIR`，只读 `bastion-r4` 与 `unity-task80\game`（未改原件/未启动游戏）：
- **Bastion**：`扫描 57 个资源/块，提取 226 条`；**226 条 / 223 唯一**，`SourceLang=en`；与旧 `evidence\r4\project-r4-extract.json`（226/223）逐 `(File, Original)` **diff 0 增 0 删**；警告富文本 1 条（`unity|level0`，365 字符）；8 菜单 `Continue/Quit/New Game/High Scores/Gallery/Credits/Display Mode:/Full Window` 全在。中间版本（A–Z 放行）曾多出 `level7 Text monster A`、`Image monster A`（228 条），收窄为 B–Z 后恢复 226/223 且 diff0。
- **A Small Village**：`扫描 5 个资源/块，提取 100 条`；**100 条 / 87 唯一**，`SourceLang=en`；与旧 `evidence\r4\sav-regress\project-sav-r4.json`（100/87）**diff 0 增 0 删**；六菜单 `NEW GAME/CONTINUE/SETTINGS`(mono)+`SCENE GALLERY/CREDITS/EXIT`(resources.assets) 全在。
- 证据：`evidence\unity-xunity-p2-fixes\project-r18-bastion.json`、`project-r18-sav.json`、`extract-data-r18-bastion.log`、`extract-data-r18-sav.log`、`extract-diff.txt`（diff 为空）。

## 5. 旧 XUnity 缓存样例回归（新 CLI + 隔离文本）

`tools\compat-new-unity-xunity\regress_escape_cli.py --cli bin\cli-r18\gtbox-cli.exe --out p2-fix-test --result evidence\unity-xunity-p2-fixes\cli-regression.json`：**ALL_PASS=True**（`cli-regression.out`/`cli-regression.json`）。
- Bastion 旧缓存 `evidence\r3\newgame-2-autogenerated.txt`（真实 3 行：`v6d`、`<sprite\=31> x 0\n…`、`<color\=#B67844>Ben…`）：extract 226 → Import `1 个文件、3 条缓存条目、回填新增 3 条`（226→229；键完整无伪 key、自缓存空译文）→ 填译文导出 `6 条`（GTBox 817B、`\=` 转义正确、`Ben` 富文本行正确）→ 旧自缓存 Purge 到 0 字节 → 再 Import 6 条，`Ben`/sprite/人工边界（`Has \`、`Has \=x`、混合换行/等号/字面 `\n`/尾 `\`）全还原。
- A Small Village 旧缓存 `s2-autogenerated-200-selfcache.txt`（43 行）+ `autogenerated-after-s2.txt`（Gallery/High Scores 2 行真译文）：extract 100 → Import `2 个文件、45 条缓存条目、回填新增 20 条`（其余 25 个自缓存 key 已在提取项目中；Gallery 真译文正确填上，bad_keys=[]）→ 填译文导出 `7 条`（GTBox 693B）、旧自缓存 Purge 到 0 字节（真实译文文件未动）→ 再 Import，synthetic 与 `NEW GAME=【GT译】NEW GAME` 全部还原。
- 行为与 task-125 回归一致，无回退；未做新真机（本轮只做文件格式/只读提取）。

## 6. 未验 / 限制（如实）

- 仅规则级自测 + 只读提取 + 旧缓存 CLI 回归；**未启动真实游戏**，不声称新真机结果。
- `ShortUiLabels` 斜杠成对标签靠白名单（新组合如 `Open/Close` 需补词；已留 `shortcut:` 注释）；`LooksLikeProse` 两词门槛/场景短句门槛未大改，`Chapter 1` 等仍属既有门限（review 已注明另论）。
- `Sample B file`/短按键提示的放行依赖「非首位独立大写字母 B–Z」模式，不含 A（避免 `Image monster A`/`Text monster A` 对象名）；不含大写字母的短指令/更复杂 UI 仍可能漏，属启发式边界。
- `UnityXUnity` 未知转义序列保持原样（只解 `\\`/`\n`/`\r`/`\=`）；CRLF 仍规整为 LF（既有设计，未改）；XUnity 真实运行时是否把含反斜杠的 key/value 按 `\\` 解回仍属 review 提出的未验兼容性风险（本轮无新真机/未联网核对 XUnity 源码）。
- 其它引擎/平台未测；未改版本/未 commit/push/Release/签名。

## 7. 改动文件 / 证据索引

- `src\GTBox.Core\Engines\UnityAdapter.cs`（+13/-3）；`src\GTBox.Core\Translation\UnityXUnity.cs`（+4/-2）；`src\GTBox.App\SelfTest.Unity.cs`（+8/-2，17 条保留/15 噪声）；`src\GTBox.App\SelfTest.XUnity.cs`（+48，2 条新边界 Check）；`tools\compat-new-unity-xunity\README.md` 追加；本报告 `docs\evidence\unity-xunity-p2-fixes-2026-12-22.md`。
- 证据（`new-unity-xunity\evidence\unity-xunity-p2-fixes\`）：`selftest-r18-final.log`（1483/1483 PASS）、`extract-data-r18-bastion.log`、`project-r18-bastion.json`、`extract-data-r18-sav.log`、`project-r18-sav.json`、`extract-diff.txt`、`cli-regression.json`、`cli-regression.out`；临时目录 `new-unity-xunity\p2-fix-test\`、`data-r18-*`、`bin\cli-r18\`、`selftest-art-r18\`。
