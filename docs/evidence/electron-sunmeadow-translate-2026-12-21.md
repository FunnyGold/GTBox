# Electron Sunmeadow 运行时翻译注入真机收口（2026-12-21/22，task-106 / 1.87.25）

承接 task-101：`H1.87.24` 空库注入后 `window.__gtboxStats` 为 `NO_GTBOX_STATS`，翻译注入/字幕/覆盖层/统计是否生效未验。本轮针对 **H 1.87.25**（commit `3fd6718`，安装目录只读复制到 `new-electron\app-1.87.25`）查清注入机制、以隔离静态测试译文真机验证，并复核关闭回主窗。

## 1. 结论速览

1. **GTBox 对 Electron 不是“只附加不翻译”**：当项目里有已翻译片段时，`ElectronHostController` 会通过 CDP `Runtime.evaluate` 注入 `RuntimeInjection.BuildScript(dict)`（`enginePatch=false`）。这是一段**通用 DOM 文本/属性替换脚本（p0-3）**：遍历 `document.body` 文本节点与 `title/aria-label/placeholder/alt`，用词典整条→弱匹配/内置 UI 词典→按句拆分→中文子串顺序翻译，并用 `MutationObserver` + 兜底扫描处理后续渲染；注册 `window.__gtbox`、`__gtboxStats`、`__gtboxSetEnabled`、`__gtboxDict`、`__gtboxNorm`、`__gtboxDispose`，返回 `'ok'`。`enginePatch=false` 时不挂 `Window_Base/Bitmap/Window_Message`（那是 MV/MZ 画布引擎分支）。
2. **空库 `NO_GTBOX_STATS` 的原因**：`ElectronHostController` 构造时 `_dict = RuntimeDictionary.FromSegments(project?.Segments)`；只有 `_dict.Count > 0` 才调用 `InjectAsync`。空库/无译文项目时 `_dict.Count == 0` → 只附加 CDP、不执行注入脚本，覆盖层写“已附加 · 未加载译文（先只附加）”，按钮“运行时翻译：无可用译文”禁用，日志“项目里还没有译文，先只附加；翻译开关不可用。” 因此 `window.__gtboxStats` 根本不存在，返回 `NO_GTBOX_STATS` 是**预期行为而非注入失败**。
3. **H1.87.25 + 隔离测试译文真机验证：DOM 文本翻译实际生效、屏幕可见、统计回执可用**。
   - 测试种子：CLI `extract --engine electron` 真实提取 12,991 条（45 个 JSON + 34 条 JS/HTML 只读文案；跳过 23 个非源语言 i18n 包，3s）；取其中 5 组标题/品牌/加载词条（`Sunmeadow Ranch`、`SUNMEADOW RANCH`、`Your farm`、`Loading`、`Chunchunmaru Dev`）置为带 `【GT测试】` 标记中文，并**手动追加 7 条**欢迎页映射（`Continue`、`Support on Patreon`、`Thank you for playing!`、`A GAME BY CHUNCHUNMARU DEV · v0.38.2` 及欢迎页 3 句说明）。静态映射，无 Provider/无网络。种子 61 条已译片段 → 运行时 `__gtboxDict` **12 键**。
   - `window.__gtboxStats()`：`installed:true, enabled:true, enginePatchRequested:false, scriptVersion:"p0-3", hits:17, sentenceHits:3, subHits:0, attrHits:0, enNodes:132, enHits:13, uiHits:9, looked:2134, misses:2076, nodes:962, enginePatched:false, windowBasePatched:false, bitmapPatched:false, messageWrapped:false, messageHits:0, engineHits:0, cheatInstalled:false, cheatPanelOpened:false`。
   - CDP 读到 8 个可见 DOM 文本节点为带标记中文；`zh-Hans-CN` OCR 从 `PrintWindow` 与 `CopyFromScreen` 的 **1600×900 真实屏幕像素**识别出“阳光牧场标题/感谢游玩/由独立开发者制作/赞助开发者/继续游戏/春春丸开发”等中文；像素统计由基线标题页 meanLuma 26.71/std 26.04/colors 89 变为 28.76/31.27/123（`CopyFromScreen` 29.05/31.61/139），加载页 colors 44–47→48–52。
   - 覆盖层真实鼠标点开面板 UIA 显示 **`运行时翻译：开（点击关闭）`**、`运行时统计`、`截图`、`结束游戏`、`关闭工具栏`（`translate-endgame\05-overlay-panel.uia.json`）。
