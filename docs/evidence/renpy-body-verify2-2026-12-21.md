# Ren'Py 正文中文真机正证与修复（Wife，H 1.87.24，2026-12-21 晚第二轮）

> 状态：**Wife 正常 say 对白中文已在真实 H 1.87.24 注入运行中通过截图 OCR 正证；两个根因已在产品作用域修复**。BrokenSky 本轮完成同一修复的提取/apply/字体复制但未再跑 H 真机（未验）；TheHeroine 回归未跑；selftest 见 §5。全部测试在仓库外隔离副本/独立 data/home/APPDATA/TEMP；未联网、未接真实 Provider、未改原件、未触碰 H 真实数据、未 commit/push/Release/签名。

## 1. 结论摘要

| 项目 | 结果与证据 |
|---|---|
| 根因 A：动态说话人对白漏提 | 上轮显示英文的 `You're serious?! The Jade Maiden left...` 等**确实是 say 语句**，但 `who` 是带颜色标签的字符串字面量：`"{color=#BC544B}Voice of a Cocksure Warrior{/color}" "You're serious?!..."`。旧 `RenpyAdapter.SayLine` 只认标识符 `who`，整个 `charactercreation.rpy` 动态声部对白漏提。已用 `rpa_extract.py` 只读解出 `scripts.rpa`（678 文件=339 rpy+339 rpyc）到 `fix\work\wife-rpa` 并读 `charactercreation.rpy`/`disclaimer.rpy` 定位。 |
| 修复 A | `src\GTBox.Core\Engines\RenpyAdapter.cs`：`SayLine` 的 who 支持 `"..."`（含 `\\.` 转义），`Speaker` 回退取 `whoq`。重新 extract：Wife **74967**（旧 74147，**+820** message，共 73791 message/1079 choice/97 ui）；BrokenSky **21585**（旧 21234，**+351**，共 20709 message/755 choice/121 ui）；新增项无颜色/资源扩展名噪声（suspiciousExtOrColor=0），`You're serious?!` 等已在项目中（`charactercreation.rpy L10-15`）。 |
| 根因 B：中文显示成方框（□□□□） | filter 已命中并返回中文，但两游戏游戏字体不含 CJK：Wife `gentium-book-basic.regular.ttf`/`philosopher.ttf`/`blackchancery.regular.ttf`，BrokenSky `DejaVuSans.ttf`/`GlitchGoblin-2O87v.ttf`。修复前实机 OCR：纯中文译文行只显示 `囗 囗 囗 囗 囗…`；前缀式测试译文行显示 `囗 囗 囗 囗 Lady cassandrats legend always carried…`（4 个方框=【实测】+英文原文），并非 filter 未生效。 |
| 修复 B | `src\GTBox.Core\Engines\RenpyTranslationOverlay.cs`：apply 成功后 `EnsureCjkFont` 从本机 `C:\Windows\Fonts` 优先复制 `simhei.ttf`（单文件 TTF，其次 Deng.ttf/msyh.ttc/simsun.ttc/NotoSansCJK/…）为隔离游戏 `game\gtbox_cjk_font.ttf`；覆盖层 `init 999 python` 在安装 filter 后用 Ren'Py `FontGroup` 对 `default/say_dialogue/say_label/say_thought/namebox/namebox_label/input/button_text/choice_button_text/choice_label/nvl_dialogue/notify_text/menu_text` 的现有字体加 CJK 回退：`0x2E80-0x9FFF`、`0xF900-0xFAFF`、`0xFF00-0xFFEF` 用中文字体，其余字符保持游戏原字体；找不到字体则跳过不报错；`Remove` 同步删除复制的 `gtbox_cjk_font.ttf`。仅本地复制使用，不随安装包分发字体。 |
| 运行时 filter 命中（隔离探针） | 仅在隔离副本加 `game\zz_gtbox_filter_probe.rpy`（`init 1000 python:` 包装当前 filter，把每次调用写 `fix\evidence\body2-filter-probe-wife.log`；不是产品/不随仓库发布）。最终轮日志 240 行：**CHANGED=True 239、CHANGED=False 1（原文 `'...'` 纯标点）、ERROR 0**；`INSTALL prev=<function _gtbox_say_filter> prev_name='_gtbox_say_filter' prev_module='store'` 证明我们的 overlay 已安装且未被后续覆盖。例：`IN="You're serious?! The Jade Maiden left the adventurer's road?!" OUT='【实测】你认真的吗？！翡翠少女居然离开了冒险者之路？！'`、`IN="That is what the ealdorman implied, yes." OUT='【实测】没错，那位乡绅就是这么暗示的。'`、`IN="Yep." OUT='【实测】没错。'`。 |
| **正常 say 中文 OCR 正证（Wife H 1.87.24）** | 修复后 H 真实注入+H真实鼠标流程到角色创建正常 say，截图 OCR（驱动帧 `fix\evidence\body-wife2wench-driver\007..017-*.png`，H observed `fix\evidence\wife2wench-body-h\03-observed.png`）：#7 旁白say `〖实测〗三名冒险者穿过茂密的森林时，隐约可以听到他们热烈的交谈声．`；**#9 带角色名say框** `OICC O OC SUI'C QI'I'IOI' 〖实测〗你认真的吗．！翡翠少女居然离开了冒险者之路？！`（角色名艺术字体OCR乱码，台词清晰）；#10 `〖实测〗隐退去当什么……酒馆女招待？！`；#11及最终宿主 observed 截图 `〖实测〗没错，那位乡绅就是这么暗示的。`（`03-observed.zh.ocr.txt` BOX y=664 等）。修复前同流程为方框+英文，修复后中文可读、无方框。 |
| BrokenSky | 已重新 extract **21585**、填带标记测试译文并 apply 成功（对白/选项 **15498**、UI **113**，overlay 3,135,038 字节，含 `gtbox_cjk_font.ttf` 9,753,388 字节），产品同路径修复覆盖；**本轮未跑 BrokenSky H 真机/未取 OCR**，不得宣称其画面已中文。 |
| 稳定性 | Wife H 多轮无 `Quit already exists`/无 `traceback.txt`/`errors.txt`；最终轮 driver rc=0、host-run 正常关闭、H 主窗回工作台；探针 0 ERROR。 |

