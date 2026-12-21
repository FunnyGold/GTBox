# MZ NW 兼容修复收尾报告（2026-12-21）

任务：task-91（接手 `mz-host-blackscreen-dev`；前任完成主要代码与首轮验证后被 429 中断，未写报告/未 complete）。  
范围：`NTR_Hunter-1.4.0` 的 WebView2 `process is not defined` P0，以及 RMMZ 宿主等比适配 shim；不改版本号、不 commit/push、不 Release/签名、不写游戏原件、不碰 H 真实数据、不联网。  
**代码状态：冻结。** 本轮我没有再改产品代码；仅核对前任改动、隔离重编、复跑回归、归档证据和写本报告。

## 1. 根因与改动（工作树未提交）

### P0：NTR Hunter WebView2 黑屏

- 隔离副本 `tools/compat-new-unity-rpg/games/ntrhunter` 的 `js/plugins/NekoGakuen_SteamworksAPI.js`（4236 行，plugins.js 中启用）在 `SceneManager.initialize` 覆盖里直接读 `process.env.USERNAME`（约 3596 行）、`SceneManager.updateScene` 也读；NW.js 有 Node 全局，WebView2 没有，故初始化即抛 `ReferenceError: process is not defined` 并停在错误页。
- 该插件 `SteamworksAPIManager.initialize`（约 2758 行）用 `if (typeof require === 'function')` 包住 `require('./greenworks')`；`isSteamClientRun` 等在 `greenworksCore` 为空时返回 false。`js/main.js` 的 `isPathRandomized()` 在 `typeof process === "object"` 时读取 `process.mainModule.filename`。
- 修复：`src/GTBox.Core/Runtime/MvMzInjector.cs` 新增 `NeedsWebViewNwProcessShim / BuildWebViewNwProcessShim / WebViewNwProcessShim`。仅当 MZ 的 `js/plugins.js` 同时含 `NekoGakuen_SteamworksAPI` 启用项且插件文件存在时，在文档创建最早注入只读 `window.process` 垫片（`env.USERNAME=gtbox`、`OS=Windows_NT`、`platform=win32`、`arch=x64`、`versions/argv/execPath/cwd/mainModule.filename`），`Object.defineProperty` 不可写/不可枚举，已存在则不覆盖。**故意不定义 require、greenworks 或 Steam 功能**；插件按自身 `typeof require` 守卫跳过原生 Steamworks，联机/成就未实现（降级，不冒充可用）。
- 接线：`RuntimeHostWindow.xaml.cs`（旧宿主窗口）与 `RuntimeHostView.xaml.cs`（新视图）在 StaticHttp 且 `BuildWebViewNwProcessShim(plan.ServeRoot)` 非空时 `AddScriptToExecuteOnDocumentCreatedAsync(nwShim)`，不中断主流程；保留此前焦点修复。

### P1：RMMZ 默认不拉伸导致裁切

- `rmmz_core.js`：`Graphics.initialize` 中 `_stretchEnabled = _defaultStretchMode()`；默认 `_defaultStretchMode = Utils.isNwjs() || Utils.isMobileDevice()`，WebView2 为普通桌面浏览器→false，`_realScale` 恒 1，canvas 按设计像素居中，1200×960 被 1264×822 宿主上下裁切；`_updateRealScale` 在开启时取 `min(视口宽/设计宽, 视口高/设计高)`，用于 canvas 尺寸与触摸坐标换算。
- 修复：仅对 `EngineId=mz` 且 StaticHttp 的页面注入 `WebViewMzStretchShim`：加载时记住原始 `Graphics._defaultStretchMode` 与 `SceneManager.run`，在 `run` 真正开始前**按函数身份**判断——若 `Graphics._defaultStretchMode` 已被游戏/插件改写（PokeBreeder 的 `MB_CurrentDemo.js:13`；VisuMZ `Graphics_defaultStretchMode` 覆盖）则完全不动；只有仍是原始实现且调用返回 false 时才替换为返回 true。不做 CSS transform，不二次缩放已有自定义 stretch 的游戏。
- 两处宿主视图均 await 注入并记录日志；异常只记录继续运行。**无新增设置项/版本号变化。**

