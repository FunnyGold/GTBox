# R116：真实 Edge（Chromium/Blink）Canvas2D 运行时 hook 验证报告

- 日期：2026-12-26（Asia/Shanghai；实际运行 01:58:54–01:58:58 CST）
- 仓库：`H:\File\DeepSeek\GTBox`，基线 **HEAD `777c05d2bf15763392a1ed50a22622f2bad8bd02`**（1.87.83）
- 范围：用**本机真实 Microsoft Edge headless** + CDP 提前注入 HEAD 的真实 `RuntimeInjection.BuildScript(dict, enginePatch:false)`，在真实 Blink `CanvasRenderingContext2D` 上验证 M2 的 `fillText` / `strokeText` / `measureText` hook 及真实像素产出
- 合规：**未改产品源码、未 bump / commit / push、未写真实 H 数据/APPDATA、未使用用户浏览器 profile、未测试《魔女的侵袭》**；自有 headless 进程与 audit profile 已清理
- 证据：`tools/compat-electron-sunmeadow/evidence/r116-canvas-browser/`（32+1 文件，约 0.7 MB）；audit：`H:\File\DeepSeek\gtbox-audit-20261224\r116-canvas-browser`（含完整日志、旧构建产物与 OCR CLI）

## 1. 结论（先看）

**通过：真实 Chromium 浏览器中的真实 Canvas2D 已把运行时译文画到像素上，而不只是 hook 参数或 stats。**

- 18/18 项机器检查为 true：`installed=true`、`enginePatchRequested=false`、`canvasHookInstalled=true`，且**页面首个脚本开始时 hook 已在原型上**。
- 真实 `requestAnimationFrame` 连续绘制 93 帧；启用态统计：`canvasFillHits=145`、`canvasStrokeHits=29`、`canvasMeasureHits=29`、`canvasHits=174`、`canvasCalls=232`，每帧增量自洽（5 fill 命中 + 1 stroke 命中 + 1 measure 命中 + 1 未知文本 miss = 8 calls/帧）。
- **真实像素**（外部 Pillow 解码）：启用态 CDP 截图与「注入前保存原生函数直绘的中文期望参考画布」**逐像素完全一致（560,000 像素中 0 个不同，最大通道差 0）**；而相对原生英文基线有 **26,775 个像素改变（4.78125%，最大通道差 233）**。
- **Windows OCR（zh-Hans-CN）读真实截图**得到：`选项 / 开始游戏 / 种下了 3 个萝卜。记得每天浇水！/ 在河边见伊森。/ 伊森 /（今天下雨，会替它们浇水。）`；英文引擎在同一张启用态截图只读到未翻译的 `Zyx 42`。
- `__gtboxSetEnabled(false)` 后等待游戏自己的下一批 rAF 重绘：截图与**原生英文基线逐像素完全一致（0 diff）**，OCR 回到 `Options ... Planted 3 turnip. Water them every day! ... Meet Ethan by the river. ...`；再次启用后截图与中文期望再次 **0 diff**，wrapper 未叠层。
- `measureText('Options')` 在 hook 下返回 **56.0**，等于原生中文「选项」宽度 **56.0**，不同于原生英文「Options」宽度 **96.49609375**；宽度条真实绘制像素同步从 96.496 缩为 56。
- 未发现真实浏览器下的产品 bug。一个**既有的规范化事实**需说明：`RuntimeDictionary.Normalize` 对模板译文做 NFKC，任务给定模板里的全角 `！` 被规范成 ASCII `!`（见 §3.2）；不是浏览器问题，本次期望画布按真实注入输出绘制并据此验收通过。

## 2. 浏览器与测试环境

