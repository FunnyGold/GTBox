# 新导入 Unity 与 RPG Maker MV/MZ 真机兼容性 triage（2026-12-21，task-86）

> 范围：只写 `tools/compat-new-unity-rpg/` 与本报告；未改产品源码/版本、未 commit/push/Release/签名、未改游戏原件、未碰 H 真实数据、未联网。
> 被测 H：真实安装版 `H:\Game\Other\GTBox\GTBox.exe`，`FileVersion=1.87.22.0`，`ProductVersion=1.87.22+b6991bd6d949c358149ad663421358d80890a123`，SHA-256 `C1F7AB8FD79CF983AE9ADF43D1445FAABE19C643D1A34BEDC2E33C7A04F64DDF`（每次运行由 `run-gui.ps1` 复核进程路径与哈希，`00-runtime-process.json` 可证）。
> 隔离：16 个样本完整只读复制到 `tools/compat-new-unity-rpg/games/<key>/`；每个样本独立 `GTBOX_DATA_DIR=data/<key>-h18722`、独立 `home/<key>-.../{APPDATA,LOCALAPPDATA,TEMP,TMP,USERPROFILE}`；运行后仅清理本工具目录内的游戏副本进程。所有原始证据在 `tools/compat-new-unity-rpg/evidence/`，复现脚本在 `tools/compat-new-unity-rpg/`。

## 0. 结论摘要

