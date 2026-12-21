# Ren'Py 非 say 自定义 screen / 名称屏文本：最小安全提取+运行时钩子与真机 OCR（2026-12-22）

> 状态：**部分成功并已真机正证**。按 ponytail 最小方案，只补了「screen 直接 `text/textbutton/label "静态字面量"` + `renpy.input("静态提示")`」这一类此前漏翻的文本；真机 OCR 证明 Wife 主菜单原先漏翻的 `Chapter 9.2 Beta` 与名称屏 `Enter the name of the famed Maiden of Jade...` 已显示中文、正常 say 仍中文、无方框/traceback。协议/条款与 BrokenSky 主菜单等**纯烘焙 PNG 图片**无法用文本钩子安全翻译，边界已列明。selftest 对本任务最终代码 **1448/1448 全部通过**（含新增 2 条断言；不是 lead 口述的 1450，实际总数照实）。

## 1. 只读定位（改代码前）
- Wife `scripts.rpa` 用 `tools\compat-renpy-verify\rpa_extract.py` 只读解出到 `fix\work\wife-rpa`（678 文件=339 rpy+339 rpyc）。
- **Wife 协议/条款**：`disclaimer.rpy` 只有 `show disclaimer1..6` + `pause` + `with dissolve` + 一个 `menu: "Continue" / "I don't agree"`。`images.rpa` 文件清单确认 `images/disclaimers/disclaimer1..6.png`（10,598 / 52,552 / 109,941 / 179,673 / 269,797 / 178,626 字节）。前轮 OCR 看到的 `By clicking Continue, you agree ... (1) [ ] Continue (2) [ ] I don't agree` 等整段都是**图片内烘焙文字**，不是 Ren'Py text/screen 字符串，纯文本钩子不可安全翻（需图片 OCR+重绘/覆层，本轮不做）。`disclaimer.rpy` 的菜单两项仍由已有 say_menu_text_filter 覆盖，但图片内假复选框文字无法覆盖。
- **Wife 开场演出**：`charactercreation.rpy L8-15` `n "..."` 与带颜色标签引号 who 的 say 已在 1.87.25 修复并本轮 OCR 再次正证；不是 screen 文本。
- **Wife 名称屏**：`charactercreation.rpy L21/L51` 及 `prologue100_sexy/043/061_dom` 共 5 处 `renpy.input("提示", default=...)`，提示是**静态 Python 字符串参数**，不在 say/menu/_() 中→过去完全漏提。另有 4 条 `renpy.input` 重复提示（宠物名 2 处），唯一提示 4 条。
- **Wife 自定义 screen 文本**：`customscreens.rpy`/`screens.rpy` 存在大量行首 `text "..."`/`textbutton "..."`/`label "..."`，未用 `_()`（Ren'Py `sl2.DisplayableParser("text", renpy.text.text.Text...)` 直接构造 Text，不会自动走 translate strings）。例：主菜单 `screens.rpy:484 text "Chapter 9.2 Beta"`（显式 `font "blackchancery.regular.ttf"` size 80）、`customscreens.rpy:1344 "{size=*2}Meanwhile, in Oak's Crossing...{/size}"`、`prologue_start` 的 `{size=*3}From Wife to Wench{/size}`/`Chapter 1`、HUD `Gold Coins: [gold]`、`Enabled!`/`Disabled.` 等。
- **BrokenSky imagebutton**：主菜单 `screens.rpy:312 navigation2` 是 `imagebutton idle "gui/main_menu_new/l_hand_idle.png" ... hovered Show("start_main") ... action Start()`，`popup_screens.rpy:722-735` 的 `start_main_glitch` 等指向 `gui/main_menu_new/start_main.png` 等图片；`imagebutton` 无文本属性，名称/选项全是 PNG→**纯图片，无法安全文本翻译**（要改图/OCR 重绘，不做）。BrokenSky NOTICE 文字是正常 say，已在 1.87.25 真机中文；其 UI 菜单按钮多数也是图片，前轮只翻 `_()` 文本。
- **运行时变量/纯图片边界**：`[var]` 插值本身可保留占位翻静态模板；`"..." + variable`、`.format/f-string`、逻辑值、`add "image"`、`imagebutton`、`show screen` 的图片文字不提取。不提取 `screen`/`layeredimage` 属性（旧过滤继续生效）。

