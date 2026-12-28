# G7 DOM/Canvas 运行时字体 fallback（2026-12-28，Round79）

- 起点：H 安装 1.88.50+e60bd9dffcd700aba3f743b0760c2d5c8640ae7c（commit e60bd9df）；本轮产品推进到 1.88.51（本地，未 push/未 Release/未签名）。
- 目标：把运行时 CJK/Emoji 字体回退从 MV/MZ 引擎主字体链扩展到 DOM 文本/属性（Twine/Electron 等）与 M2 Canvas 译文绘制，并支持禁用/dispose 还原。

## 1. 代码改动
- `src/GTBox.Core/Runtime/RuntimeInjection.cs`
  - 顶部新增 `fontFallbackOrig`（WeakMap 保存原 inline fontFamily）、`fontFallbackTouched`（Set）、`applyFontFallback(el)`（computed fontFamily 追加 `withCjkFallback`；设置 `data-gtbox-fontfallback="1"`；`stats.domFontFallbackApplied++`、`fontFallbackInstalled=true`）、`restoreFontFallback()`（恢复 inline fontFamily/移除标记/清集合）。
  - `stats` 增加 `domFontFallbackApplied/canvasFontFallbackCalls`；`__gtboxStats` 输出；`RuntimeInjectionStats` 增加 `DomFontFallbackApplied/CanvasFontFallbackCalls` 并解析。
  - `applyNode`（orig 重译/首次翻译命中）、内联 `setNodes`、`applyAttr` 命中时调用 `applyFontFallback`；`__gtboxSetEnabled(false)` 与 `__gtboxDispose` 调用 `restoreFontFallback()`。
  - M2 Canvas wrapper：命中译文后临时 `this.font = withCjkFallback(oldFont)`，`finally` 恢复 `oldFont`；统计 `canvasFontFallbackCalls`，置 `fontFallbackInstalled=true`。
- `src/GTBox.App/SelfTest.RuntimeInjectionP0.cs`：新增 DOM/Canvas fallback 脚本字符串与统计解析断言。
- 无新增文件/无 CLI 变化；Node JS 测试脚本未修改。

## 2. 验证
- Debug build exit0；Debug selftest **1756/1756 PASS**（`r221-dom-canvas-font-fallback\selftest-debug\logs\selftest-20261228-195806.log`）；新断言 `G7 运行时字体 fallback：DOM 翻译节点/Canvas 译文绘制追加回退并暴露统计/禁用还原 — DOM/Canvas fallback + stats` PASS。
- Node 注入回归（现有 `run-injection-js-tests.mjs`）：**41/41 PASS**。
- 从干净 HEAD 8bcdc5fa 重建 publish+setup 成功；H 安装 `1.88.51+8bcdc5fa59ff8af3d5c9d2057489fb520af41568`（GTBox/CLI 一致）；H release selftest **1755/1755 PASS**（`r221-dom-canvas-font-fallback\h-selftest\logs\selftest-20261228-200725.log`）。

### 2.2 真实 MZ 运行时回归（H 1.88.51）
- `inject-ui-smoke.ps1`（MZ `kingdom` 副本）：`ok=True/hostGone=True/gameDirUnchanged=True/diffCount=0`；`inject={ok:true,engine:"mz",duration_ms:123,hits:0,misses:2,note:"webview;fontFallback=on"}`；无残留进程。

### 2.3 真实 Twine 运行时宿主 DOM fallback（H 1.88.51）
- 夹具（audit-only）：`r221-dom-canvas-font-fallback\twine-fixture\story.html`（Arial/sans-serif，含 `Start Game`/`Settings`/`New Game`）+ `twine-fixture.zh-CN.gtbproj`（3 条译文：`开始游戏𠮷𠀀😀` / `设置` / `新游戏`）。
- 脚本：`tools/runtime-inject-ui-smoke/inject-twine-ui-smoke.ps1`（隔离数据/APPDATA；`RunModeButton`→`运行 · twine-fixture`→`以所选方式运行`→`GTBox · twine-fixture` 宿主）。
- 结果（`twine-inject.result.json`）：`ok=True`、`hostFound=True`、`hostGone=True`、`gameDirUnchanged=True`；`injectMetric={"kind":"inject","ok":true,"game":"twine-fallback-fixture","engine":"twine","duration_ms":91,"hits":3,"misses":0,"note":"webview;fontFallback=on"}`。enginePatch=false 路径下 fontFallback=on 来自 DOM fallback (`applyFontFallback`)。
- 截图 `twine-host.png`（46768B）经 OcrRead 复核：裁剪后读到 `设 置`；三行文字像素簇 y≈113-147 / 179-211 / 243-277；OCR 读到 `开 始 游 戏 吉 芒` 与 `新 游 戏`（生僻字/emoji 被 OCR 近似为“吉芒”，未见方块/裁切；未做像素级字体归属验证）。无残留进程。

## 3. 最终门禁（已收尾）
- 干净 HEAD 8bcdc5fa 重建 publish+setup 成功；H 安装 `1.88.51+8bcdc5fa59ff8af3d5c9d2057489fb520af41568`；H release selftest **1755/1755 PASS**；Debug **1756/1756 PASS**；Node 注入 JS 回归 **41/41 PASS**；真实 MZ 运行时回归通过；真实 Twine DOM fallback 通过（fontFallback=on、hits3、OCR 中文/设置/新游戏）。
- 本地镜像/dist 同步 1.88.51；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 4. 边界与后续
- DOM 只影响实际翻译的文本/属性节点，不全局改游戏样式；innerHTML 重写后旧节点失去 fallback（同文本翻译生命周期）。
- Canvas fallback 仅 `enginePatch=false` 的 M2 Canvas 译文绘制；MV/MZ 走 1.88.50 的 `mainFontFace/standardFontFace` 链。
- `getComputedStyle` 的原 fontFamily 可能已含游戏 fallback；节点后续被游戏改写 inline fontFamily 时可能被我们保存的 inline 样式覆盖；禁用/dispose 仅还原本次触及节点。
- 未做真实像素/OCR 缺字对比；仅单机离线；未测魔女；未改真实游戏/APPDATA；未 push/Release/签名。