| 编号 | 游戏（库 key/标题） | 引擎/结构（实测） | 裸 NW.js / Unity 直启 | H 1.87.22 UIA「注入运行」 | 判定 |
|---|---|---|---|---|---|
| 1 | `abyssal` `[RPG.官中] Abyssal_Erosion_v0.2.4` | MZ；根 `index.html`+`package.json`；库选 `nw.exe`(2MB)，另有 `深淵の侵蝕.exe`(2.5MB) | 正常，慢：冷启动窗口约 24s、暖启动 ~53s 出标题（OCR 深渊侵蚀/开始游戏/按任意键继续，luma 28.88/200 色） | 点后 45.5s 仍黑（luma 9.77/dark .9352/47 色，仅宿主标题）；91.1s 标题正常（luma 32.2/264 色，OCR 标题+开始游戏+按任意键继续）；关闭返回 463ms、无残留 | ✅ 可运行（慢加载，非黑屏 P0）；库选 `nw.exe` 不是加载失败原因 |
| 2 | `princess` `[RPG.AI汉化] 连公主大人也能做到` | MZ；根 `Game.exe`/`index.html`；含 `MTool/`、`お姫さまにもできるNTR計画.json`；固有画面 1200x960 | 正常，慢：约 49s 出亮色标题画面（luma 168.21/1744 色）；30s 前为白窗→暗底 logo 启动图 | 56.2s 亮色标题画面（luma 168.71/1652 色，与裸启一致）；关闭返回 448ms、无残留；**H 画面上下各裁约 69px（见 §2）** | ✅ 可运行；⚠️ H 画面纵向裁切 138/960≈14.4% |
| 3 | `goddess` `This goddess corrupted our horny world 0.3` | MZ；根 `index.html`；固有 1280x720 | 正常：5.8s 白窗→9.9s 黑→18.1s 18+ WARNING→30.5s 标题(luma 174.73/1828 色) | 36.6s 标题（luma 158.25/1757 色，OCR 标题/Options/Language: English/CLICK TO SUPPORT）；关闭 615ms、无残留；画面等比缩到 1264x711 | ✅ 通过（trace 有非致命 `applyFontFace is not defined`，标题仍渲染） |
| 4 | `milkmaid` `The_MilkmaidV0.9.1.6` | MZ；根 `index.html`；`package.json window=5000x2880`，`data/System.json` 固有 1250x720 | 正常：9.4s 亮色标题（luma 122.8/555 色）→30.2s luma 161.47/973 色；实测窗口被系统钳到 1920x1080（client 1904x1072，1.776），未超出屏幕 | 36.3s 亮画面（luma 153.94/622 色，OCR 空与裸启一致）；关闭 482ms、无残留；H 截图内容满铺 1264x822(1.538)，是否非等比拉伸**待目视**（§2.4） | ✅ 可运行；⚠️ 比例待目视 |
| 5 | `whispers` `[RPG] Whispers of the Dark Elf Ch.1` | MZ；多层目录（工具内扁平副本保留原层级文件），根 `index.html`；固有 816x624 | 正常：8.3s 白窗→11.8s 黑→18.5s 标题菜单 OCR `New Game Continue Options`（luma 149.83/1198 色） | 36.8s 标题菜单（luma 83.7/936 色，OCR 标题+New Game Continue Options）；关闭：宿主 741ms 消失、样本记录主窗已在前台；最终标注 False 系并发 Byte 应用抢前台（§5）；无残留；H 画布原生 816x624 居中不放大（左右各 224px 黑边） | ✅ 可运行；P2 可用但画面偏小 |
| 6 | `garden` `[VN] The Garden of Glass v1.02` | MZ；嵌套 `The Garden of Glass\Game.exe`；根 `index.html`；固有 1280x720 | 正常，慢：30s 仍黑底 `The Garden of Glass LOADING`（luma 4.27/30 色）；~51s 出标题菜单（luma 108.19/1424 色，OCR NEW GAME/CONTINUE/LOAD/OPTION） | 76.0s 标题菜单（luma 101.92/1383 色，OCR NEW GAME/CONTINUE/LOAD/OPTION）；关闭返回 556ms、无残留；原生 1280x720 居中，左右各裁约 8px（1.25%） | ✅ 可运行（慢加载）；轻微 8px 横向裁切 |
| 7 | `ntrhunter` `[RPG.官中] NTR_Hunter-1.4.0` | MZ；嵌套 `NTR Hunter-1.4.0\Game.exe`；根 `index.html`；`Game.exe` 2.3MB + `chromedriver.exe/nwjc.exe/greenworks.js`；固有 1280x720 | 正常，慢：第一次 33.4s 才出大窗且近白空白；暖启长等 49.1s 出标题菜单 OCR `NTR Hunter: Hisako's Secret … New Game Continue Options Quit Game`（luma 105.84/967 色） | **71.2s 仍黑屏 MZ 报错页**：luma 9.85/dark .9378/46 色，OCR 仅宿主标题+`ReferenceError process is not defined`；trace 16:52:19.441 明确 `ReferenceError: process is not defined at SceneManager.initialize (.../NekoGakuen_SteamworksAPI.js:3596:13)`；关闭返回 531ms、无残留 | ❌ **P0（H 专属打不开/黑屏）**，见 §1 |
| 8 | `lioras` `lioras-price-of-dignity-windows-0-9-0-public` | MZ；嵌套 `lioras-price-of-dignity-windows\Game.exe`；固有 1280x720 | 正常：7.9s 黑启动→11.7s 标题 logo（luma 54.49/168 色）→30.7s 亮画面（luma 75.62/1689 色） | 33.8s 画面（luma 72.29/1570 色，OCR `liora's price of dignity ... 0.9.0`）；关闭返回 437ms、无残留；左右各裁约 8px | ✅ 通过（轻微 8px 裁切） |
| 9 | `anamnesis` `NTR_fates_Anamnesis_v0.5.5_v3` | MZ；`Anamnesis\Game.exe`；固有 816x624 | 正常：18.5s 窗出现，22–30s 标题菜单 OCR `Anamnesis NTR Fates New Game Continue Options`（luma 11.06/424 色，暗主题） | 34.5s 同款深色标题菜单（luma 13.93/268 色，OCR 同）；关闭返回 423ms、无残留；原生 816x624 居中不放大 | ✅ 通过（P2 画面偏小） |
| 10 | `pokebreeder` `pokebreeder-update1-windows` | MZ；`PokeBreeder\PokeBreeder.exe`（库选非标准名）；固有 1200x624；`js/plugins/MB_CurrentDemo.js:13` 在非 NW 时启用 `_defaultStretchMode=true` | 正常：5.1s 开始画面→18.6s 亮屏→30.8s 标题/PRESS START（luma 93.02/2552 色） | 33.5s 标题（luma 93.33/2192 色，OCR PokeBreeder/PRESS START/Patreon/Discord）；关闭返回 458ms、无残留；H 中按游戏自身逻辑等比缩到 1264x657、上下为游戏 body 青绿背景，无拉伸 | ✅ 通过 |
| 11 | `rj01534777` `RJ01534777-An_NTR_Plan_Even_a_Princess_Can_Pull_Off` | MZ；`Game\Game.exe`（库标题仅 `Game`）；固有 1200x960 | 正常，慢：7s 白窗→10–18s 暗底 logo→30.5s 标题菜单（luma 136.15/1628 色，OCR New Game/Continue/Options） | 33.2s 标题菜单（luma 137.28/1490 色，OCR New Game/Continue/Options）；关闭返回 439ms、无残留；与连公主同源，H 上下各裁约 69px | ✅ 可运行；⚠️ H 纵向裁切 14.4% |
| 12 | `elf` `[RPG] Elf of Hypnolust ver2.0` | MV；`www/index.html`+`www/data`；库识别 `mv` | 正常：3.7s 起始 816x624 窗→6.9s 调整为 1152x720/client 1.600→9.7s 标题菜单（luma 60.15/2042 色，OCR New Game Continue Options） | 29.2s 标题菜单（luma 55.38/1864 色，OCR 同）；关闭返回 415ms、无残留 | ✅ 通过 |
| 13 | `rabbits` `[RPG] Naughty Tales of Rabbits - A cuckold RPG` | MV；`www/index.html`；client 816x624(1.308) | 正常：6.8s 窗→11.0s 标题菜单（luma 107.62/2120 色，OCR New Game Continue Options） | 29.3s 标题菜单（luma 62.22/1534 色，OCR 同）；关闭返回 447ms、无残留 | ✅ 通过 |
| 14 | `familylegacy` `[RPG] Family_Legacy_DLC` | MV；`Family Legacy\Game.exe`；`www/index.html` | 正常，慢：3.9s 窗 816x624→7.5s 调为 1280x720；30.9s 仍为品牌启动画（luma 55.28/269 色，OCR 空） | 29.2s 已到标题菜单（luma 56.15/300 色，OCR `Family Legacy ... New Game Continue Options`）；关闭返回 426ms、无残留 | ✅ 通过（H 反而更快到菜单；裸启 30s 仍在启动画） |
| 15 | `bastion` `Bastion v6d - Win` | Unity **2021.3.13f1 Mono**；有 `Bastion_Data/Managed/Assembly-CSharp.dll`(117KB)、`MonoBleedingEdge/`；无 `GameAssembly.dll`；无 BepInEx/XUnity/doorstop | 正常：6.8s Unity 启动图→10.2s 起 18+ 成人警告页（OCR `Attention. This game is intended FOR ADULTS ONLY! ...`，luma 33.66/61 色，全屏 1920x1080 client 1.778），等待用户点击，非卡死 | 宿主内嵌运行：`UnityWndClass` 子窗 rect `328,195,1264,711`(16:9)，`embedded=true`，进程 `Bastion.exe`+`UnityCrashHandler64.exe`；32.6s 截图见警告页全文（luma 66.39/91 色）；关闭宿主：游戏进程 1308ms 退、宿主 1308ms 消失、主窗回前 1308ms、残留 0；未装任何 BepInEx/winhttp/doorstop，无运行时翻译 | ✅ 启动/嵌入/关闭通过；⚠️ 翻译链路未启用（无 XUnity） |
| 16 | `gals` `GALs_Naughty_Room_v1.1.0` | Unity **6000.0.71f1 IL2CPP**；`GameAssembly.dll`+`il2cpp_data`，无 Mono/无 Assembly-CSharp.dll/BepInEx/XUnity | 正常：5.7s Unity 启动图(802x749)→9.7s 亮画面→12.7s 调为 960x540 client 1.778→30.3s 标题/语言选择（luma 216.79/208 色，OCR `GALs Naughty Room ... 简体中文`） | 宿主内嵌：`UnityWndClass` 子窗 `328,195,1264,711`(16:9)，`embedded=true`，进程 `GALs Naughty Room.exe`+`UnityCrashHandler64.exe`；38.5s 截图见游戏画面（luma 229.86/185 色，OCR 含 `简体中文`，白底/高亮）；关闭：游戏 403ms 退、宿主 1247ms 消失、主窗回前 1247ms、残留 0；未安装 IL2CPP/BepInEx，无运行时翻译 | ✅ 启动/嵌入/关闭通过；⚠️ IL2CPP 翻译链未验 |

