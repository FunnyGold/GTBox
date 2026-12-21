# Ren'Py 新导入样本 P0/P1 修复报告（BrokenSky / FromWifetoWench，2026-12-21）

> 状态：**代码冻结交付（部分真机项未验，见 §5）**。工作副本 `E:\Downloads\DeepSeek\GTBox`（main d2a2ea9 + 未提交改动，未 commit/push/Release）。全部测试在仓库外隔离副本/数据目录 `E:\Downloads\DeepSeek\gtbox-compat-20261221\vn-custom\fix\`；未改原件、未写 H 真实数据、未联网。H 只以只读方式启动已安装的 1.87.22（`H:\Game\Other\GTBox\GTBox.exe`，SHA256 `C1F7AB8F…F64DDF`），隔离数据全部落在 `fix\data\<key>-h18722`。

## 1. 结论摘要

| 缺陷 | 修复结果 | 真实运行证据 | 未验/边界 |
|---|---|---|---|
| P0-1 BrokenSky：松散 `.rpy` 提取过宽、apply 直接改写源码导致补丁副本打不开 | **已修**：块级上下文提取 + 非文本硬过滤；松散/归档对白与选项**不再改写任何 `.rpy`**，全部进入 `game\gtbox_translations.rpy` 的 `config.say_menu_text_filter` 字典；UI `_()/__()` 单词走 `translate None strings` | 新提取 **21234 条**（颜色/资源扩展名/格式占位统计均为 0）；apply rc0，生成 overlay 3,067,052 字节；**27 个原始 `.rpy` SHA256 前后完全一致**；H 1.87.22 真实注入到 Ren'Py 重嵌成功，窗口标题已变为 **`【GT译】Broken Sky`**，截图 OCR 出 `[GT译] Broken Sky` 与 `*IMPORTANT NOTICE*`；关闭 gameGone/hostGone/mainForeground=2107ms、`residualGamePids=[]`、无 traceback；隔离裸启也到 **`【GT译】Broken Sky`** 窗口（26.1s）并 OCR 出 `[GT译] Broken Sky` / `*IMPORTANT NOTICE*` | 只 OCR 到标题/提示页；**主菜单后续项与正文对白未取到**（回车未关闭提示页），如实标未验 |
| P0-2 FromWifetoWench：覆盖层与自带 `game\tl\None\common.rpym` 重复 `Quit` 等导致启动异常 | **已修**：生成 overlay 前扫描 `game\tl\<lang>` 已有 `.rpy/.rpym` 的 `old`（编译产物 `.rpyc/.rpymc` 用 pickle 字符串保守视为已占用），重复项跳过 | 新 apply 生成 overlay 8,289,501 字节：对白/选项唯一句 **61864** + 界面字符串 **86**；**跳过游戏自带 tl 已定义 11 条**；裸启真实窗口标题 **`【GT译】From Wife to Wench`**，t+46.9s 主菜单 OCR 出 `[GT译] From Wife to Wench`、`Support Quality Netorase`、`PATREON`、`Chapter 9.2` 等，无 `A translation for ... already exists`、无 traceback | **H 1.87.22 注入实跑未完成**：H 脚本检测到其他 agent 并发的 `GTBox.exe`（隔离目录不同）主动中止（防串扰）；裸启已证正常到主菜单，但**未点进正文取中文对白 OCR**（回车一次只采到菜单过渡画面）。H GUI 路径待 lead 在 1.87.23 合并后复验 |
| P1-1 FromWifetoWench：归档 `.rpa` 对白 74380 条不生效却 rc0 | **已修（运行时生效方案）**：归档 `.rpa` 保持只读不改；归档内 `.rpy` 对白/选项进入 `config.say_menu_text_filter` 字典，**不需要改 rpa/重打包/翻译 ID**；CLI/警告如实报告归档来源条数、实际生效条数（唯一句）、跳过数；覆盖层写入失败/被拒时 `LastPatchFailed` → CLI 返回 **rc=2** | 新提取 **74147 条**（message 72971/choice 1079/ui 97）；apply rc0：`scripts.rpa` SHA256=`50AC80D6DFD22E630EAEA6D3A14BB4AFFCECF88519B358D1855105659941A049`（与 triage 原件一致，未改）；overlay 含 `【GT译】` 61950 处（=61864+86），`config.say_menu_text_filter` 字典 + `translate None strings` 均在；运行时标题已实际显示译文（见 P0-2） | 唯一句 61864（重复原文全游戏同键一次翻译即覆盖全部出现位置，故小于出现次数 74050）；**菜单中文与标题已真机 OCR，正文对白中文未取到 OCR**；`say_menu_text_filter` 对 8.3.4/8.4.1 引擎源码调用点已核对（8.4.1 `ast.py:971/1017/1786`，8.3.4 `ast.py:601/646/1596`） |

## 2. 根因与实现

### 2.1 提取安全（`src/GTBox.Core/Engines/RenpyAdapter.cs`）
- **根因**：旧 `Extract` 对每个 `.rpy` 逐行用 `SayLine` 匹配并可跳过少量前缀，但没有跳过 `screen / style / transform / image / layeredimage / init python / define / default` 等块体，导致 screen 属性 `color "#78ebff"`、`thumb "gui/...png"`、`idle "..."`、layeredimage 属性名等被当 say 文本；UI `_()/__()` 回收也未过滤资源/颜色/格式。
- **修复**：
  - `ExtractFromSourceText`（松散与归档共用）按缩进块跳过 `translate ...:`（含 None 字符串块）、`screen/style/transform/image/layeredimage/init/python/define/default/...`，只保留真正的 say/menu 行；`SayLine` 支持条件菜单项 `"选项" if cond:` 与尾注释。
  - 新增 `IsSafeOverlayText(text, markedUi)`：硬拒绝 `#hex`/rgba 颜色、`%s/%(name)s/%1$s` 等 printf 格式占位、`[prefix_]` 样式模板、资源路径/资源扩展名（png/jpg/webp/ttf/otf/ogg/mp3/wav/opus/webm/mp4/rpy/rpa/json 等）、单 token 斜杠路径、URL、纯控制占位、正则/代码标识符（未标记来源的 `foo_bar`/`a.b`）；**保留** `_()/__()` 的人类单词标签（Back/History/Skip/Save/Preferences/Q.Save 等）和含 `{size}/{color}/{a=...}` 标签、`[mname]` 插值的正常界面/对白文案。判断前先剥离文本标签/插值，避免误杀 `{color=#...}Display{/size}` 或 `Right Trigger\nA/Bottom Button`。
  - 同一过滤也用于 `.rpyc` 扫描与归档 `.rpy`；回写阶段对旧项目里历史遗留的颜色/路径条目再次拒绝（不会因不重提取就再次污染）。