## 2. 最小实现（仅两个 Renpy*.cs + 2 条 selftest 断言）
### 2.1 `src\GTBox.Core\Engines\RenpyAdapter.cs`
- 新增 `ScreenTextLine = ^\s*(?:text|textbutton|label)\s+"(?<text>...)"(?<after>.*)$`（只认行首关键字+双引号字面量；后续属性/冒号保留不参与 key）。`after` 以 `+`/`%`/`.format`/`.replace` 开头（运行时拼接）跳过。
- 新增 `InputCallLine = renpy\.input\(\s*"(?<text>...)"`，扫所有非注释行（含 `python:` 块），抓静态 prompt。
- `ExtractFromSourceText` 主循环后追加 runtime pass：`DecodePyLiteral` 还原运行时字符串→去重→`\s(?:==|=|!=)\s` 调试/赋值样式 HUD 拒绝（过滤了 mc_pervert/Respect/Love/p015_2flag 等 4 条）→`IsSafeOverlayText(runtime, markedUi:false)` 复用现有安全过滤（颜色/资源/URL/printf/正则/代码拒绝）→`TextFilter.ShouldTranslate`→Segment `Kind="runtime"`，`File/Locator` 保留源码位置。
- 代码内 `shortcut:` 注释：仅双引号静态字面量；f-string/变量/动态拼接/纯图片不提取，有需求再扩。
- **Wife 新提取**：`扫描 339 个脚本，提取 75133 条对白/选项`：message 73791 / choice 1079 / ui 97 / **runtime 166**（=2 个名称 input prompt + 164 个 screen 文本；去重后 overlay 实际有效 runtime 165，2 条重复宠物名 input 合并）。对照上轮 74967：+164 screen 字面量 +2 input 提示。go=75133。
### 2.2 `src\GTBox.Core\Engines\RenpyTranslationOverlay.cs`
- `RenpyOverlayPlan` 增 `RuntimeEntries`，`TotalEntries = Say + String + Runtime`，`Describe` 增 `屏幕/输入常量 N 条（运行时）`。
- `PlanForProject`：`Kind=="runtime"` 条目走独立 `runtimeTexts` 字典（**不混入 say_menu_text_filter 字典，也不混入 translate strings**；重复原文按字典去重；`DecodePyLiteral` + 同一 `IsSafeOverlayText(markedUi:false)` 二次校验；`original==translated` 跳过）。
- `AppendRuntimeTexts`：生成 `init 999 python:` 的 `_gtbox_rt_translations = {...}` + 两个最小钩子：
  1. `renpy.text.text.Text.__init__` 包装（幂等 `_gtbox_rt_patched`）：仅当 `isinstance(text,str)` 且**精确命中**字典时替换；另外若 kwargs 有显式 `font`，经 `_gtbox_wrap_font` 做同一 CJK FontGroup 回退（否则显式 `font "blackchancery..."` 的 `Chapter 9.2 Beta` 中文前缀会是方框）。
  2. `renpy.input` 包装：仅对 `prompt` 字符串精确查表后调用原 `renpy.input`；不命中/异常保持原值。