| 项 | 实际值 |
|---|---|
| 可执行文件 | `C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe`（未找到其他 Chrome；H 已装 1.87.83 未参与本轮运行） |
| 文件版本 / 浏览器 | **159.0.4402.78** / `Edg/159.0.4402.78` |
| UA | `Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) HeadlessChrome/159.0.0.0 Safari/537.36 Edg/159.0.0.0` |
| 模式 | `--headless=new`，无窗口、无前台、无用户 profile |
| 独立 profile | `H:\File\DeepSeek\gtbox-audit-20261224\r116-canvas-browser\profile`（跑完已删除） |
| 调试端口 | `60285`（Node `net` 取空闲端口，仅本轮临时使用；跑完已关） |
| 关键 flags | `--headless=new --remote-debugging-port=60285 --user-data-dir=<audit profile> --no-first-run --no-default-browser-check --disable-extensions --disable-sync --disable-background-networking --disable-component-update --disable-crash-reporter --disable-features=Translate,msEdgeTranslate --window-size=1200,820 --force-device-scale-factor=1 --hide-scrollbars --remote-allow-origins=* --allow-file-access-from-files about:blank`（**没有** `--disable-gpu`；完整参数见 `run.json.launchArgs`） |
| 页面 | `file:///H:/File/DeepSeek/gtbox-audit-20261224/r116-canvas-browser/test.html`（无 CSP；唯一 `<canvas id="stage" width="1000" height="560">`；`devicePixelRatio=1`，`visibilityState=visible`，DOM 无任何可见文字） |
| 页面日志 | Runtime console 0、未捕获异常 0、Log 条目 0 |
| 原始记录 | `evidence/r116-canvas-browser/run.json`、`run-console.txt`、`edge-stderr.log`（audit） |

## 3. 真实 BuildScript 生成（不是手写/裁剪脚本）

`gen/build-injection-Program.cs`（audit 内 `gen\Program.cs`）用 SDK 控制台工程直接**链接编译 HEAD 工作树里的两个真实源码文件**，不引入其他产品文件或其他代理的并发改动：

- `src/GTBox.Core/Runtime/RuntimeInjection.cs`，SHA-256 `fa6d3d2f35e14f3ce0901a490c07b1cdc5ffa6c462e99bdd57da4399f60f32ed`
- `src/GTBox.Core/Runtime/RuntimeDictionary.cs`，SHA-256 `e2a435331a0ffe91cbc98ff2bd0598264808917cc0d9bde01f5258de760b2fa1`
- 运行 `dotnet run --project gen\R116Gen.csproj -c Release -- gen\out`，退出码 0（日志 `gen/build-run.log`）
- 生成调用：`RuntimeDictionary.FromSegments(segs)` → `RuntimeInjection.BuildScript(dict, enginePatch: false)`（等价于要求中的 `mvz:false/templatesJson` 路径；3 参重载 `BuildScript(dict, false)` 内部传 `dict.ToJson()` / `dict.ToJsonRaw()` / `dict.ToJsonTemplates()`，见源码 14–15 行）

生成结果（`gen/build-run.log`、`run.json.injection`）：

| 项 | 值 |
|---|---|
| 普通词条 / 原始键 | 5 / 5 |
| 模板规则 | 2（rejectedTemplates=0） |
| 脚本大小 | 47,177 字符 / **53,598 字节 UTF-8** |
| 脚本 SHA-256 | `a5e768601c5d43d07ff5a60c4460714d0b9acfa6c96a24699d19d856103a3566` |
| 自检标记 | `canvasHookInstalled = true`、`stats.canvasFillHits++`、`stats.canvasMeasureHits++`、`rawTemplates = [{"original"...`、`if (!enginePatch)`、`const enginePatch = false;` 全为 true |
| 语法 | Node `--check injection.js` 退出码 0 |

### 3.1 本次小词典（仅验证用，非 Sunmeadow 全词典）

普通词条（`gen/dictionary.normalized.json`）：

| 原文 | 译文 |
|---|---|
| `Options` | 选项 |
| `Start Game` | 开始游戏 |
| `Ethan` | 伊森 |
| `turnip` | 萝卜（供模板捕获值回填） |
| `(The rain waters them today.)` | (今天下雨，会替它们浇水。) |

模板（`gen/templates.json`）：

| 原文（⟦n⟧ 占位） | 真实注入译文（NFKC 后） |
|---|---|
| `Planted ⟦0⟧ ⟦1⟧. Water them every day!⟦2⟧` | `种下了 ⟦0⟧ 个⟦1⟧。记得每天浇水!⟦2⟧` |
| `Meet ⟦0⟧ by the river.` | `在河边见⟦0⟧。` |