4. **关闭回主窗保持**：带测试译文状态下 WM_CLOSE 游戏窗：`gameGoneMs=6665`、`overlayGoneMs=6665`、`mainForegroundMs=4693`、`residual=[]`、`result.status=PASS`。带译文状态真实鼠标点「结束游戏」→确认→4 进程全退 `gameGoneMs=1168`、覆盖层 `overlayGoneMs=0`、主窗在 t+0ms 回前，残余 `[]`；t+2377ms 被并发其他 agent 的 `Bastion` 窗口抢前台导致该轮收尾 `status=OBSERVED`（详见 §5）。
5. **无源码改动**：H1.87.25 的 Electron DOM 注入在提供测试译文后即可工作，无需修改 `RuntimeInjection`/控制器；task-102 已合入的 `ElectronHostController.OnOverlayClosed → ReturnShellToFront`（HEAD `22eb1d1` 中）保留且关闭复测通过。本轮只改/加 `tools\compat-electron-sunmeadow\*` 与证据/报告。
6. **重要缺口（如实）**：
   - 真机只验证到标题欢迎页；未点 `Continue` 进入实际游玩/对话，未验 WebGL canvas 上的世界文字与游戏内剧情。
   - 段落第 2 句因文本节点内含换行被 `bySentences` 拆碎未译；第 3 句被内联 `Patreon` 链接拆成片段 `Follow the development on` 未译（见 §4）。
   - CLI `extract` 没抽到欢迎页硬编码 UI 句子（`Thank you for playing!`、`Support on Patreon`、`Continue` 等），本轮这些译文是**手动追加**到隔离种子的；真实用户只做提取+机翻时这些标题/欢迎页句子不会自动进词典（见 §6）。
   - “运行时翻译”开关点击关闭/恢复原文、“运行时统计”按钮点击后的 toast（底层 `__gtboxStats` 已实证）、截图按钮、独立字幕叠加层均未验；Electron 宿主没有字幕叠加层，只有 GTBox 悬浮工具栏 + CDP DOM 替换；另有一套实验性外挂 i18n 语言包（`ElectronOverlayLauncher`/`ElectronI18nPack`，`overlay --i18n`，`MainViewModel.Overlay`）未接入本轮“注入运行”路径，未测。

## 2. 注入链与“空库 NO_GTBOX_STATS”代码证据

- `src\GTBox.App\MainViewModel.Runtime.cs`：`RuntimeHostPlanner.Plan` 对 `engine=="electron"` 返回 `CdPAttach`；`RunHost` 取 `Project` 或 `ProjectStore.Load(game.Id)`，交给 `new ElectronHostController(game, project)`。
- `src\GTBox.App\ElectronHostController.cs`：
  - 构造：`_dict = project is null ? RuntimeDictionary.FromSegments(Array.Empty<Segment>()) : RuntimeDictionary.FromSegments(project.Segments)`。
  - `StartAsync`：`session = await ElectronRuntimeSession.StartAsync(...)`；`if (_dict.Count > 0) { await session.InjectAsync(_dict); … _injected = true; _translationEnabled = true; Log("注入完成（词典 N 条）"); } else { Log("项目里还没有译文，先只附加；翻译开关不可用。"); }`；随后 `RefreshStatsCoreAsync` 调 `session.StatsAsync()`。
  - `ToggleTranslationAsync`：`session.ToggleAsync(target)` → `window.__gtboxSetEnabled(bool)`。
  - `BuildActions`：无译文时“运行时翻译：无可用译文”禁用；有译文且注入后“运行时翻译：开（点击关闭）”。
