# Electron Sunmeadow 世界场景/游戏内翻译覆盖边界（2026-12-22，task-116 / 1.87.27）

承接 `electron-sunmeadow-translate-followup-2026-12-22.md`（Round4 已证标题/欢迎页/开局选择 DOM+OCR 中文，未真正进入世界）。本轮按用户要求**先调用 `skill ponytail`（full）并遵循**：最小改动、复用现有扫描/注入逻辑、新增逻辑带自测、已知限制写 `shortcut:`；未为 canvas/游戏 JS 硬造翻译。

## 1. 结论速览

- **已真实走过 Continue → 开局选择 → 按 Space → 3D 世界场景（开场旁白/对话）**：真实系统鼠标点 `【GT测试】继续游戏`，真实 `keybd_event` 按 Space（按前断言我方游戏窗在前台），页面切到 Three.js/WebGL 世界（`canvas.luminati-canvas` 1108×602 backing / 1584×861 CSS，`#app` 内），同时出现 Luminati 剧情对话框。PrintWindow+CopyFromScreen 1600×900 均抓到世界画面，像素均值 luma≈100–101/std≈52–53/colors≈2680–2730（对比开局选择 48/33.6/710、标题欢迎页 27.98/29.09/133），OCR 读到世界旁白英文。
- **世界开场旁白/对白是 DOM，但逐字符 `<span class="lu-c is-on">` 导致当前 GTBox 不译（新边界，未硬改）**：世界对话框根 `#luminati-ui.lu-root.lu-root--story.lu-root--nohud.lu-root--dialog`；DeepProbe t+20 捕获的 88 个可见文本节点**全部**是 `SPAN.lu-c.is-on`，每个节点只含 1 个字符（如 `T/h/e/y/...`），拼接为完整句子；不是单个文本节点。`__gtboxStats`: `hits 28→30`（新增 2 个 HUD 标题标签命中）、`enNodes 162→169`、`enHits 22→24`、`looked 2533→2612→2700`、`misses 2415→2488→2576`、`nodes 994→1097→1119`；`enginePatched=false`。即使**该旁白整句已在测试词典里**（种子 18 键含第1句），句子仍保持英文；OCR 同一像素也读到英文 → 证明漏译发生在运行时逐文本节点匹配，而非提取缺失。
- **世界内可译已中部分**：进入旁白最初瞬间（t+2s）HUD 残留/显示文字 `【GT测试】阳光牧场`、`【GT测试】你的农场` 已中（DOM 命中 +2）；随后 `lu-root--nohud` 隐藏 HUD，仅剩旁白。通过选择画面进入前的新 DOM 界面（`lu-title__sub`、`lu-title__credit`、`Dev Tools`/`Graphics` 按钮）只要项目有对应键即会被译：`Coming home to the farm, and to her`→`【GT测试】回到农场，回到她的身边`、credit→`【GT测试】春春丸开发 · patreon.com/c/ChunchunmaruDev`、`Dev Tools`→`【GT测试】开发者工具`、`Graphics`→`【GT测试】画面设置`（DOM 与 zh OCR 均见）。`继续游戏/新的旅程/选择/Space/开始` 保持游戏自带中文，不被标记覆盖；`Sunmeadow Ranch · 0:00:33` 这类带运行时计时/动态值的文本是另一未映射 DOM 行。
- **A GAME BY…v${xn} 插值遗漏已用最小常量折叠修复**：`ElectronAdapter.ExtractTemplateUiTexts` 现在先收同文件内被模板 `${标识符}` 引用的**简单字符串常量赋值**（如 minified `xn=`0.38.2``），仅在解析掉全部 `${…}` 后提取；仍剩动态 `${…}` 的行保持跳过（`shortcut:` 已注明：正则、不解析表达式/跨文件/遮蔽变量）。真实 `extract --engine electron`：**15,677 → 15,698 条**（JS 文案 2,720→2,741，模板 2,686→2,707）；`el-js-tpl-*` 中实际出现 `A GAME BY CHUNCHUNMARU DEV · v0.38.2`、`SUNMEADOW RANCH`、`Thank you for playing!`、两段欢迎页整句、`Support on Patreon`、`Continue`，以及世界旁白 `For five years, Ethan worked in the city — far from home, far from Claire, his wife.`（源 JS 为 `RanchSystem` 模板串 `${Q}/${wh}`，常量折叠解析为 Ethan/Claire，与真机 DOM 文本一致）和 `Then yesterday, the company Ethan worked for announced layoffs. His name was on the list.`；未解析 `${who}` 的模板 0 条。真机回归：标题/开局页版本行现为 `【GT测试】春春丸开发 · v0.38.2版`（seed-r5-world 映射 `A GAME BY…v0.38.2`；zh OCR 识别“春春丸开发 · …”）。
- **回归**：两轮世界真机运行均 `WM_CLOSE` 关闭 **PASS**（`gameGone=1478/1492ms`、`overlayGone=1478/1492`、`mainForeground=1478/1492`、`aliveGame=[]`、`residual=[]`、主窗前台）；标题/欢迎页/整段/Continue 标记中文仍存在（见 §3/§4）。完整 Debug `selftest` 隔离运行 **1450 / 1450 全过 exit=0**（基线 1450；仅改断言未增 Check 数）。
- **未硬改 canvas/游戏 JS；本轮运行时注入脚本 `RuntimeInjection.cs` 未改**。逐字符 span 的对白是结构性 DOM 交互动画（`is-on` 类逐字揭示、字符节点数量驱动打字机），直接整段替换/清空 span 有破坏打字节奏、换行、后续翻页/重渲染的高风险，判断不属于“安全最小 DOM 遗漏”，未擅自改；可行性方案见 §5。