（OCR 为 Windows `zh-Hans-CN`/`en-US` 识别结果，游戏美术字/日文/中文可能被误识为乱码，文中仅摘可辨部分；所有 luma/dark/colors 来自 `WinProbe.Stats` 对截图的采样统计。）

## 1. P0 确认：NTR Hunter 在 H 内置 MZ 宿主黑屏 `ReferenceError: process is not defined`

### 1.1 复现步骤（真实 H 1.87.22，隔离副本）
1. 将 `E:\Other\Game\F95Zon\RPG\[RPG.官中] NTR_Hunter-1.4.0` 完整复制到 `tools/compat-new-unity-rpg/games/ntrhunter`（只读源，不改原件）。
2. 用隔离数据启动 H 安装版并加载仅含该游戏的 library（`run-gui.ps1 -Key ntrhunter -ObserveAfterHostSec 70 -WaitSec 95` 自动完成：构造 `settings.json`/`library.json`、设置 `GTBOX_DATA_DIR`、`GTBOX_HOSTTEST_SHOT=<ev>\hosttrace`、`APPDATA/TEMP` 隔离）。
3. 主窗出现后 UIA 点击「注入运行」。
4. 结果：宿主窗 `GTBox · NTR Hunter-1.4.0` 在 t+0.90s 出现（rect `320,110,1280,860`，WebView 子窗 1264x822）。等待 70s 后截图仍黑底，仅中间一小块 MZ 错误文字；OCR `ReferenceError process is not defined`。关闭宿主正常返回。

### 1.2 直接证据
- 结果与几何：`evidence/ntrhunter-h18722/result.json`、`03-observed.geometry.json`、`timeline.txt`
- 黑屏截图：`evidence/ntrhunter-h18722/03-observed.png`（1280x860，luma 9.85，darkRatio 0.9378，distinctColors 46，nearWhite 0.0004）
- OCR 原文：`evidence/ntrhunter-h18722/03-observed.zh.ocr.txt`（`0 NTR Hunter•I.4.O ReferenceError process is not defined`）
- H 内置宿主 Trace（由 `GTBOX_HOSTTEST_SHOT` 输出）：`evidence/ntrhunter-h18722/hosttrace.live`
  ```text
  [16:52:12.211] InitAsync 开始
  [16:52:13.439] 导航开始：重置注入状态
  [16:52:17.912] 导航完成 success=True
  [16:52:19.441] [console] {"args":[{"type":"string","value":"ReferenceError: process is not defined\n    at SceneManager.initialize (http://127.0.0.1:51931/js/plugins/NekoGakuen_SteamworksAPI.js:3596:13)\n    at SceneManager.run (http://127.0.0.1:51931/js/rmmz_managers.js:1918:14)\n    at Main.onEffekseerLoad (http://127.0.0.1:51931/js/main.js:150:22)\n ..."} ...
  [16:52:19.462] 延迟结束，准备注入
  [16:52:19.468] InjectAsync 进入，词典 0，代次 2
  [16:52:19.489] 读取注入回执失败：页面没有返回注入状态（__gtboxStats 不存在或尚未完成注入）
  ```
  宿主页面导航成功（本地静态服务 `127.0.0.1:51931`），故障发生在游戏自己的 `SceneManager.initialize`，不是 H 注入脚本抛错；后续注入失败只是因为页面已经崩溃，没有 `__gtboxStats`。
- 游戏代码定位（隔离副本只读检查）：`games/ntrhunter/js/plugins/NekoGakuen_SteamworksAPI.js` 共 4236 行，是 NW.js/Greenworks/Steamworks 集成插件：
  - L3596（覆盖的 `SceneManager.initialize`，在 `SteamworksAPIManager.initialize()` 之后第一行）：`if (process.env.USERNAME == 'steamuser' && ... ) { Graphics._requestFullScreen(); }`
  - L3604（覆盖的 `SceneManager.updateScene`）：再次直接读 `process.env.USERNAME`；L3004/3006/3235/3240 也有 `process.env.USERNAME`。
  - L2762：`this.greenworksCore = require('./greenworks')`（包裹在 `if (typeof require === 'function')` + try/catch 内）；L3203 `const fs = require('fs')`；L3059/3400/3411 等 `require('nw.gui').Shell.openExternal(...)`。
- 裸启动对照（同一隔离副本，不经过 H）：`evidence/ntrhunter-barelong/result.json`、`03-cap1-t49s.png`、`03-cap1-t49s.zh.ocr.txt`
  - NW.js 自带 Node 环境，t+49.14s 截图 luma 105.84/dark 0.01/967 色，OCR `NTR Hunter: Hisako's Secret (v.1.4.0) (Steam Version) New Game Continue Options Quit Game`；窗口 `NTR Hunter: Hisako's Secret (v.1.4.0) (Steam Version)` rect `312,160,1296,759` client 1280x751。短等 33.4s 截图尚为白窗（`evidence/ntrhunter-bare/03-a-early.png`，luma 248.33/12 色），说明裸启只是慢，不是失败。

