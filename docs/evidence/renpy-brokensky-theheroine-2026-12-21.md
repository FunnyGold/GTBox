# Ren'Py 收尾验证（1.87.25）：BrokenSky 真机正文中文正证 / TheHeroine 回归 / 卸载字体 / selftest

> 状态：**BrokenSky H 1.87.25 真实注入到主菜单→Start→带角色名正常 say 对白中文 OCR 正证；TheHeroine H 1.87.25 回归标题/菜单/正文/快捷栏/属性栏带【实测】正常中文；卸载删除 overlay+.rpyc+字体，原游戏文件哈希不变；最新 HEAD 隔离构建 selftest 1439/1439 全通过（详见 §5 与 lead 所说 1440 的差异）。** 本轮未改任何 `Renpy*.cs` 产品代码（1.87.25 已含上轮修复）；只改 `tools\compat-renpy-verify\` 两脚本并新增本报告。全部测试用仓库外隔离副本/独立 data/home/APPDATA/TEMP；未联网/未接 Provider/未改原件/H 真实数据/未 commit/push/Release/签名。

## 1. H 1.87.25 环境
- `H:\Game\Other\GTBox\GTBox.exe` SHA256 `DC69DC304951AB1E45E49994D7C980687570F0E46E7D875B3C82E4E3336DEEF0`，ProductVersion `1.87.25+3fd6718958a42558900e394ea0557c55c2180599`；验收 `result.json` 中 `runtimeProcess.sha256` 与之一致、`runtimeProcess.path=H:\Game\Other\GTBox\GTBox.exe`。
- H 自带 `gtbox-cli.exe` 1.87.25（75,814,825 字节）用于全部 extract/apply/renpyoverlay --remove。

## 2. BrokenSky：干净副本 → 提取/填充/apply → H 真机正文中文正证
### 2.1 准备
- 从 `vn-custom\games\brokensky` 以 robocopy /MIR 重置 `fix\games\brokensky`（gtbox 文件=0）→ 新隔离数据 `fix\data\body3-brokensky`。
- H1.87.25 CLI extract rc=0：**21585 条**（message=20709、choice=755、ui=121；含上轮新增引号 who 对白）；日志 `fix\evidence\body3-verify\extract-brokensky.txt`。
- 测试译文：非 UI 全量 `【实测】`+原文；UI 前缀 `【实测】`（Start→`【实测】开始游戏`）；另 10 条纯中文带 `【实测】`（NOTICE 标题 `{size=*2}*重要提示*{/size}{fast}`、浏览器/Live2D 说明、下载渠道说明、W 第一句开发者寄语、早期版本说明、Lilly 首句、虚构声明、癖好说明、No thanks、最后一件提醒），保留原 `{size}/{i}/{a}` 标签与参数。
- apply rc=0：对白/选项 **15498** 运行时字典 + 界面字符串 **113**；跳过游戏自带 tl 8 条；写 `game\gtbox_translations.rpy` **3,135,050 字节**（`【实测】` 计数 15611、含 `FontGroup()` 回退、含特殊句 `重要提示`）+ 复制 `game\gtbox_cjk_font.ttf` **9,753,388 字节**（simhei.ttf）。日志 `body3-verify\apply-brokensky.txt`。
### 2.2 H 真实注入与 OCR 证据（最终轮，证据目录 `fix\evidence\body-brokensky-driver\`、`fix\evidence\brokensky-body-h\`）
> 说明：本机有其他代理并发运行 H GUI（Bastion 等）。最终轮前 3 帧（00:03:58 左右）驱动直接屏幕拷贝偶发抓到前台 Bastion 的成人提示窗口并发生误点，不计入证据；从 `bs#4` 起全部截图/OCR 与 H observed 均为 BrokenSky H 宿主内容；`body-brokensky-driver-run1\` 保留第一轮（23:58–00:01，仅到主菜单）的驱动帧。并发只影响取证时序，不影响下方真实 H 画面。