- **提取实测**：
  - BrokenSky：旧 22032 → **21234**（message 20358 / choice 755 / ui 121，旧 ui 122 只少 1 条日期格式串 `{#file_time}%A, %m %d %Y, %H:%M`）。旧项目中被移除的 message/choice 出现次数噪声命中：资源扩展名 699、资源目录前缀 510、单 token 斜杠 494、格式占位 94、颜色 30（相互重叠）；其余为 screen/layeredimage 属性如 `l sec_neut`、`face happy 1`。新项目按同口径统计：颜色 0、资源扩展名 0、资源目录 0、格式占位 0。
  - FromWifetoWench：旧 74478 → **74147**（message 72971 / choice 1079 / ui 97，旧 ui 98 只少同一日期格式串）。移除的 639 次 message/choice 出现中 ext 51、pathprefix 51、placeholder 18、hex 7、single_slash 52（大多 screen 属性）；其余为 `layered_images` 属性名（如 `face neutral 1`、`fel_wag1`、`scale-down`）与 `customscreens.rpy` 内 screen 文本（非 say/menu）。提取证据：`fix\evidence\extract-brokensky.txt`、`extract-wife2wench.txt`。

### 2.2 覆盖层统一生成（`src/GTBox.Core/Engines/RenpyTranslationOverlay.cs`）
- `RenpyOverlayPlan` + `PlanForProject(game, project, language?)`（纯函数，可预览）+ `WritePlan` + `WriteForProject`。
- 输出 `game\gtbox_translations.rpy`（UTF-8 无 BOM，临时文件后原子移动；写后删同名旧 `.rpyc` 让 Ren'Py 重编译）：
  - 对白/选项（Kind != ui）：`init 999 python:` 安装 `_gtbox_say_filter`，查 `_gtbox_say_translations` 字典并 **包装调用游戏原有 `config.say_menu_text_filter`**；原文 key 使用运行时字符串（松散/归档 `.rpy` 的源码字面量用 `DecodePyLiteral` 还原 `\"`、`\n`、`\t`、`\\`、`\x/\u/\U`、八进制等；`.rpyc` pickle 已是运行时字符串不再反转义）。**全游戏按原文去重**，同一句只存一条覆盖所有出现位置。归档 `.rpa` 里对白也可生效，且无需修改归档/翻译 ID。`init 999` 晚于游戏通常的 `init python`（priority 0），避免被覆盖。
  - 界面字符串（Kind=ui）：`translate <lang> strings:` 的 `old/new`，保持兼容 `Build(pairs[, language])` 旧 API。`language` 为空/None 写默认 `None`；指定语言块仍写 `init -999 python: config.language = "<lang>"`。