### 1.3 根因（静态代码 + 运行 trace 闭环）
- `src/GTBox.Core/Runtime/RuntimeHostPlanner.cs` 的 `Plan(game)`：`case "mv": case "mz":` 一律返回 `RuntimeHostMode.StaticHttp`（`FindWebRoot` 在 `RootDir\www`、`RootDir`、exe 同目录找 `index.html`），**不看 ExePath 是否为 NW.js 可执行文件，也不启动它**。
- `src/GTBox.App/RuntimeHostWindow.xaml.cs` 的 `InitAsync`：起 `LocalHttpServer`，用 `CoreWebView2Environment.CreateAsync` + `CoreWebView2.Navigate(url)` 在 **WebView2（纯浏览器上下文）** 里加载页面。该上下文没有 Node.js 的全局 `process`、`require`、`nw`。
- `NekoGakuen_SteamworksAPI.js` 对 `require` 有 `typeof require === 'function'` 防护，真正无防护的启动必经语句是 `process.env.USERNAME`（L3596），在页面启动阶段（`Main.onEffekseerLoad → SceneManager.run → SceneManager.initialize`）即抛未捕获 `ReferenceError`，RMMZ 场景未创建，停在错误页；因此 H 的 70s 截图始终黑屏。这是**产品宿主环境与 NW.js 专属 MZ 插件不兼容**造成的真实 P0，不是游戏文件坏/加载慢/路径错。
- 佐证：同批其他 13 个 MZ/MV 页面 trace 无任何 `ReferenceError/TypeError`，均正常出画面；说明问题由游戏插件的 NW.js 依赖触发，但触发条件是 H 对 MZ 的统一内置浏览器宿主策略。

### 1.4 修复建议（给主代理集成，按性价比排序）
1. **MZ/MV 文档创建最早阶段注入最小 Node/NW 兼容垫片**（`CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync`，必须在游戏脚本之前）：
   ```js
   if (typeof window.process !== 'object') {
     window.process = {
       env: { USERNAME: '' }, platform: 'win32', arch: 'x64', type: 'renderer',
       versions: {}, argv: [], execPath: '', cwd: function () { return ''; },
       nextTick: function (fn) { var a = [].slice.call(arguments, 1); Promise.resolve().then(function(){ fn.apply(null, a); }); }
     };
   }
   ```
   - 仅补 `process`，**不要把 `require` 伪造成函数**：这样 `Utils.isNwjs()`（`typeof require === "function" && typeof process === "object"`）仍为 false，游戏走浏览器分支；`NekoGakuen_SteamworksAPI.js` 的 `SteamworksAPIManager.initialize()` 因 `typeof require !== 'function'` 直接跳过 greenworks，`SceneManager.initialize` 中 `process.env.USERNAME == 'steamuser'` 为 false，可继续走正常浏览器路径。
   - 建议把垫片做成「仅当页面/插件疑似 NW 依赖时启用」，或全局但保持 `require` 不存在，避免改变正常 H5 游戏的 `Utils.isNwjs()` 分支。
2. **预扫描 + 原生 NW 回退（对真正依赖 `require('fs')`/`nw.gui` 做游戏逻辑的作品）**：在 MZ/MV 运行前扫描 `js/plugins/*.js`（及 `js/*.js`，排除 `rmmz_*`/库）是否命中 `process.env`、`require(`、`nw.`、`greenworks`；命中时可在主窗提示「该游戏用到 NW.js 专属能力，宿主内可能不兼容」，并优先用游戏自带 `ExePath`（或 `RootDir` 下的 `Game.exe`/非 `nw.exe` 启动器）以独立窗口/CDP 方式运行；或在 H 内置宿主 trace/控制台出现 `ReferenceError: process is not defined` 时自动弹窗/降级到原生启动。
   - 注意 NTR Hunter 的 `Game.exe` 是 2.3MB 的定制 NW 可执行文件（不是标准 2MB `nw.exe`），`greenworks.js`/`chromedriver.exe`/`nwjc.exe` 在根目录；用 `Game.exe` 启动是裸启验证可行的路径。
   - 仅补 `process` 对 NTR Hunter 预计可让初始化过关并进入标题，但游戏内点击 Steam 链接/成就等调用 `require('nw.gui')`/greenworks 的功能仍可能降级或报错；若要完整功能需走真实 NW.js。
3. **验收用例**：给 `tools/compat-new-unity-rpg/run-gui.ps1` 加 `-AppExe <新构建 GTBox.exe>` 后跑 `-Key ntrhunter -ObserveAfterHostSec 75`，期望 `03-observed.png` 为亮色标题菜单、OCR 含 `New Game/Continue/Options/Quit Game`、`hosttrace.live` 无 `ReferenceError`。回归用同一命令跑 `abyssal`（仍能出标题）与 `garden`（不受垫片影响）。

## 2. H 内置 MZ 宿主画面适配（P1，已量化）

### 2.1 宿主与设计比例
- H 宿主顶层窗固定 rect `320,110,1280,860`；WebView 内容子窗 `Static/Chrome_WidgetWin_0` rect `328,140,1264,822`（16:9 为 1264x711，宿主视口偏高了 111px，比例 1.538）。
- RMMZ 在浏览器环境默认 `Graphics._defaultStretchMode()` = `Utils.isNwjs() || Utils.isMobileDevice()` = false（`Utils.isNwjs` 需要 `require` 为函数且 `process` 为对象，WebView2 中为 false），所以未自带适配的 MZ 游戏把 canvas 按 `data/System.json` 的 `advanced.screenWidth×screenHeight` 原生尺寸居中显示，**不缩放**；另一些游戏自身插件/样式会缩放适配。是否裁切取决于游戏固有分辨率与是否自带缩放。

