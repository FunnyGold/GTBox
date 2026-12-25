# R114 / M2 第一增量：通用 Canvas2D fillText/strokeText/measureText 运行时翻译 hook

日期：2026-12-25（Asia/Shanghai）  
仓库：`H:\File\DeepSeek\GTBox`，基线 clean HEAD `cadc4662` / 1.87.81（**未 commit、未 push、未 bump 版本**）  
写作用域：`src/GTBox.Core/Runtime/RuntimeInjection.cs`、`tools/runtime-injection-p0-tests/run-injection-js-tests.mjs`、本报告与 `tools/compat-electron-sunmeadow/evidence/r114-canvas-hook/`。未改 RuntimeDictionary / ElectronAdapter / UI / 真实 `.gtbproj` / 游戏文件。注：本轮工作树中 `src/GTBox.Core/Engines/ElectronAdapter.cs` 的同时改动属于另一代理，不在本增量范围，也不在本报告证据 patch 内。

## 1. 结论（先看）

- 已在 `RuntimeInjection.BuildScript` 注入脚本内实现**通用 Canvas2D 运行时翻译 hook**：捕获 `CanvasRenderingContext2D.prototype` 与 `OffscreenCanvasRenderingContext2D.prototype` 的 `fillText` / `strokeText` / `measureText`，翻译字符串首参并复用现有 `translateText(text)` 全链（整句、弱匹配、UI 标签、前导装饰、模板、逐句、中文子串、HUD 片段）。
- **安装边界（保守）**：仅 `enginePatch === false`（Electron/Twine 等非 MV/MZ 路径）安装；`enginePatch === true`（MV/MZ）**完全不安装**，保留原有 Window_Base / Bitmap / Window_Message 引擎补丁，避免重复翻译与回归。
- Node `vm` 合成环境回归 **24/24 通过**（原有 17 项全部通过 + 新增 7 项 M2 Canvas2D 用例）。Core、App 均 `dotnet build` **0 error**。
- **真实 Sunmeadow 未在本代理跑 H 启动验证**；依据 R113 真实探针（序章/HUD `fillText=0`、`strokeText=0`、文字全在 DOM），该 hook 对 Sunmeadow 当前可见对白/HUD **不会产生可见翻译产出**。`canvasHits` 只统计 `fillText/strokeText` 实际绘制替换，预期为 0；但 R113 记录游戏确实调用 `measureText` 测量英文 HUD/对白字符串，因此真实 H 下 `canvasCalls` 与 `canvasMeasureHits` 可能大于 0（不产生像素）。本报告不声称“Sunmeadow 实测 Canvas 翻译成功”；真实 H 下的 `__gtbox`/stats 验收留给 lead/另一代理统一执行。
- 未 commit / 未 push / 未 bump 版本。

## 2. 实现范围与设计

### 2.1 安装位置与边界

- 安装代码位于 `translateText` 定义之后、DOM 启动与引擎补丁之前（`RuntimeInjection.cs:399` 起），因此所有翻译函数、`uiDict`、`weakDict`、模板规则/缓存都已就绪。
- 仅在 `if (!enginePatch)` 中执行。`enginePatch === true` 时原型函数保持严格相等，`stats.canvasHookInstalled === false`，`canvasCalls === 0`。
- 依次检查 `typeof CanvasRenderingContext2D !== 'undefined'` 与 `typeof OffscreenCanvasRenderingContext2D !== 'undefined'`（全局不存在也不抛错）；两原型分别安装。若同一原型对象或已带 ownership 标记则跳过，防重复叠层。

### 2.2 包装与翻译语义