页面实测对应产物：

| 页面传入 Canvas 的英文 | Hook 后应传给原生函数/画到像素上的中文 |
|---|---|
| `Options`（`fillText`，28px Arial） | `选项` |
| `Start Game`（`strokeText`，bold 44px Arial） | `开始游戏` |
| `Planted 3 turnip. Water them every day!`（模板；捕获 `3`、`turnip`、空串） | `种下了 3 个萝卜。记得每天浇水!` |
| `Meet Ethan by the river.`（模板；捕获 `Ethan` 经完整词典回填） | `在河边见伊森。` |
| `Ethan`（直接词条） | `伊森` |
| `(The rain waters them today.)` | `(今天下雨，会替它们浇水。)` |
| `Zyx 42`（故意未知，含拉丁字母） | 原样 `Zyx 42`（计 1 次 canvas miss） |

### 3.2 观察：模板译文的 NFKC 规范化

`RuntimeDictionary.Normalize()` 实现为 `s.Normalize(NormalizationForm.FormKC)` + 空白折叠 + trim；`TryAddTemplate()` 同时规范化 `Original` 与 `Translated`（`RuntimeDictionary.cs:69-107,134-149`）。因此任务文字里模板译文的 `！` 在真实 `ToJsonTemplates()` 输出中已变成 ASCII `!`：

- 生成记录：`translated":"种下了 ⟦0⟧ 个⟦1⟧。记得每天浇水!⟦2⟧"`
- 注入输出与期望画布因此使用 ASCII `!`：`种下了 3 个萝卜。记得每天浇水!`
- 普通词典条目的译文是原样入表，本页 `(今天下雨，会替它们浇水。)` 的全角逗号/句号保持不变。

这是**现有 C# 规范化设计的行为**，在 Node 侧同源同码，非 Chromium 特有，也不影响本次像素命中。仅提示：若产品验收要求模板译文保留全角 `！`，需要在 `RuntimeDictionary` 侧另行评估（本轮按要求不改产品源码）。Windows OCR 将该 `!` 记作了全角 `！`，以外层逐像素等价（期望参考直绘的就是 ASCII `!` 文本）为准，不依赖 OCR 的标点转录。

## 4. 真实 document-start 注入与真实 Canvas 页面

### 4.1 注入方式（CDP，页面脚本之前）

Node v24.22.3 驱动脚本 `cdp-canvas-verify.mjs` 使用 Node 内置 `WebSocket` 直连 Edge DevTools 的 `page` target，**不使用 Node `vm`，不 mock `CanvasRenderingContext2D`，不加载 jsdom**：

1. 启动 `msedge.exe --headless=new ... about:blank`；连接真实 page target；`Page.enable` / `Runtime.enable` / `Log.enable`；页面保持 `about:blank`。
2. `Page.addScriptToEvaluateOnNewDocument(source=nativePrelude)` → identifier `1`（仅保存当时未 hook 的 `fillText/strokeText/measureText` 原生函数引用到 `window.__nativeCanvas`，用于参考画布）。
3. `Page.addScriptToEvaluateOnNewDocument(source=<真实 BuildScript>)` → identifier `2`（完整 53,598 字节脚本）。
4. `Page.navigate(file:///.../test.html)`，两个脚本按注册顺序在**新文档的 document-start、页面任何脚本之前**执行。
5. 页面首行脚本立即读 `__gtboxStats()` 并检查原型：`installed=true`、`canvasHookInstalled=true`、`enginePatchRequested=false`、`protoPatched=true`、`fillText/strokeText/measureText` 三者都严格等于 `__gtboxCanvasState.wrappers.*`（见 `run.json.snapshots.enabledInitial.hookAtPageScriptStart`）。

> 未使用“页面加载后 Runtime.evaluate 补注入”的退化方式；本次全部证据来自上述真实提前注入。页面无 CSP、file:// 加载正常，headless=new 首启即成功，无需旧 headless 回退。

### 4.2 真实 Canvas 页面（`test.html`）