### 2.2 实测各游戏在 H 的可见画面边界（`03-observed.png` 逐行/逐列亮度 + 纯色边检测）
| 游戏 | 固有 screen（System.json） | H 截图实测内容区域（视图区 x=8..1271,y=30..841） | 结论 |
|---|---|---|---|
| 连公主 `princess` | 1200x960 (1.25) | 亮画面列 x=40..1239（正好 1200px），行 y=30..841 占满 812px；左右黑边各 32px | 原生 1200x960 居中，**上下各裁约 69px，共 138px≈14.4%**；标题/菜单中央仍可见（OCR 可辨 New Game/Continue/Options） |
| `rj01534777` | 1200x960 | 同上（与连公主同源） | 同上，**纵向裁切 14.4%** |
| `garden` | 1280x720 | 亮画面行 y=81..800（720px，顶黑边 51px），列满宽 1264px | 原生 1280x720 居中，**左右各裁约 8px（1.25%）**，轻微 |
| `lioras` | 1280x720 | 行 y=81..800（720px），列满宽 1264px | 同上，轻微 8px 裁切 |
| `abyssal` | 1600x900 | 非黑画面带 y=86..797（约 712px）×全宽 1264px，顶/底纯黑边 | 画面被等比缩到 **1264x711(16:9)**，比例正确，无裁切（深色主题） |
| `goddess` | 1280x720 | 亮画面行 y=86..797（约 712px，上下纯黑边），列满宽 1264px | 等比缩到 1264x711，比例正确（游戏自身 canvas 适配） |
| `whispers` | 816x624 | 亮画面行 y=129..752（624px，上 99/下约 90px 黑边），列 x=232..1047（816px，左右各 224px 黑边） | 原生 816x624 居中，不放大、无裁切；可读但四周大黑边（P2 体验） |
| `anamnesis` | 816x624 | 标题菜单只占中央，与原生 816x624 居中一致；luma 13.93/268 色 | 原生居中不放大（P2 体验），无裁切 |
| `pokebreeder` | 1200x624 | 上下 y≈32..100 与 780..835 为恒定青绿 body 背景 (23,52,55)，画面在中间等比缩放区 | 游戏 `MB_CurrentDemo.js:13` 自己在非 NW 启用 stretch，H 中 canvas 等比缩到约 1264x657，**正确无拉伸** |
| `milkmaid` | 1250x720 | 截图 y=32..845 与 x 全宽均是彩色画面/渐变，无可辨纯色黑边；内容满铺 1264x822(1.538) | H 中画面/背景满铺视口；**无法用像素区分是 canvas 被非等比拉伸还是游戏自绘满屏背景，无视觉模型未目视定论**，列入待目视 |
| `ntrhunter` | 1280x720 | 仅中央 22 行×约 136px 的错误文字 | P0 崩溃，无正常画面可比 |

### 2.3 根因与建议
- 根因候选：H 的 MZ 宿主是 WebView2 浏览器壳，未模拟 NW.js 窗口的自动适应；视口 1264x822 与游戏固有分辨率不一致，而 MZ 默认只在 NW.js 下开启 stretch。对系统原生 canvas 大于/不同于视口的作品就会裁切或缩小，4:3/3:2 比例（1200x960、816x624）尤其明显。
- 建议：
  1. 加载前读取 `data/System.json` 的 `advanced.screenWidth/screenHeight`；对 MZ/MV 页面文档创建时注入等比 contain 适配（例如 `Graphics._stretchEnabled=true` 或 CSS/缩放：`scale=min(viewportW/gameW, viewportH/gameH)`，水平/垂直居中），使任何固有分辨率都完整可见且不变形。注意对已自带适配的 Abyssal/Goddess/PokeBreeder 不要二次拉伸（以其运行后 canvas 实际尺寸为准或只对原生超出视口的 canvas 应用 CSS `max-width:100%; max-height:100%; width:auto; height:auto;` 之类的等比 contain）。
  2. 或将 MZ 宿主内容区设为按游戏固有比例的视口（如 1264x711 给 16:9，1027x822 给 1200x960 的 5:4，1075x822 给 816x624 的 3:2）；可选把较小分辨率等比放大到填满视口（改善 Whispers/Anamnesis 偏小）。
  3. 验收：H 中连公主/RJ 的截图上下不得再有裁切（应出现 1027x822 左右留黑边、高度完整）；Garden/Lioras 应完整 1264x711；Abyssal/Goddess 保持完整 16:9；PokeBreeder 保持正确。

### 2.4 Milkmaid 待目视说明
- 裸启 1920x1080 满屏亮画面、H 1264x822 满铺亮画面；`package.json window=5000x2880` 并未在裸启产生 5000x2880 窗口（NW 被系统钳到 1920x1080），不是超窗缺陷。
- H 中满铺可能是游戏自带的 HTML/CSS 背景/缩放插件所致；无视觉模型，本轮不能确认「人物/字体是否被非等比拉宽」。建议人工在 H 中打开 Milkmaid 与裸启对比圆形/人物比例。

## 3. 慢加载（非 P0）：裸 NW.js 与 H 内置宿主的首画面时间

### 3.1 裸 NW.js 长等复测（`*-barelong`；轮询含 `Get-CimInstance` 约 1s/轮，时间 ±1s）
| 游戏 | 冷/短等 30–34s 时 | 长等首次捕捉到可读画面 | 证据 |
|---|---|---|---|
| `abyssal` | 冷启 23.7s 才出窗且到 34s 全黑（luma 2.42/dark .9373/31 色）；暖启短等 0–34s 仍黑 | **t+53.55s** 标题画面，luma 28.88/dark .1647/200 色，OCR `深渊侵蚀…开始游戏 按任意键继续`；窗口标题 0.02s `暗黑深渊`→4.59s `深渊侵蚀`→10.79s `深渊侵蚀 v0.2.4 - Alpha` | `evidence/abyssal-bare/`、`abyssal-barelong/result.json`、`03-cap1-t54s.png` |
| `princess` | 12.7–18.4s 纯白空白(luma 249.38/14 色)；22.2–30.5s 暗底只有 logo（luma 2.06/22 色） | **t+49.03s** 亮色标题画面（luma 168.21/1744 色） | `princess-bare/`、`princess-barelong/03-cap1-t49s.png` |
| `garden` | 5.4–30.2s 黑底 `The Garden of Glass LOADING`（luma 4.27/30 色） | **t+50.82s** 标题菜单（luma 108.19/1424 色，OCR NEW GAME/CONTINUE/LOAD/OPTION） | `garden-bare/`、`garden-barelong/03-cap1-t51s.png` |
| `ntrhunter` | 短等 33.4s 才出大窗且近白空白(luma 248.33/12 色)；暖启 2.6s 出窗 | **t+49.14s** 标题菜单（luma 105.84/967 色，OCR New Game/Continue/Options/Quit Game） | `ntrhunter-bare/`、`ntrhunter-barelong/03-cap1-t49s.png` |