## 2. 隔离构建

- 因工作树同时含他人未提交 library/Godot/Ren'Py 改动且共用 `bin/obj` 可能被占用，本轮用 `dotnet build src\GTBox.App\GTBox.App.csproj -c Debug --artifacts-path <隔离目录>`，独立 bin/obj：`E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\work-mz-nw-finish\artifacts\bin\GTBox.App\debug\GTBox.exe`。
- 构建：EXIT=0，0 错误，46 警告（涉及 `RuntimeHostView/Window` 的均为既有 CS4014/CS0414 警告）；日志 `tools/compat-mz-nw/evidence/build-debug.log`。
- 被验 exe：SHA-256 `056EEF40DC78E01281C355D50FD2F8D31C30FA36F0C104E4CD58859794FF90CB`，大小 195,072 B，ProductVersion 1.87.22，Debug 构建（非 Release/安装包）。测试前工作树 `RenpyAdapter/RenpyTranslationOverlay` 最后修改 17:38，早于 18:07 构建。

## 3. 本轮真实 GUI 回归（全部使用上述隔离 Debug）

脚本：`tools\compat-mz-nw\run-gui.ps1`（从 triage 脚本复制，输出根改为独立 `triage\mznw-finish`，`-AppExe` 指向隔离 Debug；等待后整窗截图 + OCR + UIA 点「关闭」）；Mogitate/MV/Twine 用 `tools\compat-mz\run-gui.ps1 -CloseMode host -AppExe`（原脚本无 NW 垫片/H 写死限制）。全程真实主窗 UIA 点「注入运行」，隔离 `GTBOX_DATA_DIR/APPDATA/TEMP/WebView2 UDF`，结束后脚本清理自身启动的进程。

| 样本 | 引擎/要点 | 本轮观测（宿主出现 t+…，观测时刻） | 像素/OCR | 关闭与残留 |
|---|---|---|---|---|
| NTR Hunter 1.4.0 | MZ + NekoGakuen SteamworksAPI | host t+0.83s；t+58.56s 观测 | 1280×860 整窗 meanLuma **100.21**、std 61.83、darkRatio **0.1271**、nearWhite .0153、**924 色**（修前 9.85/.9378/46 色）；OCR `NTR Hunter-1.4.0 New Game [Confinue) Options`（New Game/Continue/Options 可辨，Quit Game 本轮 OCR 未识别） | gameGone **406ms**、host 408ms、主窗前台 408ms、returned=True、残留 0、主窗按钮 18 |
| 连公主（princess）1200×960 | MZ 默认 stretch | host t+0.89s；t+42.03s 观测 | meanLuma **144.30**、dark .176、nearWhite .1347、**1761 色**；OCR 标题/菜单部分乱码（仅辨出「连公主大人也能…」片段），未达清晰 OCR 判据 | gameGone 443ms、host 445ms、主窗前台 445ms、returned=True、残留 0、按钮 18 |
| PokeBreeder 1200×624 | MZ，游戏自定义 stretch | host t+0.86s；t+30.02s 观测 | meanLuma **93.33**、dark .0033、**2192 色**；OCR `PokeBreeder … PRESS START … Patreon … Discord`；截图 **SHA-256 与修前 H 证据逐字节相同**（同为 A25657AE9B8C…），确认未二次缩放/未改动其画面 | gameGone 453ms、host 454ms、主窗前台 454ms、returned=True、残留 0、按钮 18 |
| Abyssal Erosion v0.2.4 | MZ + VisuMZ 自定义 stretch | host t+0.84s；t+40.48s 观测 | meanLuma **32.15**（修前 32.19）、dark .2417、**264 色**；OCR 中文含「深渊侵蚀」「开始游戏」「按任意键继续」；主亮带纵坐标与修前一致（整窗 y=84..796），无二次缩放迹象 | gameGone 488ms、host 489ms、主窗前台 490ms、returned=True、残留 0、按钮 18 |
| Mogitate Bearing Fruit v1.01 | MZ 无 NW 插件 | host 后 32s 观测（t+37.0s） | 整窗 meanLuma **155.38**、dark .1349、**1536 色**；OCR **TEXT 为空**（此轮未取得可读标题文字，不能声明 Title OCR 通过） | hostGone 174ms、主窗前台 205ms、returned=True、hostStillAlive 空、按钮 18 |
| MV A Nursery Tale Story（mv-nursery） | MV，未注入 MZ 专用 shim | t+22.0s 观测 | meanLuma **65.64**、dark .1399、**697 色**；OCR 含 `Nursery Tale Story`、`新游戏`、`继续游戏`、`回想` | hostGone 221ms、主窗前台 260ms、returned=True、残留无、按钮 18 |
| Twine Ashfall RPG v0.6.4 | Twine 单文件直开，未注入 MZ shim | t+19.1s 观测 | meanLuma **43.34**、dark .0065、**293 色**；OCR 451 字符，含 `Ashfall RPG`、`Ashlall - -`、成人生理内容警告正文 | hostGone 200ms、主窗前台 237ms、returned=True、残留无、按钮 18 |