- 页面只有一个位于 DOM 的 `<canvas id="stage" width="1000" height="560">`，`getContext('2d')` 后由页面自己的 `drawGame(frame)` **正常调用** `ctx.fillText` / `ctx.strokeText` / `ctx.measureText` 绘制 7 行文本；每次从 `requestAnimationFrame` 回调重绘（清底为 `#f4f1ea`，重设字体/颜色/线宽等状态）。
- 布局：`Options→选项` 用 `28px Arial` 于 (40,60)；`Start Game→开始游戏` 用 `bold 44px Arial` 蓝描边于 (40,130)（`lineWidth=1.5`）；模板/捕获/未知行以 `28px Arial` 依次画在 y=192/240/288/336/384；最后用 `measureText('Options')` 的返回值画红色宽度条（y=418），所以测量译文宽度也会变成真实像素。
- **独立参考画布（不进 DOM、不参与输入，只用注入前保存的原生函数直绘）**：
  - 英文基线 `00-baseline-english-native.png`：原生 `fillText/strokeText` 直绘英文原文，宽度条用原生 `measureText('Options')`（96.49609375）。
  - 中文期望 `00-expected-chinese-native.png`：原生函数直绘期望中文（上表），宽度条用原生 `measureText('选项')`（56.0）。
  - 两张参考画布与被测页面在**同一真实 Edge 进程、同一渲染管线、同一字体环境**生成；它们绕过 hook，是像素级对照，不是 Node 合成图。
- 未知文本 `Zyx 42` 作为负对照，应由 hook 直通（统计 miss、像素不变）。

## 5. 运行时 stats 结果

> `window.__gtboxStats()` 返回 JSON 字符串；驱动 `JSON.parse` 后存 `run.json.snapshots.*.stats`。

| 时点 | 页面帧数 | enabled | fill 命中 | stroke 命中 | measure 命中 | canvasHits | canvasCalls | canvasMisses | lastMeasure 宽度 |
|---|---:|---|---:|---:|---:|---:|---:|---:|---:|
| 初始启用（`01-enabled`） | 29 | true | 145 | 29 | 29 | **174** | 232 | 29 | **56.0** |
| 禁用调用前一刻 | 45（由 270/6 反推） | true | 225 | 45 | 45 | **270** | 360 | — | — |
| 禁用后下一批重绘（`02-disabled`） | 64 | **false** | 225 | 45 | 45 | **270（不变）** | 512 | 45 | **96.49609375** |
| 重新启用后（`03-reenabled`） | 93 | **true** | 315 | 63 | 63 | **378** | 744 | 63 | **56.0** |

- 启用态 `installed=true`、`canvasHookInstalled=true`、`enginePatchRequested=false`、`enginePatched=false`、DOM `hits=0`、`nodes=8`（无 DOM 文本，避免把 DOM 翻译当 Canvas 证明）。
- 每帧增量：`fill +5`、`stroke +1`、`measure +1`、`calls +8`、`misses +1`（唯一 miss 为 `Zyx 42`，`topMisses` 的 `source="canvas-fill"`、启用快照 count=29）；`canvasHits === canvasFillHits + canvasStrokeHits` 成立（174=145+29；270=225+45；378=315+63）。
- 禁用后 19 个额外帧：`canvasCalls` 360→512（仍按 8/帧计数，纯直通），`canvasFillHits/canvasStrokeHits/canvasMeasureHits/canvasHits` 全部不变；`enabled=false`。重新启用后下一批帧命中数恢复增长，`fillTextIsWrapper=true`、`protoStillPatched=true`，未叠第二层 wrapper。
- 页面 rAF 连续运行 93 帧；整个浏览器会话约 4.6 秒，用于功能验证，不作帧率/性能结论。

### 5.1 measureText 专项

禁用/启用之外，直接对真实原生参照 ctx（`28px Arial`）交叉测量：