其他 MZ/MV：`goddess` 18.1s 出 18+ WARNING、30.5s 标题；`milkmaid` 9.4s 亮画面；`whispers` 18.5s 标题菜单；`lioras` 11.7s 标题 logo、30.7s 亮画面；`anamnesis` 18.5s 窗、26s 标题菜单；`pokebreeder` 30.8s 标题/PRESS START；`rj01534777` 30.5s 标题菜单；`elf` 9.7s 菜单；`rabbits` 11.0s 菜单；`familylegacy` 裸 30.9s 仍在启动画（H 29.2s 已到菜单）。

### 3.2 H 内置宿主观察时间点（闭区间：此前/当时状态 → 观察到正常画面）
- `abyssal`：第一次单独运行（observe 38s）点后 45.5s 截图仍黑（luma 9.77/dark .9352/47 色）；长等运行（observe 90s）在 **91.1s** 见标题画面（luma 32.2/264 色，OCR 标题+开始游戏+按任意键继续）。故 H 首画面时间在 (45.5s, 91.1s] 之间（冷 WebView2 缓存每次新建，可能比裸启暖加载慢）。不是永久黑屏。
- `princess`：56.2s 已亮画面（luma 168.71/1652 色，与裸启 49s 的亮标题一致），首画面 ≤56.2s。
- `garden`：76.0s 已到标题菜单（luma 101.92/1383 色，OCR NEW GAME/CONTINUE/LOAD/OPTION），首画面 ≤76.0s。
- 其余 10 个正常 MZ/MV H 在 29.2–36.8s 截图均已见标题/菜单或亮色启动后的游戏画面。
- 结论：这四个「慢游戏」在 H 中只是加载时间长（MZ 大资源+Effekseer WASM+插件初始化+WebView2 冷启动），**没有证据表明 H 对它们有加载超时或挂死**；关闭均正常。

## 4. Unity（Bastion / GALs）专项

### 4.1 引擎判定（只读原件/副本）
- `Bastion v6d - Win`：`Bastion.exe` 版本 `2021.3.13.10386776 / 2021.3.13f1`；`Bastion_Data/Managed/Assembly-CSharp.dll` 117,760 字节；`MonoBleedingEdge/` 存在；无 `GameAssembly.dll` → **Mono 后端**。
- `GALs_Naughty_Room_v1.1.0`：`GALs Naughty Room.exe` 版本 `6000.0.71.9468866 / 6000.0.71f1`；`GameAssembly.dll` 存在、`GALs Naughty Room_Data/il2cpp_data/`、`data.unity3d` 692MB；无 MonoBleedingEdge/Managed → **IL2CPP 后端**。
- 两个副本测试前后均无 `BepInEx/`、`winhttp.dll`、`doorstop_config.ini`；H 本轮隔离 settings `AllowIl2CppAutoInstall=false; InstallRuntimePlugin=false`，未自动安装任何加载器。

### 4.2 裸启动
- Bastion：`evidence/bastion-bare/`（`result.json`、`03-a-early.png` Unity 启动图 luma 32.48/31 色；`03-b-mid.png`/`c-late`/`d-final` 18+ 文字页 luma 33.66/61 色，OCR 完整 `Attention. This game is intended FOR ADULTS ONLY!...`）。窗口 `Bastion` rect 0,0,1920,1080，client 1920x1080 比例 1.778；进程仅 `Bastion.exe`+`UnityCrashHandler64.exe`。停在成人警告页等待用户点击，属需交互，不是卡死。
- GALs：`evidence/gals-bare/`：5.65s 窗口 818x788（Unity 启动图，luma 35.73/58 色，OCR `MADE WITH Unity`）；12.66s 调整成 976x579（client 960x540，1.778）；9.66s 起亮色画面（luma 190.26/179 色）→30.28s 标题/语言选择（luma 216.79/208 色，OCR `GALs Naughty Room ... 简体中文`）。

