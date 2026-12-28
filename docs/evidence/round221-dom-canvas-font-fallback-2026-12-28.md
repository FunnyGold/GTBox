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
- H 安装/selftest/真实 Twine/Electron 验证/镜像同步待补记。

## 3. 最终门禁（待补记）
- H 1.88.51 安装 / release selftest / 真实运行时回归（MZ 或 Twine）/ 镜像同步 待收尾。

## 4. 边界与后续
- DOM 只影响实际翻译的文本/属性节点，不全局改游戏样式；innerHTML 重写后旧节点失去 fallback（同文本翻译生命周期）。
- Canvas fallback 仅 `enginePatch=false` 的 M2 Canvas 译文绘制；MV/MZ 走 1.88.50 的 `mainFontFace/standardFontFace` 链。
- `getComputedStyle` 的原 fontFamily 可能已含游戏 fallback；节点后续被游戏改写 inline fontFamily 时可能被我们保存的 inline 样式覆盖；禁用/dispose 仅还原本次触及节点。
- 未做真实像素/OCR 缺字对比；仅单机离线；未测魔女；未改真实游戏/APPDATA；未 push/Release/签名。