- `AppendSayFilter` 字体回退小重构：抽出 `_gtbox_wrap_font(font)`（缓存 FontGroup；无字体文件或异常返回原值），style 列表调用它，并把 **`input_prompt`** 加入样式列表（Wife 输入提示用 `style input_prompt is default` + `gui.text_properties("input_prompt")` 显式字体；漏它时中文提示不显示，本轮真机发现并修正）。
- 原有 say filter、translate strings、CJK 字体复制/`Remove` 删字体/`EnsureCjkFont` 全部不变。
### 2.3 selftest（`src\GTBox.App\SelfTest.cs`，TestRenpy 内新增）
- 新断言 1：`Ren'Py screen/input：直接 text 常量与 renpy.input 提示进 runtime，拼接不收`（脚本 `text "Enabled!" color "#fff"`、`text "[x] " + suffix`、`e "Hello"`、`$ n = renpy.input("Enter your name:")` → runtime 仅 2 条 Enabled!/Enter your name:）。PASS。
- 新断言 2：`Ren'Py screen/input：runtime 进独立字典 + Text/renpy.input 钩子，不混入 say/strings`（RuntimeEntries=2/SayEntries=1/StringEntries=0，Content 含 `_gtbox_rt_translations`/`_gtbox_text_init_rt`/`_gtbox_input_rt` 且不含 `[x] `）。PASS。

## 3. 真机验证（隔离副本 + 自建 Debug 宿主，H 1.87.27 GUI 被其它 agent 持续占用）
- **为何用 Debug 宿主**：本轮多次准备用已装 H 1.85…实际是 **H 1.87.27+e62fa14** (`GTBox.exe` ProductVersion `1.87.27+abbb543...` SHA `1DF6D62C…EB175`)，但运行期间其它 agent 持续占用 `H:\Game\Other\GTBox\GTBox.exe`（PID 11556/43256 等），host-run 防串扰/驱动选窗会冲突。按 task 允许的「H/Debug」用仓库 HEAD `e62fa14` + 本改动隔离构建的 `fix\artifacts4\bin\GTBox.App\debug\GTBox.exe` 作宿主：`tools\compat-renpy-verify\host-run-debug.ps1`（复制自 host-run.ps1，仅把 `$hExe` 指向隔离 Debug exe、隔离 data/home/evidence 改 `*-body5-dbg`、防串扰 guard 只检查同 exe）；`drive-game.ps1` 增 `-HostExePath` 精确选择该宿主进程。实际 `result.json`：`runtimeProcess.path=...artifacts4\bin\GTBox.App\debug\GTBox.exe`、SHA256 `1F397D3A8F3B0F7625F081C156FE7D1926094F912185A3E58A88970BB095C130`、close `gameGoneMs=3159/residualGameProcesses=[]/returnedToMain=True/foreground=GTBox`。**不冒充 H 安装版真机**；H 1.87.27 与 Debug 共用同一 Ren'Py 8.3.4 引擎/同一覆盖层格式。
- 游戏副本：从 `vn-custom\games\wife2wench` robocopy /MIR 重置 `fix\games\wife2wench`（无 gtbox），新隔离数据 `fix\data\body5-wife2wench`。测试译文：非 UI/runtime 全部 `【实测】`+原文（保留 4 条开场纯中文），UI 前缀；runtime 全部 `【实测】`+原文，另 4 条纯中文：2 个 input prompt 译为 `【实测】请输入那位闻名遐迩的翡翠少女（也就是你的妻子）的名字：` / `【实测】请输入你的名字：`，`{size=*3}From Wife to Wench{/size}`→`【实测】{size=*3}从妻子到荡妇{/size}`，`Chapter 1`→`【实测】第一章`。
- apply（本任务最终 CLI，artifacts4）：rc=0，`对白/选项 62570 条、界面字符串 86 条、屏幕/输入常量 165 条（运行时）`；`gtbox_translations.rpy` **8,472,931 字节**（含 `_gtbox_rt_translations`、`_gtbox_text_init_rt`、`_gtbox_input_rt`、`def _gtbox_wrap_font`、样式含 `input_prompt`）+ `gtbox_cjk_font.ttf` 9,753,388 字节。日志 `fix\evidence\body5-verify\apply2-wife2wench.txt`。
- 真机驱动（`fix\evidence\body-wife2wench-driver\timeline.txt`、`fix\evidence\wife2wench-body5-dbg\`；前一次未加 input_prompt 的失败对照在 `body-wife2wench-driver-screen-pre\`、`wife2wench-body5-dbg-pre\`）：
  - **此前漏翻的 screen 静态字面量 → 中文显示**：主菜单帧 `009-wife-game.png` OCR：`...PATREON patreon.com/FromWifeToWench 〖 实 测 〗 ChaptCl' 9 · CBct ...`（原文 `text "Chapter 9.2 Beta"`，无 `_()`、显式 font blackchancery；`〖实测〗` 中文前缀可读非方框，英文尾部为原字体的艺术字 OCR 失真）。对照上轮同帧只有 `Chapter 9.2` 英文无实测。
  - **此前漏翻的名称屏 `renpy.input` 提示 → 中文显示**：帧 `030/031/032-wife-game.png`（04:23:33–04:23:38，冻结直到宿主 observed）OCR：`〖 实 测 〗 请 输 入 那 位 闻 名 遐 迩 的 翡 翠 少 女 （ 也 就 是 你 的 妻 子 ） 的 名 Cassandra ...`（提示文字+默认名 Cassandra；整屏无方框）。**H/Debug 宿主最终 observed** `wife2wench-body5-dbg\03-observed.png`、`03-observed.zh.ocr.txt` BOX：`〖 实 测 〗 请 输 入 那 位 闻 名 遐 迩 的 翡 翠 少 女 （ 也 就 是 你 的 妻 子 ） 的 名`（709×24px，y=664）+ `Cassandra`（y=719）。之前英文提示 `Enter the name of the famed Maiden of Jade...` 已完全替换为中文。
  - **正常 say 仍中文**：同轮 #15/#16 `〖实测〗三名冒险者穿过茂密的森林时…`；#17 带角色名 `〖实测〗你认真的吗？！翡翠少女居然离开了冒险者之路？！`；#18 `〖实测〗To settle down as...`（前缀中文+英文可读）；#19 `〖实测〗That is what the ealdorman...`。全部无方框/traceback/errors.txt。
  - 首轮未加 `input_prompt` 时主菜单 `Chapter 9.2 Beta` 已显示实测前缀，但名称屏只有 `Cassandra` 不见提示；定位为 `input_prompt` style 显式字体无 CJK 回退→加入列表后复验成功（`body-wife2wench-driver-screen-pre\031-wife-game.png` 为对照）。