- 安装时捕获原型上当前函数到 `originals`（可能是其他库/插件已有的 wrapper）；包装内**只调用捕获的 raw 函数**（`raw.apply(this, ...)`），绝不从 `ctx.fillText` 等属性分发，避免自我递归与叠层。
- 包装内先 `stats.canvasCalls++`；`!stats.enabled` 时直接 `raw.apply(this, arguments)` 直通。
- 仅对候选字符串调用现有 `translateText(text)`：
  - 非字符串、空串、纯数字、纯标点/数字标点组合（如 `12345`、`6/10`、`100%`、`08:00`、空白）直接直通，不进入词典/模板链，避免每帧海量数字开销。
  - 含拉丁字母 `[A-Za-z]` 的文本必查。
  - 若存在模板规则，额外放行“含数字且含非数字非标点普通字符”的候补，以覆盖可能的模板；纯数字仍跳过。
  - `translateText` 调用包在 `try/catch` 内，翻译异常不会打断游戏绘制。
- 命中条件：`translateText` 返回非空字符串且 `hit !== text`。此时仅在栈上复制 `arguments`、把首参替换为译文，`x / y / maxWidth` 及其余参数原样 `apply` 给 raw；`this`、返回值原样穿透。未命中/禁用直通不创建参数数组。
- `translateText` 返回 `null` / 空串 / 与原文相同：不改写入参，直接原文调用。
- `measureText` 同样只在首参替换后调用捕获的 raw `measureText`，即**对译文测量**；与 `fillText`/`strokeText` 使用同一译文，保证“用 Hook 内 measureText 再 fillText”的宽度一致。
- 不改动 `font` / `fillStyle` / `strokeStyle` / `textAlign` / `textBaseline` / `shadowColor` / `shadowBlur` 等上下文状态；不做字号缩放、不改 y、不做换行/截断重排。

### 2.3 禁用、恢复、重复注入与 ownership

- `__gtboxSetEnabled(false)`：不卸载原型 wrapper，wrapper 因 `stats.enabled === false` 对 `fillText/strokeText/measureText` 全部直通原文；`canvasCalls` 仍计（含直通），`canvasHits` 不增。已有 Canvas 像素无法撤回，因此禁用只影响后续新调用。
- `__gtboxSetEnabled(true)`：同一 wrapper 立即恢复对新调用的翻译，不重复包一层；多轮关→开原型函数引用不变，链式词典只翻一层。
- `__gtboxDispose()`：调用 `disposeCanvasHook()`，对每个原型方法仅在“当前原型函数仍等于本 hook 的 wrapper”时恢复安装时捕获的 `originals`（若安装前已有第三方 wrapper，也恢复该 wrapper，而不是越过它恢复更早的 mock/原生函数）；同时删除非枚举标记。之后 `stats.enabled = false`，即使其他库保留了旧 wrapper 引用再调用，也只会直通，不再用旧词典翻译。
- 重新注入：脚本开头先调用旧 `window.__gtboxDispose()` 恢复原型；若旧状态无 `__gtboxDispose` 但带 `__gtboxCanvasState` / `__gtboxCanvasPatched` ownership 标记，则由新脚本的 `restoreStaleCanvas()`（`RuntimeInjection.cs:54`）先恢复；随后新脚本安装捕获当前原型的全新 wrapper，只叠一层并用新词典。
- `__gtboxCanvasState`（`{originals, wrappers}`）与 `__gtboxCanvasPatched` 用 `Object.defineProperty(..., enumerable:false)` 挂到原型上，不进入 `Object.keys` / `for...in`。

### 2.4 统计与回执