| 阶段 | 证据帧 | OCR（zh，节选；空格为 OCR 分字） |
|---|---|---|
| NOTICE 页 | `004-bs-game.png` | `实 测 〗 * 重 要 提 示 *`（即译文 `【实测】*重要提示*`） |
| NOTICE 正文 1 | `005-bs-game.png` | `（ 实 测 〗 如 果 你 正 尝 试 在 浏 览 器 里 游 玩 本 作 ， 请 注 意 本 作 现 已 使 用 Live2D 立 绘 ， 在 浏 览 器 中 游 玩 会 导 致 错 误 。` |
| NOTICE 正文 2 | `006-bs-game.png` | `（ 实 测 〗 虽 然 游 戏 并 非 无 法 游 玩 ， 但 我 建 议 你 直 接 从 我 的 发 布 渠 道 免 费 下 载 并 安 装 游 戏 。` |
| Splash Lilly 首句 | `007-bs-game.png` | `（ 实 测 〗 你 好 ！ 我 叫 莉 莉 ， 是 你 即 将 游 玩 的 这 款 游 戏 的 主 要 角 色 之 一 。 不 过 在 开 始 之 前 ， 有 几 件 事 我 们 需 要 先 说 明 一 下 。` |
| Splash 虚构声明 | `008-bs-game.png` | `（ 实 测 〗 本 游 戏 中 的 一 切 事 件 、 人 物 与 地 点 均 为 虚 构 ， 请 勿 与 现 实 对 应 ； 如 有 雷 同 纯 属 巧 合 。` |
| 中文前缀+英文长句（回退字体正常） | `009/010/011/012-bs-game.png` | `（实测〗In addition, a...` / `实测〗But, we will be depicting events...` / `实测〗In addition to the adult content...` / `实测〗A few examples...`（中文前缀不是方框，英文原文可读） |
| 年龄确认问题 | `013-bs-game.png` | `（ 实 测 〗 With all that said, are you at least 18 years old ...`；驱动按归一化 OCR 判定并真实点击 `(0.24,0.35)` 选第一项（00:04:41.227, screen 631,444） |
| 确认后 Lilly 提醒 | `014-bs-game.png` | `实测〗One final reminder before I set you free!`（前缀已译，非方框） |
| 主菜单 | `018-bs-game.png`、`brokensky-body-h-run1\03-observed.png` | OCR `ROKEN SKY`/`Quit`（主菜单 logo/文字，实际宿主 observed）；驱动判定 titleOnly → 在 start_main 提示区做鼠标悬停扫描 |
| 真实点击 Start | 驱动日志 00:05:19.179–00:05:19.181 | `HOVER hit rel=(0.29,0.47) screen=(695,529) diff=74.53` → `HOVER 选中最强点 screen=(695,529)` → Click |
| **Start 后第一句正常带角色名 say** | `019-bs-after-start-game.png`、`020-bs-game.png` | `Wistala 〖 实 测 〗 你 好 ！ 我 是 Wistala ， 本 作 的 游 戏 开 发 者 ， 也 是 《 破 碎 天 空 》 中 的 角 色 之 一 。 正 式 开 始 之 前 ， 我 想 先 交 代 几 件 事 ！`（OCR 把第二个 Wistala 读成 Wis 怡，非方框） |
| **Start 后第二句正常带角色名 say** | `021-bs-game.png` | `Wistala 〖 实 测 〗 这 是 游 戏 的 早 期 版 本 ， 许 多 功 能 尚 未 完 成 ， 还 可 能 有 语 法 错 误 和 程 序 缺 陷 。 就 像 刚 才 那 处 错 误 一 样 ！` |
| 后续正常 say（前缀+英文，证明字体回退无方框） | `022-bs-game.png` … `036-bs-game.png`、`brokensky-body-h\03-observed.png/.zh.ocr.txt` | `Wistala 〖实 测〗 All of the current music...`、`Wistala 〖实 测〗 You should take the time now to open the preferences menu...`；**H 宿主最终 observed** OCR：`Br0kenSky Wistala ... 〖 实 测 〗 My personal recommendation is to leave them turned on as almost all content is avoidable ...`（`03-observed.png` 为宿主实拍） |