## 2. 代码改动（仅作用域内 2 个源文件）

| 文件 | 改动 |
|---|---|
| `src\GTBox.Core\Engines\ElectronAdapter.cs` | 在 Round4 `ExtractTemplateUiTexts` 基础上：①先收集所有模板体；②用 `\$\{\s*([A-Za-z_$][\w$]*)\s*\}` 找出被简单标识符插值的变量；③对每个变量在本 JS 内找**同文件简单常量赋值**（反引号/单双引号字面量，1–80 字符、无 `$`/转义/换行；前置字符为行首或 `; , { ( 空白`），建立 `consts`；④处理每个模板体时先替换可解析的 `${ident}`，`Add` 仍拒绝残余 `${`/`{{`。仅新增约 20 行；更新 `shortcut:` 注释说明同文件字符串常量正则折叠的局限。 |
| `src\GTBox.App\SelfTest.Electron.cs` | 扩展既有模板提取断言：`A GAME BY DEV · v0.38.2` 必须从 `xn=`0.38.2`` 折叠提取；新增动态样本 `Hello ${who}…`/`<div>Hi ${who}</div>` 必须为 0 条（合并在原 Check，不增总数）。 |

`tools\compat-electron-sunmeadow\` 新增：`round5-world-probe.ps1`（真实鼠标 Continue→真实 Space/重复 Space→分时刻 DOM/按钮/`__gtboxStats`/DeepProbe/PrintWindow+CopyFromScreen+OCR；每轮刷新 `/json/list` 目标并重试 DeepProbe）、`cdp-console-listen.ps1`（尝试独立 console 监听，本轮实际连接被 Aborted，见限制）、`seed-r5-world.project.json` + `.map.json`（用 R5 真实 extract 项目 15,698 条生成的 18 键标记中文种子，77 条带译文片段）。未改 `RuntimeInjection.cs`、H 安装版、版本号、其它引擎。

## 3. 真机运行与证据

环境：`new-electron\app-1.87.27\`（H1.87.27 Release 只读复制）；`new-electron\app-r5\`（共享工作树 Debug 构建含本轮常量折叠，0 error）；隔离游戏副本 `new-electron\games\electron-sunmeadow`；每轮独立 `data`/`runtime home`；不联网/不调用 Provider。真实 extract 项目 `new-electron\data\cli-extract-r5\projects\b4c6a973…project.json`（15,698 段）。

### 3.1 `round5-world`（H1.87.27 Release + Round4 标题种子 `seed-r4-extract`）
- Continue 真实点击→开局选择→按 Space→进入世界旁白（第1句）。`[02-world-t02]` body=`【GT测试】阳光牧场 | 【GT测试】你的农场 | For five years, Ethan worked in the city — far from home, far from Claire, his wife.`；t+6/12/18 仅旁白英文；`__gtboxStats` `hits 21→23, enNodes 158→165, enHits 16→18, looked 2526→2605, misses 2428→2501, nodes 994→1097`。PrintWindow/CopyFromScreen 1600×900 OCR zh：`Sunmeadow Ranch For five years, Ethan worked in the city…far from home…his wife.`；像素 `pw meanLuma=100.28 std=52.58 colors=2731`（screen 101.01/52.7/2715）；t+12/18 稳定 100.85–101.06/52.8–52.9/2726–2732。DeepProbe t+12 可见 68 个 `SPAN.lu-c.is-on` 单字符节点（拼接 `Forfiveyears,Ethanworkedinthecity—farfromhome,farfromClaire,hiswife.`），`luRoot=lu-root lu-root--story lu-root--nohud lu-root--dialog`，`elements=1097`、`canvases=61`（visible 37），无 React（`hasReactGlobal=False, reactOnRoot=[]`；`reactGlobals=["__game"]` 为游戏自身全局非 React）。Console（DeepProbe 1.5s 窗口）：`Runtime.consoleAPICalled=2`（Luminati `zh/campaigns/sunmeadow-ranch: not in the index — stays English` info；THREE.WebGLProgram X3557 warning），`exceptionThrown=0, Log.entryAdded=0`。关闭 PASS：`gameGone=1478/overlayGone=1478/mainFg=1478/residual=[]`。

### 3.2 `round5-world2`（Debug app-r5 + `seed-r5-world`，18 键；第2次真实 Space 推进下一句）
- 标题页仍全部标记中文（含 `【GT测试】春春丸开发 · v0.38.2版`——常量折叠版本行真实生效；body `【GT测试】阳光牧场 / 你的农场 / 08:00 / 清晨 / N / 版本行 / 阳光牧场标题 / 感谢游玩 / 整段两句 / 含 Patreon 整句 / 赞助开发者 / 继续游戏`）。
- 开局选择新 DOM 翻译（`01-choice`）：`【GT测试】阳光牧场标题 | 【GT测试】回到农场，回到她的身边 | 继续游戏 | Sunmeadow Ranch · 0:00:33 | 新的旅程 | 选择 | Space | 开始 | 【GT测试】春春丸开发 · patreon.com/c/ChunchunmaruDev | L | 【GT测试】开发者工具 | 【GT测试】画面设置`；zh OCR 读取 `试回到农场，回到她的身边 / 继续游戏 / 新的旅程 / [测试]春春丸开发 · patreon… / 画面设 / 开发者工具`（符号/部分字 OCR 噪声）；`stats hits28, enNodes163, enHits21, looked2539, misses2421, nodes994`；PrintWindow `mean=47.97 std=33.48 colors=709`。新 DOM 界面：`lu-title__sub`、`lu-title__credit`、2 个可见 `<button>`（`Dev Tools`/`Graphics`）均可译；带计时 `Sunmeadow Ranch · 0:00:33` 未被映射。
- 第一次 Space→世界 intro：t+2 body=`HUD 【GT测试】阳光牧场|【GT测试】你的农场` + `For five years, Ethan…`；t+6/12 仅旁白英文。**即使 `seed-r5-world` 已把该旁白整句加入词典（`__gtboxDictKeys=18` 可查），仍不译**；`stats hits30`（30-28=+2 来自 HUD 标签；并不包含旁白），`enNodes170→?` 以 world3 深采为准。
- 第二次真实 Space（t+12，按前 fg=`Sunmeadow Ranch` isOurGame=True）→ t+16 body=`They married just before he left. Since then, their marriage lived on phone screens and one visit a month.`，仍英文；OCR zh t+16 读到相应英文；像素 101.19/53.05/2726。关闭 PASS：`gameGone=1616/overlayGone=1616/mainFg=1616/residual=[]`。

### 3.3 `round5-world3`（Debug app-r5 + `seed-r5-world`；修正每轮刷新 CDP 目标/DeepProbe 重试后的完整采样）
- 相同流程成功：`01-choice`（点击后 body 抓取在过渡瞬间为空，但随后 t+2 等均世界态；target/timeOrigin 全程一致）；第一次 Space 后 t+2 body HUD `【GT测试】阳光牧场|【GT测试】你的农场` + 旁白第1句；t+6/t+12 仅第1句英文；t+12 第二次 Space（fg 我方游戏，isOurGame=True）；t+16/t+20/t+24/t+30 均为第2句英文；`timeOrigin=1797883971094` 全程未变、URL 始终 `app://game/game.html?campaign=sunmeadow-ranch`、`luRoot` 始终 `lu-root lu-root--story lu-root--nohud lu-root--dialog` → **没有页面重载，注入状态保持**（上一轮 Error 为 DeepProbe 瞬时 WebSocket 异常，不是导航/注入丢失）。
- 采样表（PrintWindow 1600×900 像素与 stats）：