- `src\GTBox.Core\Runtime\ElectronRuntimeSession.cs`：`InjectAsync(dict) => _cdp.EvaluateRawAsync(RuntimeInjection.BuildScript(dict))`；`StatsAsync => "window.__gtboxStats ? window.__gtboxStats() : ''"`；`ToggleAsync => "window.__gtboxSetEnabled && window.__gtboxSetEnabled(true/false)"`；`ScreenshotAsync` = `Page.captureScreenshot`。启动参数仅 `--remote-debugging-port=<free>`（日区时另加 Electron 语言参数）。
- `src\GTBox.Core\Runtime\RuntimeDictionary.cs`：`FromSegments` 只收 `Original` 与 `Translated` 非空且 trim 后不相等的条目；`_map` 键为 NFKC+空白折叠，`_rawMap` 保留原文；`ToJson/ToJsonRaw` 注入。61 条已译种子去重后为 12 个运行时键。
- `src\GTBox.Core\Runtime\RuntimeInjection.cs`（p0-3）：`raw=ToJson()` 归一化词典、`rawDict=ToJsonRaw()`；`enginePatch=false` 时只安装 DOM 翻译（`startDom` + `MutationObserver` + 8 轮 1.5s 兜底）；`translateText` 顺序：整条 `dict[norm(t)]` → `weakDict[key.toLowerCase()]`（去尾标点）→ `uiDict` 内置 UI（continue/save/load/…，本次 `uiHits=9`）→ `created/made/written by` 规则 → `bySentences`（按 `。！？.!?` 与**换行**切分）→ `bySubstring`（中文键包含替换）；`applyNode` 只改 `nodeValue` 并保留原文（`orig` WeakMap），同值不赋值防 MutationObserver 死循环；属性仅 `title/aria-label/placeholder/alt`；不改 class/属性/事件存储。`__gtboxStats()` 返回上述计数。`RuntimeInjection.cs` 不在 task-106 可写作用域，本轮未改。

## 3. 测试环境与种子（全部隔离）

| 项 | 值 |
|---|---|
| H1.87.25 应用副本 | `E:\Downloads\DeepSeek\gtbox-compat-20261221\new-electron\app-1.87.25\`（H `GTBox.exe` 72,096,703 B + `gtbox-cli.exe` 75,814,825 B + `build-info.json` version `1.87.25` sourceCommit `3fd6718958a42558900e394ea0557c55c2180599` build `2026-12-21T15:28:35Z`；未运行安装版 H 本体、未动 H `data`） |
| 隔离游戏副本 | `new-electron\games\electron-sunmeadow\`（app.asar SHA-256 `99CBEAB3…0074BF5` 与原件一致） |
| 隔离数据/环境 | `new-electron\data\electron-sunmeadow-<Tag>`、`runtime\home\<Tag>`；`GTBOX_DATA_DIR`；每轮重建最小 settings/library（仅 1 个 Sunmeadow 条目，library GameId `b4c6a973c4d3b1de6d884b4e5ff12497`） |
| 提取试验 | `new-electron\data\cli-extract`：`gtbox-cli.exe --cli extract --game <隔离游戏目录> --engine electron`，3s，12,991 条（45 JSON + 34 JS/HTML），跳过 23 个非源语言 i18n 包。注：该目录无 library.json，是工具自身 ID/临时目录；本轮真机种子为自建 `projects\b4c6a973….project.json`。 |
| 测试种子 | `tools\compat-electron-sunmeadow\seed-title-translations.project.json`（3,473,564 B；12,998 段=12,991 提取 + 7 手动；61 段带译文；Revision=2；ProviderId=`static-test-map`，无任何 Provider 请求/网络）与映射清单 `seed-title-translations.map.json` |
| 脚本 | `run-electron-sunmeadow.ps1` 新增 `-SeedProjectFrom`（把种子放进隔离 data）、`-DeepProbe -DeepProbeAt`（CDP 深度探针）、PrintWindow/CopyFromScreen 同时做 en-US 与 zh-Hans-CN OCR；`CdpProbe.cs`（只读 CDP Exchange）、`CdpDeepProbe.ps1`（Runtime/Log/Page.enable + 5 个只读 evaluate） |

新版启动命令（示例）：
```powershell
& tools\compat-electron-sunmeadow\run-electron-sunmeadow.ps1 -Mode wmclose -Tag translate-h18725 -WaitSec 25 `
  -SeedProjectFrom tools\compat-electron-sunmeadow\seed-title-translations.project.json -DeepProbe -DeepProbeAt 20 `
  -AppDirOverride E:\Downloads\DeepSeek\gtbox-compat-20261221\new-electron\app-1.87.25
