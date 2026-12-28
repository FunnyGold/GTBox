# GTBox 1.88.51 更新说明（Round79；本地构建，未 push/未 Release）

## G7：DOM/Canvas 运行时字体 fallback
- `RuntimeInjection` 注入脚本：
  - 新增 `applyFontFallback(el)`/`restoreFontFallback()`：仅对实际翻译过的 DOM 文本/属性节点追加 CJK/Emoji 回退链（保留 computed `font-family` 主字体；`data-gtbox-fontfallback="1"` 标记；保存原 inline fontFamily），禁用/`__gtboxDispose` 时还原。
  - DOM 文本翻译（普通文本与内联拆译）、属性翻译命中时调用 `applyFontFallback`；统计 `domFontFallbackApplied`。
  - Canvas2D hook（`enginePatch=false`）：对命中的 `fillText/strokeText/measureText` 临时 `this.font = withCjkFallback(this.font)`，调用后 `finally` 恢复原 font；统计 `canvasFontFallbackCalls`。
  - `stats` / `__gtboxStats` 新增 `domFontFallbackApplied`、`canvasFontFallbackCalls`；`RuntimeInjectionStats` 解析 `DomFontFallbackApplied/CanvasFontFallbackCalls`。
  - `stats.fontFallbackInstalled` 在任一 DOM/Canvas fallback 生效时置 true。
- `SelfTest.RuntimeInjectionP0` 新增 DOM/Canvas fallback 脚本与回执断言（含禁用还原/统计字段）。

## 实测
- Debug selftest **1756/1756 PASS**（`r221-dom-canvas-font-fallback\selftest-debug\logs\selftest-20261228-195806.log`）；新断言 `DOM 翻译节点/Canvas 译文绘制追加回退并暴露统计/禁用还原` PASS。
- Node 注入回归 **41/41 PASS**（现有 M2/M3 等全部通过，无 mock 回归）。
- H 安装/selftest/真实 Twine 或 Electron 运行时验证/镜像同步待补记。
- 边界：DOM 仅影响实际翻译的节点（不全局改游戏样式）；Canvas fallback 仅 `enginePatch=false` 的 M2 Canvas 译文绘制（MV/MZ 走 1.88.50 引擎主字体链）；`getComputedStyle` 原字体可能已含游戏 fallback；游戏后续改写 inline fontFamily 时可能被本节点 fallback 覆盖；禁用/dispose 还原只针对本次触及节点；未做真实像素/OCR 缺字对比；仅单机离线；未测魔女；未改真实游戏/APPDATA；未 push/Release/签名。证据：`docs/evidence/round221-dom-canvas-font-fallback-2026-12-28.md`。