| 时刻 | 状态/正文 | hits | enNodes/enHits | looked/misses | nodes | pw meanLuma/std/colors |
|---|---|---:|---|---|---|---|
| 01-choice | 开局选择全中文（同上） | 28 | 162/22 | 2533/2415 | 994 | 48.23/33.64/714 |
| t+2 | 世界 intro，HUD+第1句 | 30 | 169/24 | 2612/2488 | 1097 | 100.07/52.45/2683 |
| t+6 | 仅第1句英文 | 30 | 169/24 | 2612/2488 | 1097 | – |
| t+12 | 第1句英文（第2次 Space 前） | 30 | 169/24 | 2612/2488 | 1097 | 101.05/52.92/2709 |
| t+16 | 第2句英文（第2次 Space 后） | 30 | 169/24 | 2700/2576 | 1119 | 101.19/53.05/2726 |
| t+20/t+24/t+30 | 第2句英文稳定 | 30 | 169/24 | 2700/2576 | 1119 | 100.99/52.79/2695；100.83/52.92/2682；100.62/52.94/2715 |

- DeepProbe（`deep-02-world-t20.json`/t24/t30，283KB 有效；t12 有一次 726B 重试空回执）：`readyState=complete`、`elements=1119`、`canvases=61`（visible 37）、`canvas[0] = {cls:"luminati-canvas", w:1108,h:602, rw:1584,rh:861, parent:"DIV#app", visible:true}`、`hasReactGlobal=false, reactOnRoot=[]`、`gtboxInstalled=true, gtboxDictKeys=18`；可见 260 个捕获文本节点中 88 个可见、**88 个全是 `SPAN.lu-c.is-on` 单字符**（len>1 = 0），拼接 `Theymarriedjustbeforeheleft.Sincethen,theirmarriagelivedonphonescreensandonevisitamonth.`；角色表 `Runtime.consoleAPICalled/info`（Luminati zh index missing）+ `warning`（THREE X3557）共2，`exceptionThrown=0, Log.entryAdded=0`。
- `zh-Hans-CN` OCR 世界像素（PrintWindow 与 CopyFromScreen 同文；如 `world-02-world-t20-screen.ocr.zh.txt`）：仅 `Sunmeadow Ranch`（窗口/UI 角标）+ 英文 `They married just before he 代 ． Since then ， their marriage liued on phone screens and one ViSit a month.`；**没有中文旁白**。OCR 的英文误读来自字体渲染/模型，正文以 DOM 为准。
- 关闭 PASS：`gameGone=1492 / overlayGone=1492 / mainFg=1492 / aliveGame=[] / residual=[] / mainAfterFg=True`（`round5-world3\result.json`）。