```

静态测试映射（`【GT测试】` 前缀；完整清单见 `seed-title-translations.map.json`）：
- 来自提取项目（精确大小写）：`Sunmeadow Ranch`→`【GT测试】阳光牧场`；`SUNMEADOW RANCH`→`【GT测试】阳光牧场标题`；`Your farm`→`【GT测试】你的农场`；`Loading`→`【GT测试】载入中`；`Chunchunmaru Dev`→`【GT测试】春春丸开发`。
- 手动追加（提取未覆盖的欢迎页硬编码 UI）：`Continue`→`【GT测试】继续游戏`；`Support on Patreon`→`【GT测试】赞助开发者`；`Thank you for playing!`→`【GT测试】感谢游玩`；`A GAME BY CHUNCHUNMARU DEV · v0.38.2`→`【GT测试】春春丸开发 · v0.38.2版`；`Sunmeadow Ranch is made by a solo developer.`→`【GT测试】Sunmeadow Ranch 由独立开发者制作。`；`Every update, every scene and every new feature is built in my spare time.`→`【GT测试】每次更新、每个场景、每个新功能都在业余时间完成。`；`Follow the development on Patreon to see the newest updates first, and to help fund better hardware for making this game — and the ones after it.`→`【GT测试】在 Patreon 关注开发，第一时间看到更新，并帮助改善制作游戏的硬件。`

## 4. 真机结果（`docs\evidence\electron-sunmeadow\translate-h18725\`，H1.87.25，22:18:42–22:20:52 系统时钟显示 00:18–00:20）

### 4.1 启动/注入/关闭主流程
- `result.appExe = …\new-electron\app-1.87.25\GTBox.exe`；GTBox 主窗 PID 51384，UIA 点「注入运行」=true。覆盖层 `GTBox 覆盖层` t+2.0s 出现（64×44）；游戏主进程 51264（`--remote-debugging-port=55260`）+ GPU 48988 + utility 49992（network.mojom.NetworkService）+ renderer 47380 于 t+4.4s 出现；独立窗口 `Chrome_WidgetWin_1 "Sunmeadow Ranch"` rect `160,90,1600,900` client `1584×861` 可见；覆盖层跟随到 `1674,175`（64×44）。
- **统计回执**（两次 CDP 读值一致，`06-cdp.json` atSec=12.19、`06-cdp-late.json`、`06-cdp-deep.json`）：见 §1；页面 `gtboxInstalled=true`，`__gtboxDictKeys=12`，`gtboxKeys=[__gtbox,__gtboxDispose,__gtboxSetEnabled,__gtboxStats,__gtboxDict,__gtboxNorm]`，`errors=[]`。
- **DOM 译文**（`06-cdp-deep.json.structure.textNodes` 可见节点；`window.__gtbox` 注入后）：
  - `DIV.g.tx.fx-soft.cjk.lu-loc__name` → `【GT测试】阳光牧场`
  - `DIV.g.tx.fx-aa.cjk.lu-loc__sub` → `【GT测试】你的农场`
  - `DIV` → `【GT测试】春春丸开发 · v0.38.2版`
  - `DIV` → `【GT测试】阳光牧场标题`
  - `DIV` → `【GT测试】感谢游玩`
  - `DIV`（y≈315）→ `【GT测试】Sunmeadow Ranch 由独立开发者制作。Every update, every scene and every new feature is built in my spare time.`（首句译出，第二句保留英文）
  - `BUTTON` → `【GT测试】赞助开发者`
  - `BUTTON` → `【GT测试】继续游戏`
  - 另有可见 `DIV` 片段 `Follow the development on` 未译（其后为内联 `Patreon` 链接/按钮），URL `www.patreon.com/c/ChunchunmaruDev` 保持原文；界面原有中文“准备就绪/清晨”、时间 `08:00` 与按键 `N` 保持。
  - 完整 `document.body.innerText`（CDP `06-cdp-deep.json.bodyText` / `06-cdp.json` evaluate）从原文 `Sunmeadow Ranch / 准备就绪 / … / Your farm / … / Thank you for playing! … / Support on Patreon / Continue / www.patreon…` 变为 `【GT测试】阳光牧场 / 准备就绪 / 【GT测试】阳光牧场 / 【GT测试】你的农场 / 08:00 / 清晨 / N / 【GT测试】春春丸开发 · v0.38.2版 / 【GT测试】阳光牧场标题 / 【GT测试】感谢游玩 / 【GT测试】Sunmeadow Ranch 由独立开发者制作。Every update, every scene and every new feature is built in my spare time. / Follow the development on Patreon … / 【GT测试】赞助开发者 / 【GT测试】继续游戏 / www.patreon.com/c/ChunchunmaruDev`。
- **屏幕 OCR（独立窗口 1600×900，zh-Hans-CN；`03-game-t19-printwindow.ocr.zh.txt` 与 `03-game-t19-screen.ocr.zh.txt` 内容一致）**：在真实像素中识别到带标记中文行（OCR 把方括号/GT 标记读成变体，但中文正文可读）：
  - `（ 6 T 测 试 ] 春 春 丸 开 发 。 0 ． 3 ． 2 版`（BOX 659,249,286×14）
  - `〖 测 试 〗 阳 光 牧 场 标 题`（BOX 593,278,434×40）
  - `试 〗 感 谢 游 玩`（BOX 767,349,127×20）
  - `（ 测 试 〗 Sunm••dow 由 独 丷 开 发 者 制 作 。 …`（BOX 538,378,486×21，后续行保留英文）
  - `〖 釘 测 试 〕 赞 助 开 发 者`（BOX 698,541,215×22）
  - `（ 测 试 〕 继 续 游 戏`（BOX 710,607,191×22）
  - 左上角 `Sunmeadow Ranch`（窗口标题/加载角标）仍在；`www.patrean.com/c/ChunchunmaruDev`（OCR 拼读）保留。
  - 标题页像素：PrintWindow meanLuma=28.76 std=31.27 colors=123 nearWhite=0.0006；CopyFromScreen meanLuma=29.05 std=31.61 colors=139；基线（H1.87.24 空库标题页）为 26.71/26.04/89 与 27.12/26.65/111 → 画面像素随译文变化，非仅 DOM 文本。t+2/6s 加载页 en OCR 仍只有 `Sunmeadow Ranch`（Loading 字可能隐藏/动画中），此时 bodyText 已是 `【GT测试】阳光牧场…`；加载页 meanLuma≈14.7 std≈10 colors 48–52。
  - **结论**：CDP DOM 与独立窗口 OCR 双重证明带标记中文被实际绘制到屏幕；OCR 对符号/GT 标记识别有误，DOM 精确文本为准。

### 4.2 DOM / 页面结构 / React / 控制台
- **不是 React**：`#app`（`rootTag=DIV`，1 个子节点）与 `document.body` 上均无 `__react*`/`__vue*`/`__ng*` 键；`React/ReactDOM` 全局不存在；无 shadowRoot；无 iframe。`hasReact=false`。
- 页面：`app://game/game.html?campaign=sunmeadow-ranch`，`readyState=complete`，视口 `1584×861`，dpr=1；`totalElements=962`；标签计数：DIV 580、INPUT 85、SPAN 76、LINK 47、BUTTON 36、CANVAS 33、KBD 22、I 22、LABEL 14、OPTION 13、STYLE 4 等。
- 关键 DOM 根：`#app`、`#luminati-ui.lu-root.lu-root--story`（29 个子节点）、大量 `#lil-gui-name-*`（lil-gui 调试面板，多数隐藏）、`<canvas id 无>` 主画布 `1584×861` 可见（WebGL 世界）+ 其余 32 个图标/小画布（31/33 可见）。可推断为 **Three.js/WebGL 画布 + DOM/Luminati UI 混合**：脚本 `app://game/assets/game-DadOw2v6.js`（inline 0）与一个 6,122 字符内联脚本；控制台有 `THREE.WebGLProgram` 警告；资源清单含大量 Google Fonts CSS/woff2（fonts.googleapis.com / fonts.gstatic.com，游戏自身请求，本任务未主动联网/未调用 Provider）。
- **CDP 控制台/异常**（`Runtime.enable`+`Log.enable` 后监听 1.8s，`06-cdp-deep.json.events`）：
  - `Runtime.consoleAPICalled` type=info：`[Luminati] content text: zh/campaigns/sunmeadow-ranch: not in the index — stays English`（游戏自带 i18n 缺该中文内容索引，提示保留英文）。
  - `Runtime.consoleAPICalled` type=warning：`THREE.WebGLProgram: Program Info Log: C:\fakepath(513,3-49): warning X3557: loop only executes for 1 iteration(s), forcing loop to unroll …`。
  - `Runtime.exceptionThrown=0`，`Log.entryAdded=0`；`eventCounts: Runtime.consoleAPICalled=2, Runtime.executionContextCreated=2`。无 GTBox 注入报错日志（脚本静默执行，主机不收集页面 console）。