- 驱动成功时刻：00:05:23.329 记录 `悬停点击 Start 成功，出现正常say中文/实测 OCR：Wistala 〖实测〗你好！我是Wistala...`；随后继续真实点击 12 秒采集 #20+#21+#22… 后冻结在 #36 供宿主 observed。
- H 关闭结果（`brokensky-body-h\result.json`）：`gameGoneMs=3236`、`residualGameProcesses=0`；`returnedToMain=False` 仅因前台被并发 `Bastion` 占用（`mainAfter.visible=True`，`fg='Bastion'`），不是 GTBox 残留；`finally` 只清理本次 H PID。无 `traceback.txt/errors.txt`（由 host-run 若存在会复制；未见）。
- 结论：BrokenSky **NOTICE→主菜单→真实点击 Start→正常带角色名 say 中文 OCR** 全链路正证，中文可读无方框、filter 生效。

## 3. TheHeroine：旧中文游戏回归（新 overlay + CJK FontGroup 不破坏原表现）
### 3.1 副本与提取/apply
- **发现**：`vn-custom\games\heroine\game\archive.rpa` 尾部被清零（SHA256 `EEAAB36C…DAB7D2`，头仍 RPA-3.0），H1.87.25 extract 报 `archive.rpa: The archive entry was compressed using an unsupported compression method`、0 条（`body3-verify\extract-heroine.txt` 初版）。**未改该副本以绕过**；改从原件 `E:\Other\Game\F95Zon\未玩\TheHeroine-0.1.6.5-pc` 只读 robocopy /MIR 重新复制干净副本到 `fix\games\heroine`，并删除副本 `game\saves`（自带旧存档）后复测成功。原件全只读，哈希见 §4。
- 干净副本 extract rc=0：**1261 条**（message=1135、ui=126；归档内 11 个 `.rpyc` 扫出 1137 段 + 124 界面 = 1261；来源 `rpyc|archive.rpa|*.rpyc`）；日志 `body3-verify\extract-heroine.txt`。
- 该游戏原文即简体中文（如开场 `雨点落在青石街面上，发出了清脆悦耳的声响。`、UI `开始游戏/读取游戏/画廊/设置/关于/帮助/退出`）。测试译文：全部条目 `【实测】`+原文（不替换原中文，仅加唯一标记验证 overlay 是否实际生效）；UI 也前缀。
- apply rc=0：对白/选项 **1135** + 界面字符串 **112**（跳过游戏自带 tl 14 条；归档来源 1261 条对白选项来源 0 因皆 rpyc 项计入生效）；写 `gtbox_translations.rpy` 193,068 字节（`【实测】` 计数 1247、含 `_gtbox_say_filter` 与 `FontGroup()`）+ `gtbox_cjk_font.ttf` 9,753,388 字节。日志 `body3-verify\apply-heroine.txt`。
### 3.2 H 1.87.25 真机 OCR（`fix\evidence\body-heroine-driver\`、`fix\evidence\heroine-body-h\`）
- H 真实注入 runtime exe=H GTBox 1.87.25（SHA 同 §1），`host='GTBox · TheHeroine'`；首次观测 #1-#5 为加载过渡；#6（00:39:44）**标题/主菜单** OCR：
  `（实氵贝 开始游戏 （实氵贝 读取游戏 （实氵贝 画廊 （实氵贝 设置 （实氵贝 关于 （实氵贝 帮助 退出 SUBSCRIBESTAR ... itch.io ... Discord The Heroine's Vendetta`（OCR 把“实测”拆成“实氵贝”，仍可辨为带前缀；`006-heroine-game.png`）。原游戏中文菜单仍完整，无乱码/方框。