### 3.4 失败/丢弃的一轮
- `round5-world4`（尝试连续多次 Space 推进到旁白后自由 HUD）：Continue 真实点击在该次未生效（`01-choice` 仍停在标题页 `lu-root--story`，后所有采样均为标题页；属并发/输入时序，非产品回归），故**不计入结论**、未用于验证 HUD；其结果仅作为无效尝试记录。**未能把开场旁白推进到结束进入自由行走/HUD/菜单**，属未验（见 §5）。

## 4. 世界/游戏内可译性分类

| 文本类别 | 渲染方式 | 本轮结果 |
|---|---|---|
| 标题欢迎页（`Thank you for playing!`/整段/`Patreon`/`Continue`/版本行/按钮） | 普通 DOM 文本节点/整段/单内联 | 已译并 OCR 中文（版本行常量折叠后也中） |
| 开局选择新 UI：`lu-title__sub` 副标题、`lu-title__credit` 署名、`Dev Tools`/`Graphics` 按钮 | 普通 DOM 文本节点/button | 有词典键即译（DOM+zh OCR 中文）；`Sunmeadow Ranch · 0:00:33` 动态计时未映射 |
| 世界 intro HUD 角标 `Sunmeadow Ranch`/`Your farm`（t+2 残留可见） | 普通 DOM 文本节点（`DIV.g.tx...`） | 已译 `【GT测试】阳光牧场`/`【GT测试】你的农场`（hits+2） |
| 世界开场旁白/对话 (`#luminati-ui.lu-root--dialog`) | 每个字符一个 `<span class="lu-c is-on">`，逐字显示 | **当前不译（即使整句在词典）**；单字符节点全部 miss；非 canvas 问题，属 DOM 结构边界 |
| 3D 场景/地图/角色/世界画面 | Three.js WebGL `<canvas class="luminati-canvas">`（backing 1108×602 显示 1584×861）+ 37 个可见小 canvas（HUD/图标/小地图等） | 非文本 DOM，GTBox DOM 替换不覆盖、也不会修改 canvas/游戏 JS；世界画面内若绘制文字无法翻译。本轮 OCR 世界像素只读到旁白/角标，无其他中文 |
| 游戏原生中文（`继续游戏/新的旅程/选择/开始/清晨` 等） | DOM 文本 | 游戏自身/内置 uiDict 已是中文，非 GT 标记；混合语言现状 |
| 未来可能的自由行走 HUD/对话选项/设置/背包菜单 | 未进入 | **未验**（见 §5） |