- 未用真实 H1.87.27 安装版跑本轮（GUI 占用）；逻辑与 1.87.27 相同，仅宿主 exe 不同，交付后请 lead 在最终安装版抽验。

## 4. 明确边界（未翻/不可安全翻）
1. **Wife 协议/条款 `disclaimer1..6.png`**：纯图片字体烘焙，本轮真机 OCR 仍为英文（`By clicking Continue...` 等）；不改图/OCR重绘无法翻，不宣称已翻。
2. **BrokenSky 主菜单 imagebutton/悬停字**：`gui/main_menu_new/*.png` 图片、`start_main_glitch` 等仍是图片，未翻；BrokenSky NOTICE 是 say 已翻。
3. **动态拼接文本**：`textbutton "([the_key]) " + i.caption`（Wife 自定义 choice）、`renpy.input(变量)`、f-string、`.format`、运行时拼接、`[var]` 的变量值本身不能/未替换；含 `[var]` 的静态模板可翻译并保留占位，但本轮未逐个真机验证全部 164 条（仅主菜单/名称屏正证 + 提取覆盖 164 条）。
4. 纯图片、颜色/路径/printf/正则/URL 等仍由安全过滤拒绝；本轮 runtime 新增 166 条中拒绝 4 条调试赋值 HUD，无资源/颜色噪声（检查 0 条）。
5. Text 钩子只精确查表，不影响未登记文本；如游戏使用自定义 Text 子类绕过 `renpy.text.text.Text`、或把文本画在图片里，仍需各自方案。若游戏在 init 999 之后替换 `renpy.text.text.Text`/`renpy.input`，钩子会被覆盖（当前两游戏未见）。
6. 本轮未跑 BrokenSky/TheHeroine 真机回归、未改其它引擎；`selftest` 实际 1448/1448（见 §5）。

