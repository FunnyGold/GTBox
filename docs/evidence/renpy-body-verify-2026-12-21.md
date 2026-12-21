# Ren'Py 正文真机验证记录（BrokenSky / FromWifetoWench，H 1.87.23，2026-12-21 晚）

> 状态：**阶段性未完成（正文中文 OCR 未取到，不宣称 `say_menu_text_filter` 在正文命中）**。按 lead 21:09 指示停止继续测试并落盘。工作副本 `E:\Downloads\DeepSeek\GTBox`（main `21a6055` + 本任务新增 `tools\compat-renpy-verify\` 两文件，未 commit/push；**未修改任何 `Renpy*.cs` 产品代码**）。全部运行使用仓库外隔离副本/数据/独立 APPDATA/TEMP；未联网、未接 Provider、未改原件、未触碰 H 真实数据。H 安装版只读：`H:\Game\Other\GTBox\GTBox.exe`，SHA256 `2DB86187F4CC3D57424085BF259B25479CF22C18DD6200EB610D586FD72FEF4E`，ProductVersion `1.87.23+cab61be83ef17a1e71f3fa336eddb0a3eb4b5a64`。

## 1. 结论摘要（如实）

| 项目 | 本轮实际结果 | 证据 |
|---|---|---|
| 隔离构建测试译文 | **完成**：重置两份干净副本，用 H 自带 `gtbox-cli.exe`(1.87.23) 向新隔离数据重新 extract，并写入唯一标记测试译文；apply rc=0 | `fix\data\body-{brokensky,wife2wench}`、`fix\evidence\body-verify\apply-*.txt` |
| BrokenSky H 1.87.23 注入→NOTICE→主菜单→开始→正文 OCR | **未验（本轮未启动 BrokenSky 真机）**。仅完成新覆盖层/译文准备；上轮 1.87.22 只到标题+NOTICE 页；本轮 H 时间全耗在 Wife 交互链与驱动脚本自身问题 | 无本轮 BrokenSky 截图/OCR；不得沿用旧结论宣称正文 |
| Wife H 1.87.23 注入→标题/主菜单 | **已验证**：H 真实启动 `GTBox.exe` 并 UIA 点「注入运行」，PID 为游戏隔离副本 exe；Ren'Py 换窗后 H 重找 HWND 并重新嵌入；驱动截到主菜单（OCR：`Support Quality Netorase`、`PATREON`、`patreon.com/FromWifeToWench`、`Chapter 9.2`），H 窗口标题实测为 **`【实测】From Wife to Wench`**（`config.name` 经 `translate None strings` 命中，UI 字符串译文确实生效） | `fix\evidence\wife2wench-body-h\{timeline.txt,03-observed.png,03-observed.*.ocr.txt,result.json}`、`fix\evidence\body-wife-hostrun-console.log`、`fix\evidence\body-wife2wench-driver\*` |
| Wife 点击 Start → 游戏内协议/开场 → 正常对白 | **部分完成，未取到中文正文**。真实鼠标点主菜单 Start(屏幕 446,430) 后进入游戏内协议屏（纯英文，非 say 文本）；点 (1) Continue 复选框(960,427) 后进入更多条款页，再进入 **自定义开场演出（屏幕文字/非 say 提取）** 与 **自定义名称输入框**（`Enter the name of the famed Maiden of Jade (who's also your wife): Cassandra`）；驱动发送 Enter 接受默认名后画面变为仅剩快捷菜单（未再出现新对白），继续 Enter/点击后意外弹出 `Are you sure you want to quit?`，最终超时。**整轮 55 次 OCR 中没有任何一次出现 `实测`/`实 测`/`开始游戏` 等测试译文标记**；开场台词显示英文原文。 | `fix\evidence\body-wife2wench-driver\timeline.txt` 及 `001..055-wife-*.png/.ocr.txt` |
| `say_menu_text_filter` 是否在正文命中 | **未证实（没有正向截图证据）**。Wife 实际显示英文的台词（如 `Are you serious?!` / `The Jade Maiden left the adventurer's road?!` / `That is what the ealdorman implied, yes.` / `Enter the name of the famed Maiden of Jade...`）在上轮项目 JSON 中查不到对应原文（`Jade Maiden left`=0、`adventurers road` 仅其它章节 3 条、`who's also your wife`=0、`calling her the Maid`=0），应为 `screen`/自定义演出或运行时拼装的文本，**不是 `say` AST 节点，无法据此判定 filter 失效**；同时没有取到一条正常 `say` 台词来证明它生效。静态核对：Ren'Py 8.4.1 `ast.py:971/1017/1786`、8.3.4 `ast.py:601/646/1596` 调用点仍在；`wife2wench\renpy\config.py:358` 默认 `None`，`renpy\*.py` 无其它后置重置；两游戏松散的 `.rpy` 中无自己的 `say_menu_text_filter` 赋值；overlay `init 999 python` 安装语句在文件第 3 行起、每 5 万条字典编译通过。**仍需正常 say 正文一击验证。** | `fix\games\wife2wench\game\gtbox_translations.rpy`、`renpy\ast.py`、`config.py`、项目 JSON 检索 |
| 异常/崩溃回归 | Wife 多轮 H 注入均**无** `Exception: A translation for "Quit" already exists`、无 `traceback.txt`/`errors.txt`（仅 `log.txt`，停在正常 gl2 renderer/窗口尺寸日志）；H 关闭后 UIA 关闭成功、`gameGoneMs≈3.2-3.5s`、`hostGoneMs` 同、`residualGamePids=[]`、`mainAfter.visible=True/mainFg=True`、主窗回 `GTBox — 游戏翻译工作台` | `fix\evidence\wife2wench-body-h\gtbox-*.log`、`timeline.txt`、`fix\evidence\body-wife-hostrun-console.log` |
| 回归 TheHeroine（extract/apply/H/OCR） | **未执行**（时间用尽）；不得宣称回归通过 | — |
| selftest | **本轮未执行**；当前基线仍为上一轮报告的 1421/1421（含 1.87.23 新增 Ren'Py 断言），本轮没有新增断言、没有新结果 | — |

## 2. 本轮准备与可复现命令

### 2.1 重置副本 + H 版 CLI 重新提取（新隔离数据）
```powershell
$fix='E:\Downloads\DeepSeek\gtbox-compat-20261221\vn-custom\fix'
$cli='H:\Game\Other\GTBox\gtbox-cli.exe'
robocopy 'E:\Downloads\DeepSeek\gtbox-compat-20261221\vn-custom\games\brokensky' "$fix\games\brokensky" /MIR
robocopy 'E:\Downloads\DeepSeek\gtbox-compat-20261221\vn-custom\games\wife2wench' "$fix\games\wife2wench" /MIR
foreach($g in 'brokensky','wife2wench'){ $env:GTBOX_DATA_DIR="$fix\data\body-$g"; & $cli --cli extract --game "$fix\games\$g" }
```
- BrokenSky：`rc=0`，**21234** 条（对白/选项 21113 + UI 121；合并重复 83）。
- FromWifetoWench：`rc=0`，**74147** 条（message 72971 / choice 1079 / ui 97；归档 339 个 .rpy，合并重复 31）。

### 2.2 测试译文填充（无真实 Provider）
将项目 JSON `Segments[].Translated` 改写：非 UI 全部 `【实测】`+原文（保留原标签/插值/转义）；UI 也前缀 `【实测】`，`Start` 改为 `【实测】开始游戏`；另把少量预期先出现的台词改成纯中文短句（BrokenSky：NOTICE 标题、第 2 句说明、W 的第一句开发寄语、Lilly 首句、年龄确认 Yes 选项；Wife：`Two disheveled men...` 等 5 句与 `A lively conversation betwixt three adventurers...`）。BrokenSky 命中 5 条特殊词条，Wife 命中 6 条。

### 2.3 apply
```powershell
foreach($g in 'brokensky','wife2wench'){ $env:GTBOX_DATA_DIR="$fix\data\body-$g"; & $cli --cli apply --game "$fix\games\$g" --no-backup }
```
| 项 | BrokenSky | FromWifetoWench |
|---|---|---|
| apply rc / 用时 | 0 / 2.99s | 0 / 6.16s |
| overlay 字节 | 3,082,366 | 8,351,428 |
| `【实测】` 计数 | 15330 | 61950 |
| 对白/选项写入 | 15217 | 61864 |
| 界面字符串写入 | 113 | 86 |
| 跳过游戏自带 tl | 8 | 11 |
| 归档来源/生效 | 归档 121（对白 0） | 归档 74147（对白 74050），实际生效 61950 |
| 特殊纯中文条目 | 已包含 | 已包含 |
| 写入后 `.rpyc` | 无（等待游戏编译） | 无 |
日志：`fix\evidence\body-verify\apply-brokensky.txt`、`apply-wife2wench.txt`。

## 3. H 真实注入 Wife 关键时间线（最后一次 21:00-21:05，证据最完整）
驱动：`tools\compat-renpy-verify\drive-game.ps1 -Key wife2wench`；宿主验收：`tools\compat-renpy-verify\host-run.ps1 -Key wife2wench -WaitSec 165 -ObserveAfterHostSec 138`（自 `run-host-test.ps1` 复制，仅改隔离目录名为 `*-body-h`）。证据目录 `fix\evidence\wife2wench-body-h\`、`fix\evidence\body-wife2wench-driver\`。
- `21:00:44` 驱动首帧：H 宿主 rect=320,110,1280,860，游戏嵌入客户区 1264x711（328,195）；OCR 空/`GT` 为加载小窗过渡。
- `21:01:03` #8：**主菜单** OCR `Support Quality Netorase At: PATREON patreon.com/FromWifeToWench ... Chapter 9.2`；H/窗口 title `【实测】From Wife to Wench`。
- `21:01:04` 真实鼠标 `CLICK rel=(0.093,0.331) screen=(446,430)`（Start 按钮）。
- `21:01:08` #9-#11：**协议屏** OCR `By clicking Continue, you agree to the following: ... You're at least 18 years old ... (1) Continue ... (2) I don't agree ...`，英文、无 `【实测】`。`21:01:08.982` 点 `(960,427)` 对应 `(1) Continue`。
- `21:01:22` #12：条款文字 `All characters in this game have 18 years of age or more ... Absolutely zero AI was used ...`，仍无译文；随后 Enter/点击推进。
- `21:01:28`–`21:01:45` #14-#19：**自定义开场演出文字（英文原文，无 `【实测】`）**：`Are you serious?! The Jade Maiden left the adventurer's road?!`、`To settle down as some... alewench?!`、`That is what the ealdorman implied, yes.`、`I can't believe it! The Maid, serving drinks to some nobodies in some nowhere inn!`、`That's not how a legend leaves the road!`、`Would you stop calling her the Maid, Danton? You know her name is...`。这些原文在提取项目 JSON 中检索不到（见 §1），不是被跳过翻译的 say 字符串。
- `21:01:49`–`21:05` #20-#54：名称输入屏 `Enter the name of the famed Maiden of Jade (who's also your wife): Cassandra`；后经 Enter 接受默认名，出现多屏仅剩快捷菜单的空白/过场画面，最终意外出现 `Are you sure you want to quit? Yes No`，随后 OCR 为空；超时结束。**55 帧 OCR 均无 `实测` 标记**。游戏 `log.txt` 无 Python traceback；H `gtbox-final.log` 无 `Quit already exists`。`result.json` 关闭阶段 `gameGoneMs≈3.4s`、`residualGamePids=[]`、主窗前台恢复。

> 驱动脚本自身调试记录（不影响产品，仅说明耗时原因）：WinPS 5.1 需 UTF-8 BOM；`WinProbe.TopWindows()` 遍历桌面窗口在本机被其它窗口拖慢约 30s/次、`WinProbe.Capture` 的 ActivateWindow/topmost 在 Ren'Py 换窗瞬间阻塞；最终改为按 GTBox PID 用 `EnumWindows` 过滤 + `SetForegroundWindow` + 直接屏幕拷贝，单帧约 2.5s。绿色 H 关闭同时会关闭隔离游戏，导致早期几次点击恰好落在关闭窗口，已剔除不作为结论。

## 4. 修改文件
- 新增 `tools\compat-renpy-verify\host-run.ps1`（复制自 `tools\compat-renpy-newgames\run-host-test.ps1`，仅改隔离目录 `data/home/evidence\<key>-body-h`、verifier 名与注释）。
- 新增 `tools\compat-renpy-verify\drive-game.ps1`（隔离 H 正文驱动：按 PID 找 GTBox 宿主、截宿主+裁游戏区域、中英 OCR、真实鼠标/Enter、Wife 主菜单 Start/协议 Continue/名称框分支、BrokenSky 对话点击+年龄确认+主菜单 Start 悬停扫描；BrokenSky 分支本轮未在真机执行验证）。
- 新增本报告。
- **未改** `src\GTBox.Core\Engines\Renpy*.cs`、`Translation\Renpy*.cs`、`SelfTest.cs`、`Runtime\*`、`host-run-test` 原工具或任何其它引擎文件；未 commit/push/Release/签名。

## 5. 未完成项与建议（给 1.87.24 / 下一轮）
1. **Wife 正常 say 对白仍未被 OCR 验证**：需从已接受名称后的流程继续：空白过场多为淡入/自动演出，勿猛点；出现 `Are you sure you want to quit?` 时应点 `No`（或发送 Escape 取消而非 Enter 默认 Yes），继续到带角色名的标准 say 框；届时检查 `【实测】` 是否出现在对话框与选项上。若正常 say 仍英文，下一步优先：在隔离 overlay 的 `_gtbox_say_filter` 里临时记录调用参数（仅测试副本）或在 `init 999` 追加写日志，确认 filter 被安装/被调用；再比对运行时 `what` 与字典键（重点：`.rpa` 内 `.rpyc` 原串是否含 `\r`/前后空白/弯引号/`{#...}` 差异；检查游戏是否有 `init 1000+`/late 赋值覆盖 filter）。注意本次 overlay 字典含大量从 layeredimage/screen 误入的 `face xd 4` 等键（归档 `.rpyc` 字符串解析把图片属性名也当文本），不影响查表正确性但增大脚本，可另开清理。
2. **提取覆盖缺口（P1 建议另立）**：Wife 开场协议/自定义演出/名称输入屏的文本不在提取项目，故即使 `say_menu_text_filter` 正常，这些画面仍为英文；如需翻译此类屏幕文本，需要提取 `screen` 内 `text`/图片按钮文案或专门规则，而非本任务 say filter。BrokenSky 的 UI 也大量为 imagebutton。
3. **BrokenSky 真机**：本轮零真机证据。下一轮运行 `powershell -File tools\compat-renpy-verify\host-run.ps1 -Key brokensky -WaitSec 150 -ObserveAfterHostSec 120` + 并行 `drive-game.ps1 -Key brokensky -TimeoutSec 145 -ObserveUntilSec 112`（两者并行时勿用后台工具延迟启动，建议同一命令 `Start-Process host-run` 后立即前台跑驱动）；先用 NOTICE 中文 OCR 验证 say filter，再点过 NOTICE/Lilly 对话/年龄菜单 Yes/片头 AVI，到主菜单后用悬停扫描定位 imagebutton Start。
4. **TheHeroine 回归 + selftest 1421**：本轮未跑，下一轮合并前必须补跑并在仓库根以隔离 `GTBOX_DATA_DIR`、独立 APPDATA/TEMP 执行，记录实际总数。不要将本报告解读为全绿。

## 6. 证据索引（均在仓库外隔离根）
`E:\Downloads\DeepSeek\gtbox-compat-20261221\vn-custom\fix\`
- `evidence\body-verify\apply-{brokensky,wife2wench}.txt`
- `data\body-{brokensky,wife2wench}\projects\*.json`（含全量测试译文的项目）
- `games\{brokensky,wife2wench}\game\gtbox_translations.rpy`（本轮 apply 生成，BrokenSky 未启动过、Wife 由游戏启动时编译出 `.rpyc`）
- `evidence\body-wife2wench-driver\timeline.txt`（最后完整 55 帧中英 OCR 日志）与 `NNN-wife-{host,game}.png`、`NNN-wife-game.{zh,en}.ocr.txt`
- `evidence\wife2wench-body-h\{result.json,timeline.txt,03-observed.png,03-observed.*.ocr.txt,gtbox-*.log}`（最后完整 H 一轮）
- `evidence\body-wife-hostrun-console.log`、`body-wife-driver-console.log`、`body-wife2wench-driver\timeline.txt`
- 旧轮（1.87.22）证据仍在 `evidence\brokensky-h18722\`、`evidence\probe-*\`，未改动；旧报告 `docs\evidence\renpy-newgames-fix-2026-12-21.md` 的 1.87.22 结论不外推到 1.87.23 正文。