| 测量 | 值（px） |
|---|---:|
| Hook 生效时 `ctx.measureText('Options').width` | **56.0** |
| 原生 `measureText('选项').width`（保存的未 hook 函数） | **56.0** |
| 原生 `measureText('Options').width` | **96.49609375** |
| 页面最后一帧实际用于布局的 `window.__lastMeasure.width`（启用态） | **56.0** |
| 页面最后一帧实际布局宽度（禁用态） | **96.49609375** |
| 宽度条绘制结果 | 中文模式红条 56px 宽；英文基线 96.496px 宽（逐像素差 670 像素） |

即：`measureText` 被替换为**译文宽度**，与 `fillText` 使用同一译文，而不是“保持英文宽度”或“发生双翻”；未出现 double-translate 或 measure 与绘制不一致。

## 6. 真实像素与 OCR 验证（外部解析，不依赖页面 stats）

### 6.1 Pillow 像素对比（`analyze_pixels.py` → `pixel-analysis.json`）

对 PNG 解码为 RGB `1000×560` 数组逐像素比较：

| 对比 | 不同像素 / 总像素 | 最大通道差 | 结论 |
|---|---:|---:|---|
| 启用态 CDP 截图 vs **原生中文期望参考** | **0 / 560,000** | 0 | 启用后真实屏幕像素与直绘中文参考完全一致 |
| 启用态 `canvas.toDataURL` PNG vs 原生中文期望参考 | **0 / 560,000** | 0 | 且两者文件 SHA-256 完全相同（`3b49fe12…79dc`，61,225 B） |
| 启用态截图 vs `canvas.toDataURL` 解码像素 | 0 / 560,000 | 0 | 合成器截图与画布自身像素一致（截图 PNG 字节体积/压缩不同，SHA `aa877653…3a87`） |
| **禁用态截图 vs 原生英文基线参考** | **0 / 560,000** | 0 | 禁用后下一批 rAF 重绘回纯英文 |
| 禁用态 `canvas.toDataURL` PNG vs 原生英文基线参考 | **0 / 560,000** | 0 | 文件 SHA-256 完全相同（`8394020f…3e1f`，54,917 B） |
| 重新启用截图 vs 原生中文期望参考 | **0 / 560,000** | 0 | 恢复中文；截图 SHA 与首次启用截图完全相同（`aa877653…3a87`） |
| 重新启用截图 vs 首次启用截图 | 0 / 560,000 | 0 | 状态可逆、无残留/叠层 |
| **启用态截图 vs 原生英文基线** | **26,775 / 560,000（4.78125%）** | **233** | 真实像素发生显著且非编码噪声的改变 |
| 禁用态截图 vs 原生中文期望参考 | 26,775 / 560,000（4.78125%） | 233 | 同上，反向对照 |

> 直接看 `shots/r116-comparison-3up.png`：上=原生英文基线，中=真实 Edge 启用态截图（中文），下=禁用后真实截图（英文）。该三联赛图直接拼接真实 PNG，不改内容，仅加三条标注栏。

### 6.2 逐区域像素与墨迹包围盒（真实字形占位变化）

| 行/区域 | 启用态相对英文基线的不同像素 | 禁用态相对英文基线的不同像素 | 英文基线墨迹包围盒（宽×高） | 启用态墨迹包围盒（宽×高） |
|---|---:|---:|---|---|
| `Options→选项` fill | 1,402 | 0 | 95×26 | **56×28** |
| `Start Game→开始游戏` stroke | 6,746 | 0 | 234×35 | **178×46** |
| `Planted 3 turnip…` 模板句 | 7,078 | 0 | 489×26 | **401×28** |
| `Meet Ethan by the river.` 模板+捕获 | 4,107 | 0 | 293×26 | **177×28** |
| `Ethan` 直接词条 | 1,169 | 0 | 70×20 | **56×28** |
| `(The rain waters them today.)` | 5,603 | 0 | 362×26 | **353×30** |
| `Zyx 42` 未知负对照 | **0** | **0** | 83×26 | **83×26（不变）** |
| `measureText` 宽度条（含 1px 描边） | 670 | 0 | 98×16 | **58×16** |