## 5. selftest 实际结果
- 对本任务最终代码（含 `input_prompt` 一行）重新 `dotnet build src\GTBox.App\GTBox.App.csproj -c Debug -p:ArtifactsPath=fix\artifacts4`：**0 错误**（38.1s）。
- 构建输出临时复制到仓库内 `tools\compat-renpy-verify\selftest-run\`（让 `SelfTest.LocateFixture` 从 BaseDirectory 向上找到 `tests\fixtures`，运行后已删除），`GTBOX_DATA_DIR=fix\data\body5-selftest`，工作目录仓库根运行 `GTBox.exe --selftest`：**退出码 0，通过 1448 / 1448 ✔ 全部通过**，无 `[FAIL]`；日志 `fix\evidence\body5-verify\selftest-final.log`（上一 build 同样 1448/1448：`selftest-full.log`）。新增 2 条 screen/input 断言均 PASS（见 §2.3）。
- 注：lead 消息基线 1450；本工作树隔离构建计数实际 1448（+2 后仍 1448，说明构建时树内其它测试数与 lead 不同，不伪造 1450）。样品总数照实记录为 **1448/1448 PASS**。

## 6. 改动文件
- `src\GTBox.Core\Engines\RenpyAdapter.cs`：`ScreenTextLine`/`InputCallLine` 两正则 + `ExtractFromSourceText` runtime pass（约 +36 行）。
- `src\GTBox.Core\Engines\RenpyTranslationOverlay.cs`：`RuntimeEntries`/`Describe`、`PlanForProject` runtime 分支、`AppendRuntimeTexts`（Text/renpy.input 钩子）、`_gtbox_wrap_font` 抽出 + `input_prompt` 样式、Text 显式 font 包装。
- `src\GTBox.App\SelfTest.cs`：TestRenpy 末尾 +2 断言（仅本任务）。
- `tools\compat-renpy-verify\drive-game.ps1`：Wife phase3 继续点击到名称屏并冻结抓中文提示、新增 `-HostExePath`；`host-run-debug.ps1` 新增隔离 Debug 宿主验收脚本（非产品）。`host-run.ps1` 未改；`rpa_extract.py` 未改。
- 未改其它引擎/版本/其它 agent 文件；未 commit/push/Release/签名；未联网/接 Provider/改原件/H 真实数据。

## 7. 证据路径（仓库外根 `E:\Downloads\DeepSeek\gtbox-compat-20261221\vn-custom\fix\`）
- `evidence\body5-verify\{extract-wife2wench,extract2-wife2wench,apply-wife2wench,apply2-wife2wench}.txt`、`selftest-full.log`、`selftest-final.log`
- `evidence\body-wife2wench-driver\{timeline.txt,009-wife-game.png,015..019-wife-game.png,030..032-wife-game.png,*.ocr.txt}`（最终正证）、`body-wife2wench-driver-screen-pre\`（input_prompt 修复前对照）
- `evidence\wife2wench-body5-dbg\{03-observed.png,03-observed.zh.ocr.txt,03-observed.en.ocr.txt,result.json,timeline.txt,gtbox-*.log}`、`wife2wench-body5-dbg-pre\`
- `evidence\body5-wife-dbg-{hostrun,driver}-console.log`、`body5-wife-hostrun-err.log`
- `work\wife-rpa\{disclaimer.rpy,charactercreation.rpy,customscreens.rpy,screens.rpy}`（只读解包；disclaimer1..6 为 images.rpa 内 PNG）；`data\body5-wife2wench\projects\*.json`（带测试译文）；`games\wife2wench`（最终 apply 状态）。
- 源码引用：Wife `renpy\sl2\sldisplayables.py:128`（Text 直接构造，无自动 strings 翻译）、`renpy\common\00library.rpy` `screen input(prompt)` 使用 `style input_prompt is default`、`renpy\common\00accessibility.rpy:90` FontGroup 用法。