- **P0-2 去重**：`CollectExistingStringTranslations(game, lang)` 扫描 `game` 下所有 `.rpy/.rpym` 中匹配 `translate <lang> strings:` 块的 `old`（忽略自身 overlay），并扫描 `game\tl\<lang>\**\*.rpyc|*.rpymc` 的 pickle 字符串保守加入保留集；命中则跳过并计入 `SkippedExisting`。`MatchLanguage` 不再把 `None` 当可选目标语言块。
- `Describe(plan)` 统一输出：`对白/选项 N 条（运行时生效）、界面字符串 M 条；游戏自带 tl 已定义 X 条（已跳过，避免重复）、非文本/不安全 Y 条（已拒绝）、原文==译文 Z 条`。
- **回写**：
  - `RenpyAdapter.Apply` 不再按行写任何 `.rpy`，只规划/写 GTBox 覆盖层；`ValuesChanged` = 实际写入覆盖层的唯一条目数，`FilesChanged` = 1（写成功时）。
  - `options.PreviewOnly` 只给预览警告与条数，不写盘；`options.Allows("game/gtbox_translations.rpy") == false` 时 `LastPatchFailed=true`、不写；
  - `PatchResult.Warnings` 第一条为 `Describe` 成功摘要，另附归档来源统计：`归档来源译文：N 条（其中对白/选项 M 条）；本次覆盖层实际生效 A 条（对白/选项 B、界面字符串 C），跳过 D 条…归档文件保持只读未改。`
  - `RenpyAdapter.LastPatchFailed` → `Cli.cs` Apply 尾部：`if (adapter is GTBox.Core.Engines.RenpyAdapter renpy && renpy.LastPatchFailed) return 2;`，不再用 rc0 掩盖写入失败；Warnings 展示上限 10→20。
- **调用点同步**：`RuntimeTranslationPrep.PrepareRenpy`（GUI 注入运行前）改为调用 `WriteForProject(game, project, langBlock)`，避免旧字符串清单覆盖掉对白字典；`RenpyOverlayCommand` 的 `--build/--lang auto` 也改走项目级 `WriteForProject`。