- 注意：控制台监听是附加后才启用，只代表附加后的 1.8s 窗口；不能证明此前从未有日志。`Runtime.enable` 自身可能回放已有 console 条目。

### 4.3 覆盖层 / 统计 / 字幕
- `translate-endgame`（同 H1.87.25 + 同种子，系统时钟 00:26–00:28）：真实鼠标点悬浮 GT 按钮，覆盖层从 `1674,175,64,44` 变 `1308,175,430,560`；`05-overlay-panel.uia.json` 可见文本：`GTBOX · 运行覆盖层`、`Sunmeadow Ranch-win32-x64`、`Electron 独立窗口 · CDP 附加（不改游戏文件）`、`关闭 ×`、运行/状态/修改/日志页签、**`运行时翻译：开（点击关闭）`**（rect 1330,299,116×27）、`运行时统计`、`截图`、`结束游戏`、`关闭工具栏`。对比空库轮（task-101）：`运行时翻译：无可用译文`（disabled）。
- 统计回执已由 CDP 的 `window.__gtboxStats()` 实证（§1/§4.1）；覆盖层「运行时统计」tile 点击后的 toast 未点验（底层 `StatsAsync` 即调用同一函数）。
- 字幕：运行覆盖层没有独立字幕窗口/双语字幕条；Electron 注入路径无“字幕叠加层”，只有 GTBox 悬浮工具栏（动作/状态/日志等）+ 游戏页面内 DOM 文本替换。仓库另有 `ElectronOverlayLauncher`/`ElectronI18nPack`（`MainViewModel.Overlay`、CLI `overlay --i18n`）实验性外挂 i18n 路线，未接入“注入运行”，本轮未测、未用。