- `window.__gtbox` 初始新增：`canvasHits`、`canvasMisses`、`canvasCalls`、`canvasFillHits`、`canvasStrokeHits`、`canvasMeasureHits`、`canvasHookInstalled`。
- `canvasHits`：**实际改变绘制文本的成功替换次数**，仅计 `fillText` + `strokeText`（`canvasHits === canvasFillHits + canvasStrokeHits`）。
- `canvasMeasureHits`：`measureText` 成功改为测量译文的次数。measureText 只参与布局测量、不产生像素，故**不计入 `canvasHits`**，避免被误读为“Canvas 画出了译文”。
- `canvasMisses`：含拉丁字母、尝试 `translateText` 但无有效译文（null/空/与原文相同）的次数；纯数字/空串/非字符串不计。
- `canvasCalls`：三个包装函数被调用的总次数（含直通、禁用、空串/数字/非字符串），用于观察 hook 是否真的在页面上被调用。
- `window.__gtboxStats()` JSON 输出上述字段；C# `RuntimeInjectionStats` 与 `TryParseStats` 同步新增只读属性（`CanvasHookInstalled`、`CanvasHits`、`CanvasMisses`、`CanvasCalls`、`CanvasFillHits`、`CanvasStrokeHits`、`CanvasMeasureHits`），未改动既有字段语义，`scriptVersion` 仍为 `p0-3`。
- 现有 `stats.hits` / `enHits` / `templateHits` / `decoratedHits` 等不会被 Canvas 直通/数字调用污染；Canvas 命中走 `translateText` 时，其内部已有的 `templateHits` / `decoratedHits` / `uiHits` 等计数器会照常累加（与 DOM 共用同一翻译链的既有语义）。

## 3. 测试与验证

### 3.1 Node vm 回归（合成环境，功能证明）

- 运行命令：`& 'C:\Users\Administrator\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\node\bin\node.exe' tools/runtime-injection-p0-tests/run-injection-js-tests.mjs`
- 结果：**24/24 passed**（原有 17 项全部 PASS + 新增 7 项 M2 Canvas2D 全部 PASS）。
- 完整原始输出：`tools/compat-electron-sunmeadow/evidence/r114-canvas-hook/node-vm-tests.txt`。
- Harness 变更：`makeEnv` 默认注入 `CanvasRenderingContext2D` / `OffscreenCanvasRenderingContext2D` mock（记录每次原始调用收到的 `args`、`this`、返回值），旧 17 项测试未调用 Canvas，不受影响；旧用例仅把标题“不挂 canvas 补丁”澄清为“不挂 MV/MZ 引擎补丁”。

新增 7 项覆盖：

1. **安装边界**（`run-injection-js-tests.mjs:516`）：`enginePatch=false` 安装主上下文与 Offscreen 的三种方法，`canvasHookInstalled=true`、计数初始为 0、ownership 标记非枚举；`enginePatch=true` 三方法原型引用严格不变、`canvasHookInstalled=false`、绘制不翻译、`canvasCalls=0`。
2. **词典整句与参数/状态保留**（`:563`）：`fillText('Options',100,50)`→原函数收到 `['选项',100,50]`；带 `maxWidth` 和额外参数时 `['选项',100,50,240,'extra-arg']` 原样保留；`strokeText('Options',11,22,300)`→`['选项',11,22,300]`；`measureText('Options')`→原函数收到 `['选项']` 并返回其 `width=20`；`this`、返回值、字体/颜色/对齐/阴影状态不变；每条只调用原函数一次；未收录英文直通并计 `canvasMisses=1`，空串/纯数字/`100%`/空白/非字符串直通且不计 miss/命中；`canvasHits=3`（fill 2 + stroke 1）、`canvasMeasureHits=1`（measure），且 `canvasHits === canvasFillHits + canvasStrokeHits`。
3. **模板/装饰/捕获回填复用**（`:643`）：`Feed 6 Bag 3/10` 在 fill/measure/stroke 下→`饲料 6 背包 3/10`，`▶ Feed 6 Bag 3/10`→`▶ 饲料 6 背包 3/10`，`▶ Options`→`▶ 选项`；模板捕获 `Ethan` 回填为 `伊森`；`templateHits=4`、`decoratedHits=2`、`canvasHits=5`、`canvasMeasureHits=1`；词典输出与原文相同（`Same Text`→`Same Text`）不重复计命中，仅计 miss。
4. **禁用→重开**（`:682`）：`__gtboxSetEnabled(false)` 后 fill/stroke/measure 均把原文与全部参数、`this`、返回值原样给原函数，`canvasHits` 不增；重新 enable 后新调用恢复译文；measureText 译文测量只增加 `canvasMeasureHits`，不计入 `canvasHits`；连续 3 轮关→开后 wrapper 引用不变、未叠层，链式词典 `Chain A` 只译为 `Chain B` 且一次调用只 +1 命中。
5. **dispose / 重注入 / 半状态清理**（`:745`）：dispose 后主/Offscreen 三方法分别严格恢复安装前函数，标记被清除，全局 `__gtbox*` 删除；旧 wrapper 引用再调用全部直通；重注入 `DICT_B` 后用新译文 `选项B`/`开始游戏B` 且统计从 0 开始；同一链式词典重注入只翻一层仍为 `Chain B` 而不变 `Chain C`；带旧 Canvas ownership 标记但无 dispose 的半状态先还原再装新 hook。
6. **MV/MZ 边界**（`:821`）：`enginePatch=true` 原型严格不变、禁用/重开也不安装；`canvasHookInstalled=false`、`canvasHits=0`、`canvasCalls=0`；原 Window_Base/Bitmap 引擎补丁行为保持（`wb:开始游戏`、`bm:选项`）。
7. **Offscreen + 已有 wrapper + 高频过滤**（`:860`）：先在 Offscreen 原型装第三方 wrapper 再注入，hook 捕获并调用该 wrapper（收到译文及全部参数、`this` 正确、返回值穿透），dispose 后恢复该第三方 wrapper；模板命中 +1 `templateHits`，未知拉丁句计 `canvasMisses=1` 且 `templateMisses` +1；纯数字/`6/10`/`100%`/空串/空白/非字符串期间 `templateMisses` 不增、`canvasMisses=0`、`canvasHits=0`，证明这些高频文本未进入模板链。