- 真实鼠标点击 OCR 定位的「开始游戏」按钮（日志 `CLICK box center screen=(464,432) text='（实氵贝开始游戏' box=(57,227,158,20)`）→ 进入正文。
- #7（00:39:48）正文首屏 OCR：`（实〗苏二 智慧:0 口才:0 魅力:0 盗才:0 专精 无 GT 整理行 ... （实测〗雨点落在青石街面上，发出了清脆悦耳的声响 〔实〕回退 ... 保存 快存 快读 ...`（属性栏/对话正文/快捷栏均带实测前缀；`007-heroine-game.png`）；#8-#18 继续真实推进。
- **H 宿主最终 observed**（`heroine-body-h\03-observed.png`、`03-observed.zh.ocr.txt`）：`（实测〗岁月荏苒，流年在指尖匆匆滑落。` + 快捷栏 `〔实到〕回退 〔〕保存 〔〕快存` + 属性栏 `（实〗苏二 智慧：0 口才：0 魅力：0 盗才：0 专精 无`。证明旧游戏原有中文表现未被新 CJK FontGroup/filter 破坏：无缺字方框、无乱码，原 SourceHanSansLite 文本照常显示，新增标记生效。
- 无 `traceback.txt`/`errors.txt`；`log.txt` 正常到 `Initializing gl2 renderer`/`Resize event`；关闭 `residualGameProcesses=0`、`mainAfter.visible=True`（`mainFg=False` 同样因并发 Bastion 占前台）。

## 4. 卸载与原件哈希
- 命令：`gtbox-cli.exe --cli renpyoverlay --game <隔离副本> --remove`（GTBOX_DATA_DIR=该游戏隔离数据）。
- **BrokenSky**：remove rc=0，输出 `✓ 已删除 gtbox_translations.rpy、gtbox_translations.rpyc、gtbox_cjk_font.ttf`；删除前 3 个 gtbox 文件均在（3,135,050 / 1,403,598 / 9,753,388 字节），删除后 gtbox 文件数 **0**。原始 29 个 `.rpy`（不含 gtbox*/probe）SHA256 与干净源逐个一致 **29/29 True**（apply 后与 remove 后均 True）；证据 `body3-verify\brokensky-rpy-after-apply.sha256`、`remove-brokensky.txt`。
- **TheHeroine**：remove rc=0，同样删除 `gtbox_translations.rpy`、`.rpyc`、`gtbox_cjk_font.ttf`，删除后 gtbox 数 **0**。原件关键哈希前后完全一致（`heroine-before.sha256` / `after-apply.sha256` / `after-remove.sha256`；Compare-Object 无差异）：
  - `game\archive.rpa` = `7522699026C0F5387601DEEA65A07431096244C05A03171E4C54BCEC5A267F0C`（原件=只读复制的干净副本=apply后=H运行后=remove后）
  - `game\SourceHanSansLite.ttf` = `B2AAF73B7ACC23D746B110F1CAEAECC93D4292824979AF44E96000200591B2A7`（原游戏已有 CJK 字体未被覆盖/修改）
  - `game\script_version.txt` = `EA78A2DBFC1D1918BDB2F745BD2544A81D6173348502547DCC3EE7DFADDB7044`
  - `TheHeroine.exe` = `D028AF14184DE4E9FC400FA9CD713D8536CE9F60E0C9FF93DD0753EE7F964186`
  - `vn-custom\games\heroine\game\archive.rpa` 原有损坏副本哈希 `EEAAB36C…DAB7D2` 仅作为发现记录，未用于测试/未修复原件。
- 结论：卸载同时删除 overlay、编译 `.rpyc`、复制的 `gtbox_cjk_font.ttf`；原游戏 rpy/rpa/字体/exe 均未改。