### 4.4 关闭/返回（保留 task-102 修复）
- `translate-h18725`（带译文，wmclose）：`gameGoneMs=6665`、`overlayGoneMs=6665`、`mainForegroundMs=4693`；15.5s 观察结束 alive=[]、foreground=我方主窗 `0x10E0C4C`、overlay=False；再等 2s residual=[]、overlayVisible=False、main.vis=True enabled=True isForeground=True；`result.status=PASS`。退出比空库（1.7s）慢，注入后本次 6.7s 全退；无残留。
- `translate-endgame`（带译文，真实鼠标点「结束游戏」→确认框 `结束游戏进程？`，按钮 UIA 为 Pane，`WM_COMMAND IDYES` 触发）：确认后 t+0ms `aliveGame=[47032]`、`overlayVisible=False`、`fg='GTBox — 游戏翻译工作台' hwnd=0x280DD0`（主窗即回前）；`gameGoneMs=1168`（4 进程全退）、`overlayGoneMs=0`、`mainForegroundMs=0`、最终 `aliveGame=[] residual2s=[] overlay=False`。**但** t+2377ms 其他并行 agent 的 `Bastion` 窗口成为前台，15s 观察末 `mainAfter.isForeground=False`（`00:27:41 fg='Bastion'`），harness 因此标 `OBSERVED`；随后为截主窗调用 Activate 并再等 2s 时前台为我方主窗。这是并发抢焦点干扰，不是回主窗逻辑失效（t+0 已回前；无译文/译文 WM_CLOSE 轮 PASS）。无我方残留，清理后 `leftGamePids=[]`。