### 3.2 Core / App 编译

- `dotnet build src/GTBox.Core/GTBox.Core.csproj -v q --nologo` → **0 error**（首次全量 22 warnings，均为既有无关警告，约 15s；最终增量复建 0 warnings / 0 errors，约 2s）；摘要：`tools/compat-electron-sunmeadow/evidence/r114-canvas-hook/build-core-summary.txt`。
- `dotnet build src/GTBox.App/GTBox.App.csproj -v q --nologo` → **0 error**（首次全量 55 warnings，既有警告，约 23s；最终复建 33 warnings / 0 errors，约 15s）；摘要：`tools/compat-electron-sunmeadow/evidence/r114-canvas-hook/build-app-summary.txt`。
- 备注：尝试运行独立 C# P0 回执测试宿主 `tools/runtime-injection-p0-tests/RuntimeInjectionP0.Tests.csproj` 时编译失败，错误全部在 `RuntimeDictionary.cs` 调用未改动桩 `Stubs.cs` 中不存在的 `Segment.Kind / File / Locator`，属测试宿主桩漂移，与本次 Canvas 改动无关且不在本代理写作用域；未修复该桩。错误记录：`.../p0-csharp-test-host-stubs-error.txt`。本代理未运行完整 App selftest 或 H 真实启动。

### 3.3 真实 Sunmeadow 说明（未由本代理运行，不伪称实测）