Trace：4 个 MZ 样本 `hosttrace.live` 均 **0 处 `ReferenceError` / `process is not defined`**；每个 trace 各有 1 条 Chromium `"level":"error"` 事件，内容是 `Permissions policy violation: unload is not allowed in this document`（rmmz_managers.js `SceneManager.setupEventHandlers` 的卸载监听，修前也存在，非 JS 异常、不阻断）。页面注入回执仍为「__gtboxStats 不存在」（隔离词典 0，空词典不装翻译注入，属预期）。

### 比例几何（对真实截图像素测量，客户区在整窗截图中的 x=8..1271, y=30..851，即 1264×822）

- 连公主 **修前 H**（`tools/compat-new-unity-rpg/evidence/princess-h18722/03-observed.png`）：亮画面列（整窗 x）40..1239 = **1200px**，左右黑边约 32px，客户区 822 行全被画面占满（1200×960 按 1:1 居中，上下各裁约 69px）。
- 连公主 **本轮隔离 Debug**：画面列 x=126..1153 = **1028px**，左右黑边各 **118px**，画面行覆盖客户区全部 **822 行**；中心 x=639.5=整窗中心；1028/822=1.2506≈1200/960=1.25，缩放系数 822/960=0.85625（1028=1200×0.85625）。→ RMMZ 内建 stretch 已生效，完整等比居中，不再上下裁切。
- NTR Hunter 本轮：客户区非暗内容行（客户区相对）51..770 = **720 行**，上下各 51px 空白；列铺满 1264px。结合仍为 1280×720 原生尺寸的判断，这是 **未缩放 1280×720 居中后被宿主左右各裁约 8px** 的残留（见 §5），不是等比缩到 1264×711；P0 标题菜单仍正常亮起。
- PokeBreeder 本轮与修前 H 截图像素统计/哈希完全一致（见上表）；Abyssal 修前/后整窗非暗行带相同（84..796）、luma 32.19→32.15、色数 264 相同，均未被二次缩放。

## 4. selftest