## 2. 交互流程/驱动修正（tools\compat-renpy-verify\）
- 新增 `rpa_extract.py`：用游戏自带 `lib\py3-windows-x86_64\python.exe` 只读解析 RPA-3.0 索引（`(offset^key, dlen^key, prefix)` 列表），解出 Wife `scripts.rpa` 678 文件（仅取证，不执行归档代码）。
- `drive-game.ps1`：不再盲按 Enter 推进对白（Enter 会激活快捷菜单导致 Quit 确认）；改为遇 `Enter the name.../Enter your name` 时用 `EnumChildWindows` 找 SDL 子窗后 `PostMessage WM_KEYDOWN/WM_CHAR/WM_KEYUP`(Enter) 接受默认名；遇 `Yep./Sure is./没错。/正是。` 角色确认菜单用鼠标点第一项；遇 `Are you sure you want to quit` 发 Escape；其余 say/pause 用鼠标点左上空白区 `(0.25,0.35)`。成功命中后继续点击 10 秒以捕获带角色名的后续 say 帧，再冻结供 H observed 截图。
- 旧证据保留：`body2-filter-probe-wife-run1.log`（run1：293 CHANGED=True/0 unchanged）、`run2.log`（修复字体前：542行/521 CHANGED=True/20 False(纯标点)/0 error；实机显示方框+英文）、当前 `body2-filter-probe-wife.log`（run3 字体回退后：240行/239 True/0 error）；`body-wife2wench-driver-run1/`、`-run2/` 为前两轮驱动帧，当前 `body-wife2wench-driver/` 为最终正证帧。
- `host-run.ps1` 未改（仍为 H1.87.24 隔离验收脚本，隔离目录 `*-body-h`）。

## 3. 复现（隔离）
```powershell
$fix='E:\Downloads\DeepSeek\gtbox-compat-20261221\vn-custom\fix'
$cli="$fix\artifacts2\bin\GTBox.Cli\debug\gtbox-cli.exe"   # 本地隔离构建，未写共用 bin/obj
# 已重置副本→新extract→填译文→apply 的产物：fix\games\{wife2wench,brokensky}、fix\data\body2-*
# 证据根 fix\evidence\body2-verify\extract-*.txt / apply-*.txt / apply2-*.txt
# Wife H：
Start-Process powershell '-NoProfile -ExecutionPolicy Bypass -File E:\Downloads\DeepSeek\GTBox\tools\compat-renpy-verify\host-run.ps1 -Key wife2wench -WaitSec 165 -ObserveAfterHostSec 135'
powershell -NoProfile -ExecutionPolicy Bypass -File E:\Downloads\DeepSeek\GTBox\tools\compat-renpy-verify\drive-game.ps1 -Key wife2wench -TimeoutSec 158 -ObserveUntilSec 122
```
- 测试译文：非 UI `【实测】`+原文；UI 前缀 `【实测】`（Start→`【实测】开始游戏`）；Wife 另把 `charactercreation.rpy` 的开场/命名确认 20 余句译为纯中文带 `【实测】`（保留 `{color=…}`/`[fname]`/`{i}` 标签），见 `fix\data\body2-wife2wench\projects\*.json`。BrokenSky 8 条纯中文（NOTICE 标题/提示、W 首句、Lilly 首句/声明、年龄确认等）。