### 4.3 H 1.87.22 UIA「注入运行」
- Bastion：`evidence/bastion-h18722/`：宿主顶层 `GTBox · Bastion v6d - Win` rect 320,110,1280,860；`03-observed.geometry.json` 证明游戏 `UnityWndClass` 作为宿主 `Static` 的跨进程子窗被嵌入，rect `328,195,1264,711`（16:9，与宿主日志「嵌入宽高比：客户区 1.778，窗口 1.707，启动 1.778 → 按设计比例等比处理」一致）；`embedded=True`；进程 `Bastion.exe`(40008)+`UnityCrashHandler64.exe`(40680)。32.6s 截图 luma 66.39/dark 0/91 色，OCR 宿主标题+成人警告全文。关闭：`gameGoneMs=1308`、`hostGoneMs=1308`、`mainForegroundMs=1308`、`returnedToMain=True`、`residualGameProcesses=[]`。H 运行日志 `evidence/bastion-h18722/gtbox-final.log`：`发现本次新出现的同根进程 ... UnityCrashHandler64.exe → 计入本次启动归属`、`嵌入宽高比：客户区 1.778，窗口 1.707，启动 1.778 → 按设计比例等比处理`、`清理本次启动相关进程`。
- GALs：`evidence/gals-h18722/`：宿主 `GTBox · GALs_Naughty_Room_v1.1.0`；`03-observed.png` luma 229.86/dark 0/nearWhite .3837/185 色；OCR 含 `GALs_Naughty_Room V1.1.0 ... 简体中文` 与 18+ 警告；`03-observed.geometry.json`：`UnityWndClass` rect `328,195,1264,711`，`embedded=True`；进程 `GALs Naughty Room.exe`(41256)+`UnityCrashHandler64.exe`(42024)。关闭：`gameGoneMs=403`、`hostGoneMs=1247`、`mainForegroundMs=1247`、`returnedToMain=True`、无残留。日志 `evidence/gals-h18722/gtbox-final.log` 同样记录嵌入宽高比 1.778/1.707/1.778 与清理；`gtbox-before-close.log` 为关闭前快照。
- **未验/限制**：本轮没有安装 XUnity/BepInEx（且 GALs 为 IL2CPP、Bastion 无预装），因此「运行时翻译是否生效/注入脚本/自动缓存」对这两个 Unity 新样本**未验证**；只能确认 H 对 Unity 原生窗口的启动、等比嵌入、关闭清理 PASS。GALs IL2CPP 需要 BepInEx 6 IL2CPP + 对应 XUnity 构建，不在本轮设置与时间内。Bastion 因停在 18+ 确认页，未验证点击后进入主菜单/游戏内文字；GALs 已到标题/语言选择页，未继续点进游戏。

## 5. 关闭/返回/残留与日志核验

### 5.1 关闭结果（全部 16 个 H 跑）
| key | 关闭动作 | gameGoneMs | hostGoneMs | mainForegroundMs | returnedToMain(final) | 残留游戏进程 | 备注 |
|---|---|---|---|---|---|---|---|
| abyssal | host-UIA-关闭 | 462 | 463 | 463 | True | 0 | 主窗按钮 18 个恢复 |
| princess | host-UIA-关闭 | 447 | 448 | 448 | True | 0 | |
| goddess | host-UIA-关闭 | 613 | 615 | 615 | True | 0 | |
| milkmaid | host-UIA-关闭 | 480 | 482 | 482 | True | 0 | |
| whispers | host-UIA-关闭 | 738 | 741 | 741 | **False（环境干扰）** | 0 | 关闭样本采样：ms=741 时 `hostAlive=false`、`mainIsForeground=true`、无宿主窗；700ms 后最终 `foregroundAfter` 为另一任务并发启动的 `Byte`（pid 38092，`Loading Byte`），抢走前台；非产品缺陷 |
| garden | host-UIA-关闭 | 554 | 556 | 556 | True | 0 | |
| ntrhunter | host-UIA-关闭 | 530 | 531 | 531 | True | 0 | 即使游戏崩溃页，关闭宿主亦正常 |
| lioras | host-UIA-关闭 | 435 | 437 | 437 | True | 0 | |
| anamnesis | host-UIA-关闭 | 421 | 423 | 423 | True | 0 | |
| pokebreeder | host-UIA-关闭 | 457 | 458 | 458 | True | 0 | |
| rj01534777 | host-UIA-关闭 | 438 | 439 | 439 | True | 0 | |
| elf | host-UIA-关闭 | 413 | 415 | 415 | True | 0 | |
| rabbits | host-UIA-关闭 | 445 | 447 | 447 | True | 0 | |
| familylegacy | host-UIA-关闭 | 424 | 426 | 426 | True | 0 | |
| bastion | host-UIA-关闭 | 1308 | 1308 | 1308 | True | 0 | 外部 Unity 进程随宿主关闭清理 |
| gals | host-UIA-关闭 | 403 | 1247 | 1247 | True | 0 | 同上 |

- 每个样本 `result.json` 的 `finally.finalResidual` 均为空/仅本进程已清；`after.oldHostWindowsAlive=[]`、`hostVisibleTitles=[]`；主窗仍存活且按钮列表恢复（如 `05-after-close.buttons.json` 与 `00-main-buttons.json` 一致）。所有 `finally` 只清本工具目录副本进程与本次启动的 GTBox PID。
- 未单独做「只关游戏独立窗口不关宿主」的 Unity 分支（本轮关闭路径为 UIA 宿主「关闭」；Unity 两个样本外部进程均在关闭宿主时被 H 清理）。MZ/MV 内置宿主是同一进程，无独立游戏窗口可单独点 X。

### 5.2 日志与 trace 告警分类
- H 对 MZ/MV 内置 WebView2 宿主的 `Log()` 只写窗口内 LogText，不落 `data/logs`；本轮通过 `GTBOX_HOSTTEST_SHOT` 得到逐事件 `evidence/<key>-h18722/hosttrace.live`（导航开始/完成、`[console]`、`[log]`、注入回执）。Unity 外部启动分支另写 `evidence/<key>-h18722/gtbox-final.log` / `data-logs/gtbox-20261221.log`（`copy-gtlog`）。
- 各 MZ/MV trace 的 error/warning 归类：
  - 所有游戏通用：`[log] level=error source=violation Permissions policy violation: unload is not allowed in this document`（`SceneManager.setupEventHandlers` 注册 unload 监听，Chromium 提示，与本轮故障无关）。
  - 所有游戏通用：注入回执 `页面没有返回注入状态（__gtboxStats 不存在或尚未完成注入）` —— 本轮隔离词典为空（`词典 0`），`MZ` 空词典时不安装注入脚本，属预期；NTR Hunter 页面已崩溃时同样失败，但崩溃先于注入。
  - `princess`/`garden`/`rj01534777`：`Canvas2D: Multiple readback operations using getImageData are faster with the willReadFrequently...`（Chromium 性能提示）与 `The provided value 'undefined' is not a valid enum value of type CanvasTextAlign`（游戏插件传未定义 textAlign；H 和裸启都能出标题，非致命）。`princess` 共 4 条 warning、`garden` 8 条、`rj` 4 条，无 console error/exception。
  - `goddess`：`Font loading failed: ReferenceError: applyFontFace is not defined at .../Hendrix_Scene_Title.js:233:13`，属游戏自身插件；同次截图标题正常、OCR 可见标题/语言选项，非 H 故障；建议不据此判失败。
  - 其余 MZ/MV：仅有插件自检/加载正常 console.log、`Canvas2D readback`、`DevToolsManage is valid only test play!`、`Your system language uses ',' for decimals` 等提示，无 error/exception。