## 5. 未验 / 限制 / 可行改进

1. **未进入实际游玩**：未点击 `Continue`；未验世界场景/对话/选项/警告等后续文本。`#luminati-ui` 是 DOM UI，若游戏内对话文本节点键在 `__gtboxDict` 中，按标题页机制应能翻译，但**未经实证**；主 WebGL canvas `#0` 上直接绘制的地图/贴图/像素字不会被 DOM 替换影响；如游戏内仍画在 canvas 上，需对该游戏单独设计（无通用安全方案；不要硬改 WebGL）。
2. **句切分/内联标签缺口**（`RuntimeInjection.cs` p0-3，不在本轮可写作用域，未改）：
   - 标题欢迎页段落文本节点实际内容含换行：`…a solo developer. Every update, every scene and every new feature\n        is built in my spare time.`。`bySentences` 把 `\n` 当成句子分隔（脚本行 140），第二句被拆成 `Every update…new feature` 与 `is built in my spare time.` 两段，均不在词典 → 只译出第一句。若整节点原文键在词典中（`dict[norm(t)]` 整条命中）则不受此限；本轮因是手动按句映射才暴露。
   - 第 3 句在 DOM 被内联 `Patreon` 链接拆成 `Follow the development on` + 链接 + 后续片段，整句键无法匹配片段；需要片段级映射或跨内联节点的句子聚合（有 DOM 结构风险，需专项设计与回归）。
   - 可行最小修复（建议）：在 `bySentences` 不把普通换行当硬分隔，或将句子内连续空白/换行归一后再查词典；对 Electron 可在 `ElectronRuntimeSession.InjectAsync` 里为词典补充“整节点合并句”变体（不改原脚本）。但均需新一轮评审/真机回归；本轮按任务纪律未越界修改。
3. **提取器缺口**：`gtbox-cli extract --engine electron` 对 Sunmeadow 3s 抽出 12,991 条（主要来自 45 个 JSON 剧情/关卡文件；34 条 JS 只读为开发/调试字符串，如 `Dev tools are on…`、`Obtained: ${name}`），**未抽出欢迎页硬编码 UI**（`Thank you for playing!`、`Support on Patreon`、`Continue`、长段落）；`game.html` 仅抽出 `Sunmeadow Ranch`/`Loading`。因此真实“提取→翻译”流程若不补充 UI 提取或人工导入，标题/欢迎页 UI 仍会留英文；本次实际译文里有 7 条手动映射。改进 `ElectronAdapter`（扫描 game JS 内可见 UI 文案/i18n 索引）是后续工作（`ElectronAdapter.cs` 不在本轮写作用域）。
4. **游戏自带中文 i18n**：控制台 `[Luminati] content text: zh/campaigns/sunmeadow-ranch: not in the index — stays English` 说明游戏有语言机制但该语料未索引中文；标题页已有部分原生中文（准备就绪/清晨），与 GTBox 运行时替换混杂。未验证游戏内语言设置/切语言后的行为；未改游戏文件/i18n 包。
5. **未验按钮/功能**：覆盖层「运行时翻译」关闭/再开启（`__gtboxSetEnabled(false/true)` 还原原文并重译）、「运行时统计」tile 点击 toast、「截图」按钮保存路径、「关闭工具栏」带译文轮、独立字幕/外挂 `overlay --i18n`。本轮只验证了翻译自动注入、DOM/OCR 实际显示、统计回执、面板显示“运行时翻译：开”，以及 WM_CLOSE/结束游戏的进程与主窗返回。
6. **测试译文非真实翻译**：全部 `【GT测试】` 标记，只为验证管道；不代表翻译质量/语言覆盖。无 Provider/无外网请求由本任务发起；游戏自身资源清单含 Google Fonts 等 URL，测试机或有缓存/外网访问，不作“游戏零网络”声明。
7. **OCR 限制**：zh-Hans-CN OCR 把 `【GT测试】` 的括号/`GT` 标记读成 `（6T测试]`、`〖測試〗`、`〖釘测試〕` 等，中文正文可辨；`www.patreon…` 识别为 `patrean`。因此“带标记”的严格证据以 CDP DOM 精确文本 + 结果截图像素变化/OCR 组合为准，不单凭 OCR 逐字。
8. **并发与隔离**：其他 agent 同时跑 H/样本，`translate-endgame` 末段被 `Bastion` 抢前台（见 §4.4）；`translate-h18725` 在动作前均断言我方游戏窗口为前台、WM_CLOSE 轮 PASS 为准。Electron 忽略隔离 APPDATA，自用 `C:\Users\Administrator\AppData\Roaming\Sunmeadow Ranch`（旧已知）；未删除/改动它，未触碰原件/H `data`。
9. **日志显示名小问题**：旧一轮脚本日志把版本写死为“GTBox 1.87.24 隔离启动”，实际本轮 `result.appExe`/`build-info.json` 均为 `app-1.87.25`（1.87.25）；脚本已改为读取 `build-info.json` 显示真实版本（未重跑，仅日志显示更正）。
10. **未跑 selftest**：本轮未跑 `--selftest`/`--electronhosttest`，仅真机 H1.87.25 隔离副本 + 既有单测基线（1440/1440）未动代码；本轮未新增 C# 源码断言。