- 命令：隔离 exe `--selftest`，隔离 `GTBOX_DATA_DIR/APPDATA/LOCALAPPDATA/TEMP`，`Start-Process -Wait` 取退出码。
- **实际结果：通过 1411 / 1413，失败 2，退出码 1**；日志归档 `tools/compat-mz-nw/evidence/selftest-1411-of-1413.log`（164,068 B，`selftest-20261221-182957.log`）。失败项：`[FAIL] Ren'Py 回写 — 已更新 1 个文件、5 处文本`、`[FAIL] Ren'Py：明确提示归档只读 — 有 1 个脚本在归档里分了多段存储…`。两项均在 Ren'Py 路径，本轮未改 Ren'Py 产品代码；工作树含并行未提交 Ren'Py/library 改动，失败原因未排查，**不宣称 selftest 全绿**；未观察到 MZ/NW 相关自测失败。
- 复现注意：首次直接对 `--artifacts-path` 输出运行只到 232/236，因为隔离输出目录没有仓库 `tests/fixtures`（`FindFixture` 找不到 DemoMv，后续 `TestPatchPreview` 越界）；在隔离 bin 下为 `tests` 加指向仓库 `tests` 的 junction 后重跑得上述 1411/1413。该准备步骤只影响隔离目录，不属于产品改动。

## 5. 未验证 / 残留风险（不夸大）

1. **NTR 1280×720 仍未等比适配**：其 VisuMZ_0_CoreEngine 已覆盖 `Graphics._defaultStretchMode`（保存为 `VisuMZ.CoreEngine.Graphics_defaultStretchMode`）；shim 按设计尊重插件自定义而不改，实测可见内容 1264×720，判断仍为原生 1280×720 画布居中、左右各裁约 8px（1.25%）。P0 ReferenceError/黑屏已解决，但 16:9 画面未获得修正后的 letterbox。若需彻底等比，应由后续任务针对 VisuMZ 选项/Canvas 容器适配，不在本次冻结范围。
2. NTR 的 Steamworks/Greenworks/require/成就/联机被有意跳过并降级；点击 Steam 相关功能未测，不保证不报错。
3. 连公主本轮只是像素几何证明完整等比（1028×822 居中）；OCR 标题/菜单乱码，未据此判 OCR 通过；`rj01534777`（同源 1200×960）本轮未重跑。`goddess/garden/lioras/milkmaid/whispers/anamnesis` 等其他新 MZ 本轮未重跑；Godot/Unity/Ren'Py 长矩阵未跑。
4. Mogitate 本轮画面亮且无 JS 错误，但 OCR 空；标题可读性未在本轮确认。MV nursery、Twine Ashfall 是单次截图观察，未做交互/存档测试。
5. 仅验证隔离 Debug 构建；未验证 Release/安装包/H 真实数据、未做人工目视（结论基于像素统计、边界测量、OCR、窗口/进程数据）。
6. 前任在 429 中断前的证据保留在 `E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\mznw\evidence\`（ntrhunter-debug-shim1、princess-stretch-princess1、pokebreeder-stretch-pokebreeder1、abyssal-stretch-abyssal1、ntrhunter-final1）；其 17:56 的 Mogitate 尝试（`triage\evidence\mz-mogitate\mznw-final-mz`）因 OCR 可执行路径缺失脚本报错，未计入通过。本报告表格只使用本轮新构建的 7 组归档证据。

## 6. 证据与复跑

- 归档：`tools/compat-mz-nw/evidence/{ntrhunter,princess,pokebreeder,abyssal,mogitate,mv-nursery,twine-ashfall}/`（各含截图/OCR/result.json/timeline.txt，MZ 四组含 hosttrace.live、geometry），`build-debug.log`、`selftest-1411-of-1413.log`；`tools/compat-mz-nw/README.md`、`collect-evidence.ps1`、`measure-geometry.py`。
- 隔离构建与原始运行目录：`E:\Downloads\DeepSeek\gtbox-compat-20261221\triage\work-mz-nw-finish`；原始新证据 `triage\mznw-finish\evidence` 与 `triage\evidence\{mz-mogitate,mv-nursery,twine-ashfall}\f-mznwfinish`。
- 本轮未新增任何产品代码改动；工作树产品改动仍为前任的 `MvMzInjector.cs`、`RuntimeHostWindow.xaml.cs`、`RuntimeHostView.xaml.cs`（以及他人并行未提交改动，未触碰）。