## 5. 未验 / 风险 / 可行方案（不夸大）

1. **未进入自由行走/ gameplay HUD**：只验证到世界 intro 对话（2 句，按 Space 推进一次），未推进完所有旁白，也未在 HUD 显示后于自由场景移动/打开背包/菜单/选项；新 DOM 界面“设置/背包/选项/更复杂对话”可译性未验。`round5-world4` 多按 Space 计划因 Continue 点击未生效丢弃。
2. **逐字 span 对话未修（有意不硬改）**：`RuntimeInjection.applyNode` 是逐文本节点匹配；Luminati 把旁白拆成每字符一个 `SPAN.lu-c`，`dict[norm(t)]` 永远只有 1 字符，整句键不命中；`walkInline` 只处理单内联子元素，不触及 80+ 子 span。输出整段译文的可行方向（未做、需专项）：
   - 专用 typewriter 组处理：识别容器（如 `#luminati-ui` 下文本容器）子节点全是小字符 span 且拼接文本命中词典；需按游戏 `is-on` 揭示机制分配译文（例如首 span 放整段译文并清空其余，牺牲逐字动画；或按码点重分配到原 span，避免丢字/超长截断），并处理不同句长度、换行、重新渲染、翻页/自动播放计时；需大量真机回归，可能有视觉/时序回归风险，不属于最小安全遗漏。
   - 或在提取/翻译侧保持句子键，运行时更稳妥的方案是与该 UI 文本组件合作（自定义 hook/扩展）或在项目里提供逐片段键（把整句译成与逐字符一致？不现实）。因此本轮如实标边界，不宣称世界对话已中。