## 4. 本轮产品改动（仅作用域内两文件，未 commit）
- `src\GTBox.Core\Engines\RenpyAdapter.cs`：`SayLine` 正则增加 `"(?<whoq>...)"` 分支；`Speaker` 取 `who` 否则 `whoq`。
- `src\GTBox.Core\Engines\RenpyTranslationOverlay.cs`：常量 `CjkFontName`；`EnsureCjkFont(gameDir)`；`WritePlan`/`Write` 成功后调用并更新提示/卸载文案；`AppendSayFilter` 末尾追加 FontGroup 回退脚本；`Remove` 一并删除 `gtbox_cjk_font.ttf`。
- 新增 `tools\compat-renpy-verify\rpa_extract.py`，更新 `drive-game.ps1`；新增本报告。
- 未改 Snap/其它引擎/版本文件/`SelfTest.cs`；其它 agent 并行改动（UnityAdapter/XUnity/Godot/Electron 等）与本次无关，未触碰。

## 5. selftest 实际结果（如实）
- 隔离构建：`dotnet build src\GTBox.Cli\...` 与 `src\GTBox.App\...`（`-p:ArtifactsPath=$fix\artifacts2 --disable-build-servers`）均 **0 错误**（CLI 曾因其它 agent 并发编辑 `UnityAdapter.cs` 缺符号失败一次，其落定后重编成功）。
- 运行 `fix\artifacts2\bin\GTBox.App\debug\GTBox.exe --selftest`（`GTBOX_DATA_DIR=fix\data\body2-selftest`，cwd 仓库根）：**自测异常提前终止：`通过 240 / 243 失败 3`**（日志 `fix\data\body2-selftest\logs\selftest-20261221-230822.log`、`fix\artifacts2\bin\GTBox.App\debug\selftest.log`）。失败/异常为 `DemoMv 试翻预览`、`DemoMv 采用同事件译文`、`TestPatchPreview` IndexOutOfRange——因该隔离产物目录不在仓库内、DemoMv fixtures 相对路径找不到（与上轮报告 §5 同类环境问题），**不是 1430/1430 基线复现，不能宣称全绿**。
- 日志中 **全部 13 条 Ren'Py 断言 PASS**：引擎识别、提取5条、不误抓define、不改原rpy、生成 say_menu_text_filter、菜单成对、还原后删除覆盖层且**同时删除 gtbox_cjk_font.ttf**、新过滤4条、新回写、新覆盖层 say=2 strings=2、旧项目防污染 invalid=2、自带tl去重 existing=2、归档对白 say=2。新增动态who/字体回退尚无专门selftest断言（未改 SelfTest.cs，未新增基线数；建议 lead 合并后在仓库根/正确fixtures下重跑完整1430并考虑补2条断言）。
- **TheHeroine 回归本轮未跑**（时间用于拿 Wife 正证与修复）；不得宣称回归通过。

## 6. 未验/后续
1. BrokenSky H1.87.24：需按上轮准备（已 extract/apply/带字体）真实注入，点 NOTICE 到最后；其 splash 首句为 say，读取 `gtbox_cjk_font.ttf` 后应为中文；主菜单为 imagebutton，需 OCR/悬停定位或在其后正常 say 框取证。
2. 字体回退只覆盖常用 13 个 style；若游戏自定义 screen 使用其他 style 名或直接用 `Text(..., font=...)`，需扩展 style 列表。TTC/OTF 选项目前只在本机备选，本机命中 simhei.ttf 已验证；无中文字体的机器会跳过并回退为方框（后续可随 GTBox 分发开源中文字体）。
3. `rpa_extract.py` 仅取证工具，不进入运行时；探针 `zz_gtbox_filter_probe.rpy` 只在仓库外隔离副本。
4. TheHeroine extract/apply/H 回归、仓库根完整 selftest 1430、BrokenSky H 正证留给下一轮/lead 合并后复验。

## 7. 关键证据文件（仓库外 `E:\Downloads\DeepSeek\gtbox-compat-20261221\vn-custom\fix\`）
- `evidence\body2-verify\extract-{wife2wench,brokensky}.txt`、`apply-*.txt`、`apply2-*.txt`
- `evidence\body2-filter-probe-wife.log`（run3 最终 239 CHANGED/0 error）、`-run1.log`、`-run2.log`
- `evidence\body-wife2wench-driver\timeline.txt` + `007-wife-game.png`/`.zh.ocr.txt`…`017-*`（最终正证帧；#9/#10/#11中文角色say）、`run1/`、`run2/`
- `evidence\wife2wench-body-h\{03-observed.png,03-observed.zh.ocr.txt,03-observed.en.ocr.txt,result.json,timeline.txt,gtbox-*.log}`（最终 H observed：`〖实测〗没错，那位乡绅就是这么暗示的。`）
- `evidence\body2-selftest-console.txt`、`data\body2-selftest\logs\selftest-20261221-230822.log`、`artifacts2\bin\GTBox.App\debug\selftest.log`
- `work\wife-rpa\charactercreation.rpy`（第10-15行动态who say、第21行renpy.input、第23-32行命名确认）、`disclaimer.rpy`（show image+pause+menu）
- `data\body2-{wife2wench,brokensky}\projects\*.json`（带 `【实测】` 全量测试译文）