- 7 个待译绘制调用（5 fill + 1 stroke + measure 宽度条）全部产生真实像素变化；未知字符串区域完全不变，证明不是整画面盲改或截图噪声。
- 中文行高/字形占位（如「选项」56×28 vs 英文 95×26，描边「开始游戏」178×46 vs 234×35）来自实际字体回退字形，不是缩放/截图伪影；这也顺带说明首版不做字号/换行重排的既有边界在真实浏览器里可见（宽度缩短、描边字更高）。本轮只验证 hook 翻译正确性，不评价排版观感。

### 6.3 Windows OCR（WinRT `Windows.Media.Ocr`，zh-Hans-CN）

OCR 工具：由 `tools/compat-triage/ocr-box` 源码在 audit 独立编译为 `ocr\bin\OcrRead.exe`（`ENGINE=zh-Hans-CN` 可用；未安装 Tesseract，未用任何 Node/页面内 OCR mock）。OCR 对**实际磁盘 PNG**运行，完整逐行 BOX 坐标在 `evidence/r116-canvas-browser/ocr/*.zh-Hans-CN.txt`。

**启用态真实截图 `01-enabled-screenshot.png`（zh-Hans-CN）：**

```
ENGINE=zh-Hans-CN
TEXT=选 项 开 始 游 戏 种 下 了 3 个 萝 卜 。 记 得 每 天 浇 水 ！ 在 河 边 见 伊 森 。 伊 森 （ 今 天 下 雨 ， 会 替 它 们 浇 水 。 ） Zyx 42
BOX 40 37 56 27 选 项
BOX 42 95 172 40 开 始 游 戏
BOX 40 168 401 28 种 下 了 3 个 萝 卜 。 记 得 每 天 浇 水 ！
BOX 40 217 177 27 在 河 边 见 伊 森 。
BOX 40 265 56 27 伊 森
BOX 41 313 353 29 （ 今 天 下 雨 ， 会 替 它 们 浇 水 。 ）
BOX 40 364 83 26 Zyx 42
```

→ 真实像素中识别出 `选项`、`开始游戏`（**描边轮廓**）、模板动态句 `种下了 3 个萝卜。记得每天浇水！`、`在河边见伊森。`（捕获值 Ethan→伊森）、`伊森`、`（今天下雨，会替它们浇水。）`。其行坐标与我们的布局位置一致。

**禁用后下一批重绘截图 `02-disabled-screenshot.png`（zh-Hans-CN）：**

```
TEXT=Options S Game Planted 3 turnip. Water them eve day! Meet Ethan by the river. Ethan (The rain waters them tOd ay. ） Zyx 42
```

→ 回到英文；OCR 对 44px 蓝色描边字与个别细字有漏识（`Start→S`、`every→eve`、`today→tOd ay`），属 OCR 对描边的已知漏识，不是绘制缺失：该截图与原生英文基线逐像素一致，且 en-US 引擎读禁用截图得到完整 `Options Stan Game Planted 3 turnip. Water them every day! Meet Ethan by the river. Ethan (The rain waters them today.) zyx 42`（`Start` 的首字母 t 仍被描边漏识，基线参考同样如此）。

**交叉验证（文件均在 evidence）：**

- 原生中文期望参考 `00-expected-chinese-native.png` 的 zh OCR 与启用截图逐字一致 → 中文参考本身确由中文字符栅格化而来。
- 原生英文基线 `00-baseline-english-native.png` 的 zh OCR 与禁用截图同文；其 en-US OCR 为 `Options Stan Game Planted 3 turnip. Water them every day! Meet Ethan by the river. Ethan (The rain waters them today.) zyx 42`。
- 同一张启用态截图的 **en-US** OCR 只得到 `zyx 42`（英文单词全部消失），而禁用态 en-US 读到完整英文句子 → 进一步证明中文替换覆盖了原英文，而非两者叠加。
- OCR 将模板里的 ASCII `!` 显示成全角 `！`；像素等价基准（期望参考直绘 ASCII `!`）与 stats 的 `canvasFillHits` 不受 OCR 标点习惯影响。

**结论：真实像素验证与 OCR 语义识别双通道同时通过。**

## 7. 禁用 → 重绘英文 → 再启用 闭环