- 结论：本轮唯一真实 fatal 是 NTR Hunter 的 `process is not defined`；其余 H 运行无阻断错误、无残留、关闭返回都在 ~0.4–1.3s。

## 6. 局限与未验项（如实列出）
1. **无视觉理解模型**：本子代理无法直接看图（`read_image`/modlens 均不可用），画面判断基于真实截图的 OCR、像素统计（luma/std/darkRatio/nearWhite/distinctColors）、逐行/列亮度边界、ASCII 亮度预览、裸启与 H 对照；因此 **Milkmaid 在 H 是否非等比拉伸、连公主/RJ 被裁切部分是否含关键 UI 文字** 未人工目视确认。建议 lead 或人工打开 `evidence/milkmaid-h18722/03-observed.png`、`evidence/milkmaid-bare/03-d-final.png`、`evidence/princess-h18722/03-observed.png` 目视 10 秒。
2. **未做游戏内交互**：所有 MZ/MV 仅验证到标题/菜单/加载完成首画面；未点 New Game、未进存档/对话、未验证运行时翻译（本轮隔离词典为空，echo 离线无真实译文，注入仅空跑）。Unity Bastion 停在 18+ 确认页、GALs 停在语言/标题页，未进入游戏；Unity 翻译链未启（无 XUnity/BepInEx/IL2CPP 适配）。
3. **H 首画面精确时间点未逐秒采样**：H 每个样本仅单次 observed 截图（observe 秒数见 §3.2），故只能给区间（如 Abyssal >45.5s 且 ≤91.1s）；裸启长等给的是首次被捕获到的可读画面时间（±1–2s），不是逐帧首绘。
4. **未覆盖硬件/其他环境**：本机单屏 1920x1080；未测 4K/多屏/150% DPI/独占全屏；键鼠交互、Alt+Enter、Steamworks 在线功能、Steam Deck 等未测。GALs 需求 Smart App Control 的系统策略未在隔离机验证。
5. **未覆盖任务列出的全部 73 条新库**：只按 task-86 优先列表跑了 16 个代表（11 个 MZ 中 abyssal/princess/goddess/milkmaid/whispers/garden/ntrhunter 为首要，lioras/anamnesis/pokebreeder/rj01534777 为次要；3 个 MV；2 个 Unity）；其余新库不在本任务证据内。
6. **H 内置 MZ 日志没有 `gtbox-*.log` 文件**：MZ 路径 `data/logs` 为空是 H 当前实现（Log 只进窗口内 UI；Trace 需 `GTBOX_HOSTTEST_SHOT`）。本轮 trace 是 H 自己写的 `.live` 文本，证据充分；若要求持久 `gtbox-*.log` 供用户排障，建议 lead 另行把 MZ 宿主 Log/Trace 落盘（非本轮 P0）。

## 7. 复现与提交物
- 复制隔离样本（只读源库 JSON，robocopy 到 `tools/compat-new-unity-rpg/games/<key>`）：`tools/compat-new-unity-rpg/prepare-samples.ps1`；拷贝日志 `evidence/copy-log.txt`（16 项全部完成，rc=1 为 robocopy 成功码）。
- 裸启动单样本：`powershell -NoProfile -ExecutionPolicy Bypass -File tools\compat-new-unity-rpg\run-bare.ps1 -Key ntrhunter -ObserveSec 80 -Tag barelong -CapturePlan "10,25,35,42,50,58,66,74,79"`（默认 `-Tag bare`；不加载 GTBox）。
- H 1.87.22 单样本真实 GUI：`powershell -NoProfile -ExecutionPolicy Bypass -File tools\compat-new-unity-rpg\run-gui.ps1 -Key ntrhunter -ObserveAfterHostSec 70 -WaitSec 95`（自带真实 H exe 路径/哈希校验、隔离 data/home、UIA 点「注入运行」、截图 OCR、关闭返回/残留记录；若系统已有其他 GTBox.exe 会拒绝运行，防串扰）。
- 批量：`run-gui-batch.ps1`（16 项 H 计划，日志 `evidence/_gui-batch.log`）、`run-matrix.ps1`（裸启动矩阵，`evidence/_matrix.log`）、`run-bare-long.ps1`（4 个慢游戏长等，`evidence/_bare-long-stdout.log`）。
- 依赖：`WinProbe.cs`、`WinAspect.cs` 从仓库既有工具复制到本目录；OCR 可执行文件只读引用 `E:\Downloads\DeepSeek\gtbox-compat-20261221\other\tools\ocr-box\bin\Release\net10.0-windows10.0.19041.0\OcrRead.exe`（Windows zh-Hans-CN/en-US OCR）。
- 证据结构：每个 `<key>-h18722/` 含 `00-executable.json`、`00-runtime-process.json`、`00-main.png`、`00-main-buttons.json`、`03-observed.png`、`03-observed.zh.ocr.txt`、`03-observed.en.ocr.txt`、`03-observed.geometry.json`、`03-processes.json`、`04-before-close.*`、`05-after-close.png`、`05-after-close.buttons.json`、`result.json`、`timeline.txt`、`hosttrace.live`（MZ/MV）或 `data-logs/gtbox-*.log`+`gtbox-final.log`（Unity）；`<key>-bare/` 与 `<key>-barelong/` 含 `result.json`、`timeline.txt`、`03-*.png`、`03-*.ocr.txt`。
- 本报告路径：`docs/evidence/new-games-unity-rpg-2026-12-21.md`；未修改 `src/`、版本号、H 真实数据或游戏原件；未 commit/push。