3. **提取器常量折叠的局限**：`shortcut:` 正则扫同文件简单字符串常量 + 简单 `${ident}`；不解析表达式、跨文件变量、动态数据或遮蔽作用域。它把 `Q/wh` 解析为 Ethan/Claire 恰好匹配真实首句；若同名变量在别处有不同字面量赋值可能产生误解析条目（运行时精确文本不匹配即不生效，不会坏 DOM，但可能多噪声/漏译）。动态 `${who}` 模板明确跳过（自测覆盖）。真实 extract 15,698 条仍有少量非欢迎页噪声（Round4 已记录）。
4. **Console 监听**：独立 `cdp-console-listen.ps1` 进程在标题页启动时两次都报 WebSocket `Aborted`，其原始日志仅 `listenerError`（115B），**没有可用的事件流**；本报告的 console 结论来自 DeepProbe 在 t+12/20/24/30 启用 Runtime/Log/Page 后 1.5s 窗口的 `events`（Luminati/THREE 2 条 + exception 0）。这不覆盖点 Space/切换场景瞬间的所有 console；瞬时异常若在窗口外发生无法断言绝无，只可断言深采窗口 0 exception 且世界/关闭均正常。
5. **OCR 噪声**：zh/en OCR 对 `【GT测试】` 标记/英文旁白有误读；严格文本看 CDP DOM。像素均值仅证明画面从菜单变为 3D 世界，不等同视觉人工审查。
6. **`round5-world4` 无效**：Continue 真实点击未生效（可能并发抢焦点/输入时序），未计结果；`round5-world`/`world2`/`world3` 三次真实进入世界（world 用 Release H1.87.27，world2/3 用 Debug app-r5）证据可靠。Electron 自用 `%APPDATA%\Sunmeadow Ranch`（旧已知），未清；未触碰原件/H 真实数据。
7. **selftest**：完整 Debug 隔离实际 **1450/1450 全过 exit=0**（`tools\compat-electron-sunmeadow\selftest-r5.log`，日志 `new-electron\data\selftest-r5\logs\selftest-20261222-041901.log`）；只扩展原断言未增 Check 数，故与任务基线 1450 一致；共享工作树其他并行改动未触碰。

## 6. 证据索引

- 报告：`docs\evidence\electron-sunmeadow-world-2026-12-22.md`（本文件）。
- H1.87.27 Release 世界首证：`docs\evidence\electron-sunmeadow\round5-world\`（`result.json status=PASS`、`world-result.json`、`deep-02-world-t12.json`（68 逐字span）、`deep-01-choice.json`、`world-02-world-t02-printwindow.png/.ocr.zh.txt`、`world-02-world-t12-*`）。
- Debug app-r5 + 世界18键种子（新DOM界面/二次Space/回归）：`round5-world2\`（`world-result.json`、`world-01-choice-*.png/.ocr.*`、`world-02-world-t02/t16-*.png/.ocr.*`、`deep-01-choice.json`、`result.json PASS`）。
- 完整世界深采/稳定证据：`round5-world3\`（`result.json PASS`、`world-result.json` 8 samples、`deep-02-world-t20.json`/t24/t30、`world-02-world-t20/24/30-printwindow.png/.ocr.zh.txt`、`world-02-world-t20-screen.png/.ocr.*`、`timeline.txt`）。
- 无效尝试（不计）：`round5-world4\`。
- 真实 extract R5 项目：`new-electron\data\cli-extract-r5\projects\b4c6a973c4d3b1de6d884b4e5ff12497.project.json`（15,698 条，`el-js-tpl-*` 2,707）；种子 `tools\compat-electron-sunmeadow\seed-r5-world.project.json`/`.map.json`（18 键，77 译段）。
- 工具：`tools\compat-electron-sunmeadow\round5-world-probe.ps1`（每轮刷新目标/DeepProbe 重试/RepeatSpace）、`cdp-console-listen.ps1`、`last-round5-world*.log`、`world*-probe-out.log`、`build-r5.log`、`build-r5-cli.log`、`selftest-r5.log`。
- 源码 diff：`git diff -- src/GTBox.Core/Engines/ElectronAdapter.cs src/GTBox.App/SelfTest.Electron.cs`（本轮仅此 2 源文件；`RuntimeInjection.cs` 未改）。