1. 重绘确认：脚本不在 `disable` 后原地断言，而是等页面**自己的 rAF** 至少再跑 5 帧并再等 100ms（实际禁用后跑到 frame 64），再 `canvas.toDataURL` + `Page.captureScreenshot`。已有像素未被撤回，回归英文来自真实重新绘制（每帧 `fillStyle='#f4f1ea'; fillRect` 清底后走直通原文）。
2. 统计：`enabled=false`，`canvasHits=270` 与禁用前一刻相同；`canvasCalls` 由 360 增至 512；`lastMeasure.width=96.49609375`（英文宽度条恢复）。
3. 像素：`02-disabled-screenshot.png` 与 `00-baseline-english-native.png` **0 diff**；OCR 读回英文 `Options`、`Planted 3 turnip...`、`Meet Ethan by the river.`、`Ethan` 等。
4. `__gtboxSetEnabled(true)` 后同样等 5 帧：`enabled=true`，命中数到 315/63/63，`lastMeasure=56.0`，截图 `03-reenabled-screenshot.png` 与中文期望 **0 diff**、与首次启用截图 **0 diff**；`protoStillPatched=true` 且 `fillText === wrappers.fillText`，证明恢复不重装、不叠两层。
5. 未测试 `__gtboxDispose()`/重注入在该真实浏览器页面的表现（r114 的 Node vm 已覆盖逻辑；本轮范围是 M2 hook 实际绘制与开关）。

## 8. 与 Node vm 的区别、未验/边界（如实）

**这次不是 Node vm 合成：**

| 维度 | 本轮真实浏览器证据 | r114 Node `vm` |
|---|---|---|
| JS 引擎/Canvas | Edge 159 Blink/V8 + 真实 `CanvasRenderingContext2D` 原生绑定 | Node V8 vm + JS mock `CanvasRenderingContext2D` |
| 栅格化 | 真实 Skia/系统字体回退产生 `ImageData`/PNG/屏幕像素 | 无像素，只记录原函数收到的参数 |
| 注入 | 真实 CDP `Page.addScriptToEvaluateOnNewDocument` 在 document-start 执行 | 测试脚本 `vm.runInContext` 直接执行 |
| 验证 | CDP 截图 + `toDataURL` + 外部 Pillow 像素 diff + Windows OCR + stats | 断言 mock 收到的字符串/计数 |
| 结果 | 中文真实字形出现、宽度条缩短、开关可逆；unknown 未改 | 仅证明逻辑/参数传递 |

**未验 / 边界（不要把本轮结论扩大）：**

- **未在真实 Electron / Sunmeadow / H 进程跑**，也未证明 Sunmeadow 的可见 Canvas 译文：R113/R114 已记录 Sunmeadow 可见 HUD/对话走 DOM，`fillText/strokeText` 为 0。本报告只独立证明「**真实 Canvas2D 游戏类页面**在 Edge/Chromium 上使用真实 BuildScript 可被 hook 并产出中文像素」；真实 Sunmeadow stats/像素不在本轮范围。
- 浏览器只测了 **Microsoft Edge 159 headless**（本机唯一找到的 Chromium 系浏览器）；未测 Chrome、非 headless 窗口、Firefox、Safari、WebView2/Electron。
- 只测了主线程 `CanvasRenderingContext2D`；`OffscreenCanvasRenderingContext2D`、Worker/Offscreen、WebGL、位图/预渲染字形、游戏自绘 glyph/路径文字均未在真实浏览器测；依赖真实游戏是否用这些方式绘制文本。
- 页面是 1000×560、DPR=1、Arial + 系统中文回退字体的本地 file:// 测试页，无 CSP；不覆盖高 DPI 缩放、混合 DOM 覆盖层、动态字体加载、Shadow DOM、CSP `script-src` 限制注入（本次用 CDP 提前注入不依赖 inline 脚本；页面自身无 CSP）或长时性能/内存压力。93 帧仅证明持续多帧绘制，不作帧率结论。
- 词典是 5 个普通词条 + 2 个模板的小样本；不等于真实 Sunmeadow 的大词典（约 1MB 脚本）性能/全量匹配验证。模板中的 NFKC 现象见 §3.2，若需要保留全角标点应另行评估产品侧规范化。
- OCR 仅 `zh-Hans-CN` / `en-US` 两种 Windows 语言引擎；描边英文存在漏识，已用 SVG/直绘基线、像素 diff 与 en-US 读数交叉确认，不将 OCR 文字当作唯一证据。
- 本轮**未发现需要修改产品源码的真实浏览器 bug**；因此未修改任何产品源码，也未修复观察项（NFKC 为既有行为）。