## 5. selftest 实际结果
- 对最新 HEAD `22eb1d1` 工作树隔离构建 `dotnet build src\GTBox.App\GTBox.App.csproj -c Debug -p:ArtifactsPath=$fix\artifacts3 --disable-build-servers` **0 错误**（59.1s）。
- 为让 `SelfTest.LocateFixture` 从 `AppContext.BaseDirectory` 向上找到仓库根 `tests\fixtures`，把构建输出复制到仓库内子目录 `tools\compat-renpy-verify\selftest-run\`（测完已删除），`GTBOX_DATA_DIR=fix\data\body3-selftest`、工作目录仓库根，运行 `GTBox.exe --selftest`：退出码 0、68.8s，**结果：通过 1439 / 1439 ✔ 全部通过**（日志副本 `fix\evidence\body3-verify\selftest-full.log`，167,236 字节；无 `[FAIL]`）。
- 注：lead 消息称主代理仓库根 1440/1440；本隔离构建实际运行记录为 **1439/1439**（可能因构建时其它agent工作树并发改动/测试计数不同；照实报告，不伪造 1440）。上一轮“240/243 + DemoMv/TestPatchPreview 失败”已通过放在仓库内子目录定位 fixtures 解决，非产品问题。

## 6. 本轮改动/工具
- 产品代码：**无改动**（`RenpyAdapter.cs`、`RenpyTranslationOverlay.cs` 沿用 1.87.25 已提交版本；`git status` 中无这两个文件）。
- `tools\compat-renpy-verify\drive-game.ps1`：
  - BrokenSky 分支：OCR 去空白归一化后判 `实测/测〗/测】/重要提示/开发者/…`，年龄页识别 `With all that said|at least 18|年满/同意继续/是的` 并点选项（fallback (0.24,0.35) 为实测可点中 Yes 的位置）；主菜单判定 `BrokenSky/ROKENSKY/开始游戏` → `Scan-BrokenSkyStart` 悬停扫描 start_main ROI 点击；Start 后继续点击 12s 抓正常带角色名中文帧再冻结。
  - 新增 `heroine` 分支（标题/菜单 OCR 找「开始游戏」点按钮，正文推进抓实测帧）。
- `tools\compat-renpy-verify\host-run.ps1`：samples 增加 `'heroine' = @{ relExe='TheHeroine.exe'; engine='renpy'; engineName="Ren'Py"; title='TheHeroine'; observe=18.0 }`。
- `rpa_extract.py`（上轮已提交）继续只读取证；本轮未额外改动。
- 未改其它引擎、版本、SelfTest.cs、其它 agent 文件；未 commit/push/Release/签名。

## 7. 未验/边界
- BrokenSky 只验证到 Start 后正常对话若干句（#20-#36，停在第 4-8 句左右）；未推进到选项/战斗等后续剧情；自动驱动悬停扫描耗时约 20s 一次，受其它 H GUI 并发影响时首帧可能抓到前台其它窗口（已剔除；建议后续验收独占桌面或按 PID 置前）。
- TheHeroine 使用 `【实测】`+原中文（原游戏已是中文）检验 overlay/字体是否破坏旧表现，不是新的外语翻译；只到正文前几段/快捷栏/属性栏，未全部剧情。其 rpa 为 rpyc-only，提取文本 1261 条与历史 1137 段+UI 一致。
- selftest 数 1439 vs lead 报告 1440 差异留待整合者确认；本轮未新增 selftest 断言。

## 8. 证据路径（仓库外固定根 `E:\Downloads\DeepSeek\gtbox-compat-20261221\vn-custom\fix\`）
- `evidence\body3-verify\{extract-brokensky,extract-heroine,apply-brokensky,apply-heroine,remove-brokensky,remove-heroine}.txt`、`brokensky-rpy-after-apply.sha256`、`heroine-{before,after-apply,after-remove}.sha256`、`selftest-full.log`
- `evidence\body-brokensky-driver\{timeline.txt,004..036-bs-*.png,.ocr.txt}`（最终正证：004/005/006/007/008 NOTICE/Lilly中文；019/020/021/022 Wistala正常say中文）、`body-brokensky-driver-run1\`（第一轮至主菜单）、`brokensky-body-h\{03-observed.png,03-observed.*.ocr.txt,result.json,timeline.txt,gtbox-*.log}`、`brokensky-body-h-run1\`
- `evidence\body-heroine-driver\{timeline.txt,006-heroine-game.png,007-heroine-game.png,…}`、`heroine-body-h\{03-observed.png,03-observed.zh.ocr.txt,result.json,timeline.txt,gtbox-*.log}`
- `evidence\body3-{brokensky,heroine}-hostrun-console.log`、`body3-{brokensky,heroine}-driver-console.log`
- 数据：`data\body3-{brokensky,heroine}\projects\*.json`；副本 `games\{brokensky,heroine}`（测后均已卸载 gtbox 文件）。
- 工作树：`git status` 本轮仅 `tools/compat-renpy-verify/{drive-game,host-run}.ps1` + 本报告属于本任务。