- R113 真实 direct 探针（`docs/evidence/sunmeadow-canvas-probe-r113-2026-12-25.md`）已记录：Sunmeadow 标题重绘、序章对白、`...The farm looks just like I remember.`、HUD（`Mon · Spring 1` / `Feed 6/0 Bag 0/10` / `Water 0/12 ...` / `▶ Go inside the house and meet Claire.`）等 `fillText=0`、`strokeText=0`；这些文字均直接存在于 `document.body.innerText`。`measureText` 被用于 DOM/CSS 文本布局测量（17 个去重字符串），但没有随后 Canvas 绘制。
- 因此：**即使安装本 Canvas2D hook，Sunmeadow 的这些可见对白/HUD 仍由 DOM 路径翻译，不会产生 Canvas 可见译文。`fillText/strokeText` 为 0，故 `canvasHits` 预期为 0；但 R113 记录的 `measureText` 调用会命中本 hook，真实 H 下 `canvasCalls` 和 `canvasMeasureHits` 可能大于 0（仅布局测量，不绘制像素），未收录英文的 measureText 还会增加 `canvasMisses`，均属预期观测**。本代理没有启动真实 H/游戏读取 stats，故不提供“真实 Sunmeadow stats”数值；待 lead/另一代理在真实 H 启动后读取 `__gtboxStats()` 的 `installed/enabled/canvasHookInstalled/canvasHits/canvasMeasureHits/canvasCalls` 补实。

## 4. 未覆盖 / 已知限制

- **WebGL 纹理文字**、离屏渲染成纹理后绘制的文字不在 hook 范围（本轮仅监听 2D 上下文三种文本 API）。
- **位图字体 / 预渲染字形 / 图片内文字 / 自定义 Canvas 文本排版（如逐字手工拼贴）**不在范围；若游戏自己把字符串拆成多段或绘制 glyph 路径，本 hook 无法命中。
- **已绘制像素不可撤回**：`__gtboxSetEnabled(false)` 或 `dispose` 只保证之后的调用直通原文；已经画在 Canvas 上的译文无法通过恢复原型擦除，需游戏自身重绘才可能变回原文。Sunmeadow 当前文字为 DOM，不受此限制影响。
- **measureText 与排版差异**：首版仅让 `measureText` 对译文测量并让 fill/stroke 使用同一译文；如果游戏在调用 fillText 前已按原文宽度用 `measureText` 计算了位置/换行/截断，译文长短变化可能溢出或布局不齐；未做自动字号缩放、y 调整、换行重排或缓存布局回写（遵循“首版保守不改字号/不改 y”）。
- **Sunmeadow 的 measureText 用于 DOM/CSS 字号/布局测量**（R113）：hook 后它会对英文 HUD/对白返回译文的测量宽度。本轮未在真实 Sunmeadow H 中验证这是否导致 DOM 文本宽度/排版变化；若不希望影响 DOM 布局测量，后续可考虑仅对 `fillText/strokeText` 做 measure 一致性缓存或限制路径，但这超出本次首版范围。
- **未做真实高强度性能压力测试**：每帧大量 Canvas 文本的帧率/内存/模板匹配开销未在真实 Electron 场景压测；实现上已做纯数字/空串/非字符串前置过滤、未命中直通不分配参数数组、模板缓存复用、仅命中时复制参数，但 Node mock 仅验证功能与计数，不等价于实机性能验收。
- 未验证多个第三方库在 hook 安装后继续替换原型的复杂链式场景；当前只保证“安装时捕获已有 wrapper、命中时调用捕获值、dispose 不覆盖后来替换的函数、旧 wrapper 引用在 dispose 后直通”。
- 未跑真实 Sunmeadow H 启动 stats、完整 App selftest、Ui 自动化；C# P0 回执测试宿主因 Stubs.cs 桩漂移无法编译（见 3.2）。

## 5. 产物清单

- 实现：`src/GTBox.Core/Runtime/RuntimeInjection.cs`
- 测试：`tools/runtime-injection-p0-tests/run-injection-js-tests.mjs`
- 报告：`docs/evidence/sunmeadow-canvas-hook-m2-r114-2026-12-25.md`
- 证据目录 `tools/compat-electron-sunmeadow/evidence/r114-canvas-hook/`：
  - `node-vm-tests.txt`（24/24 PASS 原始输出）
  - `build-core-summary.txt`、`build-app-summary.txt`
  - `p0-csharp-test-host-stubs-error.txt`
  - `r114-canvas-hook.patch`（仅本增量的两个文件 diff，不含 ElectronAdapter 并发改动）