## 9. 产物清单

evidence 根：`H:\File\DeepSeek\GTBox\tools\compat-electron-sunmeadow\evidence\r116-canvas-browser\`

| 文件/目录 | 内容 |
|---|---|
| `test.html` | 真实 Canvas2D 页面源码（rAF 多帧、原生中/英文参考画布、`__probeReady`/`__frames`/`__gtboxSetEnabled` 调用） |
| `cdp-canvas-verify.mjs` | 真实 Edge headless 启动、CDP 提前注入、开关三轮截图与 stats 采集（未使用 vm/mock） |
| `analyze_pixels.py`、`pixel-analysis.json` | Pillow 外部像素 diff、逐区域墨迹包围盒、三联赛图生成 |
| `run.json`、`run-console.txt` | 浏览器/UA/args、注入 identifier、每时点 stats、measure 探针、18 项检查、console/exception 记录 |
| `gen/build-injection-Program.cs`、`build-injection-R116Gen.csproj`、`build-run.log` | 编译 HEAD 真实 RuntimeInjection/RuntimeDictionary 生成脚本的源码与日志 |
| `gen/injection.js`、`templates.json`、`dictionary.normalized.json` | 实际注入脚本（53,598B，SHA 见 §3）与词条/模板 JSON |
| `shots/00-baseline-english-native.png`、`00-expected-chinese-native.png` | 原生函数直绘的英文基线 / 中文期望参考（同真实浏览器） |
| `shots/01-enabled-screenshot.png`、`01-enabled-canvas.png` | 启用态 CDP 实际截图、`canvas.toDataURL` PNG |
| `shots/02-disabled-screenshot.png`、`02-disabled-canvas.png` | 禁用后等 rAF 重绘的英文截图/画布 |
| `shots/03-reenabled-screenshot.png`、`03-reenabled-canvas.png` | 再启用后中文截图/画布 |
| `shots/r116-comparison-3up.png` | 英文基线 / 启用中文 / 禁用英文三联赛图 |
| `ocr/*.zh-Hans-CN.txt`、`ocr/*.en-US.txt` | Windows OCR 对上述真实 PNG 的原始输出（含 TEXT 与逐行 BOX 坐标） |
| `cleanup.txt` | 自有 headless 进程计数 0、audit profile 已删、未写用户数据 |

audit 根（不随仓库提交）：`H:\File\DeepSeek\gtbox-audit-20261224\r116-canvas-browser\`，另含 `edge-stderr.log`、`gen/obj|bin`、`ocr/bin`（OcrRead.exe）等大产物；`profile/` 已删除。

## 10. 清理与合规

- 脚本 `Browser.close` + 子进程 kill 后按 `Win32_Process.CommandLine like '*r116-canvas-browser*'` 复查：**清理前 0 个、清理后 0 个**自有 msedge 进程；未触碰任何使用其他 `--user-data-dir` 的用户 Edge/Chrome 进程。
- 只删除 `H:\File\DeepSeek\gtbox-audit-20261224\r116-canvas-browser\profile`（Resolve-Path 校验后）；未写 `%APPDATA%` / `%LOCALAPPDATA%`、未使用 H 安装版运行或写 H 数据。
- `git rev-parse HEAD` 仍为 `777c05d2bf15763392a1ed50a22622f2bad8bd02`；未 bump / commit / push。工作树中其他并发代理对 `MainViewModel.FindReplace.cs`、`SelfTest.TemplateGuard.cs`、`GamePatch.cs`、`Cli.cs`、`FindReplaceEngine.cs` 的改动与本轮无关，本轮未改产品源码；新增内容仅为证据目录与本报告。