## 6. 证据索引
- 主证据（H1.87.25 + 测试译文）：`docs\evidence\electron-sunmeadow\translate-h18725\`
  - `timeline.txt`、`result.json`（`status=PASS`、`appExe=app-1.87.25`）
  - `06-cdp.json`、`06-cdp-late.json`（含 `bodyText` 标记中文/统计回执）
  - `06-cdp-deep.json`（结构/DOM/React/globals/console/events/stats；`summary` 字段）
  - `03-game-t02/06/12/19-printwindow.png`、`03-game-t06/19-screen.png` 与同名 `.ocr.txt`（en-US）、`.ocr.zh.txt`（zh-Hans-CN）
  - `04-before.*`、`07-after.*`、`00-main.*`、`data-logs\gtbox-*.log`
- 覆盖层/结束游戏（带译文）：`docs\evidence\electron-sunmeadow\translate-endgame\`：`05-overlay-panel.uia.json`（`运行时翻译：开（点击关闭）`）、`05-overlay-panel-printwindow.png`/`-screen.png`、`05-confirm-dialog.json/.png`、`timeline.txt`、`result.json`。
- 工具/种子：`tools\compat-electron-sunmeadow\run-electron-sunmeadow.ps1`、`CdpProbe.cs`、`CdpDeepProbe.ps1`、`seed-title-translations.project.json`、`seed-title-translations.map.json`、`last-translate-h18725.log`、`last-translate-endgame.log`、`README.md`。
- 提取试验：`new-electron\data\cli-extract\projects\b4c6a973c4d3b1de6d884b4e5ff12497.project.json`（12,991 段原文）与 `cli-extract\logs\gtbox-20261221.log`。
- 对照（task-101/round2，空库与关闭修复）：`docs\evidence\electron-sunmeadow\{wmclose,wmclose-fix,endgame-fix,overlay-toolbar-fix}\` 与 `docs\evidence\electron-sunmeadow-2026-12-21.md`。
- 代码事实引用（未修改）：`src\GTBox.App\ElectronHostController.cs`、`src\GTBox.App\MainViewModel.Runtime.cs`、`src\GTBox.Core\Runtime\ElectronRuntimeSession.cs`、`RuntimeInjection.cs`、`RuntimeDictionary.cs`、`RuntimeHostPlanner.cs`、`src\GTBox.Core\Engines\ElectronAdapter.cs`、`src\GTBox.Core\Overlay\ElectronOverlayLauncher.cs`/`ElectronI18nPack.cs`。