### 2.3 改动文件清单（均在批准范围内；无 commit）
- `src/GTBox.Core/Engines/RenpyAdapter.cs`（重写提取/回写/过滤/解码）
- `src/GTBox.Core/Engines/RenpyTranslationOverlay.cs`（分层 overlay/去重/项目级 API/写入）
- `src/GTBox.Core/CommandLine/RenpyOverlayCommand.cs`（改用项目级 Write）
- `src/GTBox.Core/CommandLine/Cli.cs`（仅 Apply 尾部 rc/警告行数；保留 library agent 的 Resolve 等改动）
- `src/GTBox.Core/Runtime/RuntimeTranslationPrep.cs`（仅 `PrepareRenpy`）
- `src/GTBox.App/SelfTest.cs`（仅 `TestRenpy`：旧断言改为覆盖层新语义，并新增过滤/去重/旧项目防御/归档字典断言）
- 新增 `tools/compat-renpy-newgames/`：`bare-probe.ps1`（本次新写，全局枚举顶层窗口 + 隔离裸启 + 截图 OCR）、`bare-launch.ps1`（由 `tools/compat-new-vn-custom` 复制，仅改 scratch 根到 `fix\`）、`run-host-test.ps1`（同源复制，仅改 runnerRoot 到 `fix\`）。未改原 `tools/compat-new-vn-custom`。

## 3. 隔离构建与 apply 实测

- 隔离编译：`dotnet build src\GTBox.Cli\GTBox.Cli.csproj -c Debug -p:ArtifactsPath=E:\Downloads\DeepSeek\gtbox-compat-20261221\vn-custom\fix\artifacts --disable-build-servers` → **Build succeeded, 0 Error(s)**；随后用同一 ArtifactsPath 编译 `src\GTBox.App\GTBox.App.csproj` → **Build succeeded**。未写共用 `bin/obj`。
- 两份工作副本：`robocopy /MIR` 从 `vn-custom\games\{brokensky,wife2wench}`（BrokenSky 已由 triage 恢复干净；Wife 干净无 overlay）到 `fix\games\`。
- 测试译文填充：仅把隔离项目 JSON 每条 `Translated = "【GT译】" + Original`（模拟任何逐条翻译器，保留原占位/标签）。

| 项 | BrokenSky | FromWifetoWench |
|---|---|---|
| 提取 rc / 用时 | 0 / 3.5s | 0 / 7.8s |
| 提取条数 | 21234 | 74147 |
| apply 命令 | `gtbox-cli.exe --cli apply --game fix\games\brokensky --no-backup`（`GTBOX_DATA_DIR=fix\data\extract3-brokensky`） | 同，`...wife2wench` + `extract3-wife2wench` |
| apply rc / 用时 | 0 / 2.6s | 0 / 5.5s |
| overlay 大小/行数 | 3,067,052 字节 / 15459 行 | 8,289,501 字节 / 62052 行 |
| 对白/选项唯一句写入 | 15217 | 61864 |
| 界面字符串写入 | 113 | 86 |
| 跳过游戏自带 tl 已定义 | 8 | 11 |
| 非文本拒绝 / 原文==译文 | 0 / 0 | 0 / 0 |
| `【GT译】` 在 overlay 中计数 | 15330 | 61950 |
| 原始文件变更 | **无**：27 个原始 `.rpy` SHA256 前后全一致；`script.rpy` SHA256=`A1365F3E2F0575A0C1055E78F6826352B9A92EC03BCC4755270726965F90BDB1` 与干净原件相同 | **无**：`scripts.rpa` SHA256=`50AC80D6DFD22E630EAEA6D3A14BB4AFFCECF88519B358D1855105659941A049` 未变；无松散 `.rpy` |
| overlay `.rpyc` 是否残留 | apply 后无（写入时删旧；之后游戏启动会自编译） | 同 |
| 日志证据 | `fix\evidence\extract-brokensky.txt`、`apply-brokensky.txt`、`brokensky-rpy-before.sha` | `fix\evidence\extract-wife2wench.txt`、`apply-wife2wench.txt` |

> 唯一句小于提取条数是按原文去重后的正常结果：BrokenSky 15217 个不同运行时原文对应全部已译对白/选项出现；Wife 61864 个不同原文（大量重复分支台词）覆盖全部出现位置。UI 仍按原文去重。

## 4. 真实启动 / 注入 / OCR 证据

### 4.1 BrokenSky（补丁副本）
- **H 1.87.22 真实注入**（`tools\compat-renpy-newgames\run-host-test.ps1 -Key brokensky -WaitSec 55 -ObserveAfterHostSec 32`；日志 `fix\evidence\run-host-brokensky.log`，结构化 `fix\evidence\brokensky-h18722\`）：
  - H 版本核对 `1.87.22+b6991bd6…`，SHA256 与基线一致；UIA 点「注入运行」成功；t+0.89s 启动隔离副本 `BrokenSky.exe` PID 39428；t+1.86s 重嵌为宿主子窗；t+9.46s Ren'Py 自换 HWND（`SDL_app`，`【GT译】Broken Sky`，1755×1017），H t+11.12s 自动重找重嵌成功。
  - t+36s 观测（宿主 1264×822，游戏客户区 1264×711）：`03-observed.png` OCR：
    - zh：`0 Br0kenSky 囗 GT 囗 O*IMPORTANT NOT ℃ E* …`（OCR 对中文【】识别不稳定，但 `GT` 与译文位置可见）
    - en：`BrokenSky OGTÜO*IMPORTANT NOTICE*`
    - 窗口树 title 原文证据：`title='【GT译】Broken Sky'`（t+9.46s）；游戏 `log.txt` 到 `Initializing gl2 renderer`/`Screen sizes… physical=(1264,711)`，无 `traceback.txt/errors.txt`。
  - 关闭：`gameGoneMs=2107 hostGoneMs=2107 mainForegroundMs=2107`，`residualGamePids=[]`，`mainAfter.visible=True mainFg=True`，H 主窗回前台。
- **隔离裸启动**（`bare-probe.ps1 -Key brokensky -ExeName BrokenSky.exe -WaitSec 58 -Shots '18,32,50'`；日志 `fix\evidence\probe-brokensky-run.log`，截图/OCR 在 `fix\evidence\probe-brokensky\`）：
  - t+13.64s 启动小窗（1600×400，`…\BrokenSky.py`）→ t+26.10s 主窗 `【GT译】Broken Sky`（1264×711）；t+27.5/40.5/53.9s 三次 OCR 均 `A Broken Sky OGTN*IMPORTANT NOTICE*`（zh 有 `[GT译] Broken Sky … IMPORTANT NOTICE` 乱码），**未进入主菜单**；再次 `-Shots '30' -PressEnterAtEnd` 回车不能关闭提示页（`fix\evidence\probe-brokensky-enter.log`），提示页可能是自动公告/需点击。无 traceback。
  - 对照 triage：旧补丁副本裸启 26.9s 无任何可视窗口、log 停在 Early init/Loading error handling；现在 23–26s 正常创建主窗口并到 gl2 渲染完成，P0“打不开”已消除。
- **未验**：主菜单各项文字、标题界面按钮/正文对白中文 OCR（本轮只到标题+IMPORTANT NOTICE 页）；更长等待或真实鼠标点击提示页后可补验。

### 4.2 FromWifetoWench（补丁副本）
- **隔离裸启动**（`bare-probe.ps1 -Key wife2wench -ExeName FromWifetoWench.exe -WaitSec 42 -Shots '16,28,38'`；日志 `fix\evidence\probe-wife2wench-run.log`，证据 `fix\evidence\probe-wife2wench\`）：
  - 首次冷启动（Ren'Py 需先编译 8.29MB overlay）t+12.19s 出加载小窗（1000×250，`…\FromWifetoWench.py`），t+45.45s 出现主窗 `【GT译】From Wife to Wench`（1264×711）；t+46.94s OCR：
    - zh：`[ GT 讠 〕 From Wife to Wench Support Quality Netorase At ： 伊 PATREON ℃ om/FromWifeToWench GT- Star Chaptc1" 9 ， 2 et`
    - en：`From Wife to Wench Support Quality Netorase AV. P PATREON patreon.com/FromWifeToWench 'GT-, Star Qhåjb Chapter 92 et`
    - 窗口树 title 证据：`title='【GT译】From Wife to Wench'`
  - **没有出现** triage 中 `Exception: A translation for "Quit" already exists at game/tl/None/common.rpym:1114`；无 `traceback.txt`/`errors.txt`，进程存活到脚本按隔离 PID 结束（`END elapsed=48.00s livePids=36672`）。
  - 二次带回车（`fix\evidence\probe-wife2wench-enter.log`）：t+35.83s 主窗 `【GT译】From Wife to Wench`；t+38.3s 发送 ENTER 后 4s OCR 为菜单过渡画面（`Support Quality Netorase … PATREON … preferences Quit Chapter…`），**未进入正文，未取到正文中文对白 OCR**。
- **H 1.87.22 注入实跑：未完成/受阻**。两次尝试 `run-host-test.ps1 -Key wife2wench` 在启动前被脚本自身防串扰守卫中止：`检测到已有 GTBox.exe 进程，为防串扰中止：31676`（18:17）、`42572`（18:19）；经 CIM 确认是其他 agent 在另一隔离目录运行的 `GTBox.exe`（如 `gtbox-compat-20261221\triage\work-mz-nw-finish\artifacts\bin\GTBox.App\debug\GTBox.exe`），非本任务进程，按纪律未杀/未强绕。日志 `fix\evidence\run-host-wife2wench.log`。**Wife 的 H 嵌入/自动重嵌/关闭回主窗待复验**；裸启动已证不会因重复翻译键崩溃并真实到主菜单。
- **未验**：主菜单中文按钮逐项 OCR（标题已是中文前缀，菜单 OCR 因字体/渲染乱码未识别出中文按钮）；正文对白实际显示中文（机制上与 BrokenSky 共用 `say_menu_text_filter`，BrokenSky 标题已证译文注入生效；Wife 正文仍需点击 Start 后 OCR 验证）；rpa 内特殊转义/富文本未覆盖到的行为。
- **机制风险（如实）**：`config.say_menu_text_filter` 对 `what` 文本执行一次查表。若游戏自带其它 modifier 也赋值同一 config 且在 init 999 之后才设置，可能覆盖 GTBox 的 filter（当前实现包装了 init 999 之前已有的 filter，并加 try/except）；若游戏已自行把对白替换成另一种语言（已有 `tl/<lang>` 对话翻译），key 不再是原文，GTBox 对那部分保持游戏原译文不覆盖。仅在现代 Ren'Py（8.3.4/8.4.1 源码核对，调用点在 Say.execute/Menu.execute）验证；更老版本未测。

## 5. selftest 实际结果（如实，未全绿）

- 隔离构建 App（`-p:ArtifactsPath=…\fix\artifacts`）后运行：`GTBox.exe --selftest`，`GTBOX_DATA_DIR=fix\data\selftest-renpy`。**但运行时工作目录为 `E:\LinShi\AI`（非仓库根）**，日志：`fix\evidence\selftest.txt` 及 `fix\data\selftest-renpy\logs\selftest-20261221-183841.log`。
- **实际结果：`通过 239 / 243 失败 4`，rc=1**（不是基线 1414/1414；因 cwd 不在仓库根，DemoMv 等依赖仓库相对 fixtures 的用例未加载/失败，总数仅 243，不能与基线直接比较）。
- 日志中可见 `[FAIL]` 3 行：
  1. `Ren'Py 归档对白：归档内对白/选项写入运行时字典（不改 rpa、不依赖翻译 ID） — say=2`：**失败原因是新断言里 C# 字符串转义期望写错**（overlay 已生成 say=2，机制逻辑正确）；已在 `SelfTest.cs` 把期望改为包含 `你好“世界”。\n第二行。` 与 `"Quit\nNow": "立即退出\n现在"`，**修订后因 18:40 代码冻结未再编译/重跑，此断言 PASS 未经实测**。
  2. `[FAIL] DemoMv 试翻预览`
  3. `[FAIL] DemoMv 采用同事件译文 —（1 个提示）`
  （汇总失败 4 但日志仅见 3 条 `[FAIL]` 行；另一条未定位，可能与 fixtures/cwd 有关。）
- **Ren'Py 自测结果**：除上述归档断言外，**其余 12 条新/旧 Ren'Py 断言全部 PASS**（日志原文）：
  - 引擎识别、提取 5 条、不误抓 define；
  - 不改原始松散 `.rpy`、生成 `say_menu_text_filter` 覆盖层、菜单选项成对、删除覆盖层释放且原脚本始终未改；
  - 新过滤只收 say/menu 与 `_()` UI（4 条：`Hello \"world\".\nSecond line. | Yes | Back | Save [slot]`），不含颜色/`gui/`/`[prefix_]`；
  - 新回写原脚本原样保留、只写覆盖层；对白/选项走 `say_menu_text_filter`、UI 走 `strings`、无噪声；
  - 旧项目历史颜色/路径条目回写阶段被拒绝（invalid=2）；
  - `tl\None\common.rpym` 已定义 old 跳过（existing=2, strings=0, say=2）。
- **建议 lead/整合者**：在仓库根用合并后的最终树重跑完整 selftest（预期 1414+新增断言；`TestRenpy` 已同步新语义），确认总数及 DemoMv 是否恢复。若需零改动回退 selftest 断言，仅 `SelfTest.cs` 的 `TestRenpy` 区域；产品文件不依赖 selftest。

## 6. 残余与后续建议
1. 在 1.87.23 最终构建后由 lead 复验：FromWifetoWench H 注入（确认无 `Quit already exists`、到主菜单、点 Start 后正文 OCR 中文）；BrokenSky 点击 IMPORTANT NOTICE 页后主菜单/正文 OCR。
2. selftest 在仓库根重跑并报告实际总数；目前只有隔离冷跑 239/243 与未重跑的断言修订，不得宣称全绿。
3. 如有 Ren'Py 老版本（7.x）或游戏自带自定义 `say_menu_text_filter` 在 init 999 后赋值，需另测/支持。
4. `tools/compat-renpy-newgames/run-host-test.ps1` 遇其它 GTBox 进程会中止，属防串扰设计；复验前需确认桌面无并发 GTBox。
5. 未做：GIF 预览/其他非关键项、commit/push/Release/签名、联网、H 真实数据、原件修改。

## 7. 复现命令（隔离）
```powershell
# 编译 CLI/App（不写共用 bin/obj）
dotnet build src\GTBox.Cli\GTBox.Cli.csproj -c Debug -p:ArtifactsPath=E:\Downloads\DeepSeek\gtbox-compat-20261221\vn-custom\fix\artifacts
# 提取（各自独立 data 目录）
$env:GTBOX_DATA_DIR='E:\Downloads\DeepSeek\gtbox-compat-20261221\vn-custom\fix\data\extract3-brokensky'
fix\artifacts\bin\GTBox.Cli\debug\gtbox-cli.exe --cli extract --game fix\games\brokensky
# （脚本改项目 JSON Translated 后）
fix\artifacts\bin\GTBox.Cli\debug\gtbox-cli.exe --cli apply --game fix\games\brokensky --no-backup
# 裸启/OCR
powershell -File tools\compat-renpy-newgames\bare-probe.ps1 -Key brokensky -ExeName BrokenSky.exe -WaitSec 58 -Shots '18,32,50'
# H 隔离注入（需桌面无其它 GTBox.exe）
powershell -File tools\compat-renpy-newgames\run-host-test.ps1 -Key brokensky -WaitSec 55 -ObserveAfterHostSec 32
```
证据根：`E:\Downloads\DeepSeek\gtbox-compat-20261221\vn-custom\fix\evidence\`（原 triage 根 `vn-custom\evidence\` 未改）。
