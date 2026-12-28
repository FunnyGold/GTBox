# G7 MV/MZ 运行时字体 fallback（2026-12-28，Round78）

- 起点：H 安装 1.88.49+993cd2caeb8d5b4e7478fa39d428bfeb604ef760（commit 993cd2ca）；本轮产品推进到 1.88.50（本地，未 push/未 Release/未签名）。
- 目标：把 G7 字体 fallback 从离线探针推进到真实 MV/MZ 运行时：为游戏主字体/窗口标准字体追加系统 CJK/Emoji 回退链，并暴露回执供真实宿主验证。

## 1. 代码改动
- `src/GTBox.Core/Runtime/RuntimeInjection.cs`
  - 新增 `gtboxCjkFallback`/`withCjkFallback`（保留主字体在前；通用族放到尾部；已有 CJK fallback 幂等）。
  - `patchEngine`：包装 `Game_System.prototype.mainFontFace` 与 `Window_Base.prototype.standardFontFace`（仅 `stats.enabled` 时追加；`fontFallbackCalls++`），设置 `stats.fontFallbackInstalled=true`；`engineHooksPresent` 增加 `Game_System.__gtboxFontPatched` 条件；`restoreStaleEngine` 还原 `mainFontFace`/`standardFontFace`。
  - `stats` 增加 `fontFallbackInstalled/fontFallbackCalls`；`__gtboxStats` 输出字段；`RuntimeInjectionStats` 增加 `FontFallbackInstalled/FontFallbackCalls` 并解析。
- `src/GTBox.App/RuntimeHostWindow.xaml.cs`：`RecordInjectMetric` 对 `webview` 成功注入追加 `;fontFallback=on/off` 到 metric note。
- `src/GTBox.App/SelfTest.RuntimeInjectionP0.cs`：新增字体 fallback 脚本（withCjkFallback/mainFontFace/standardFontFace/回执字段）+ 回执解析断言（FontFallbackInstalled=true/Calls=5）。

## 2. 验证
- Debug build exit0；Debug selftest **1755/1755 PASS**（`r220-runtime-font-fallback\selftest-debug\logs\selftest-20261228-193658.log`），新断言 `G7/P0-3 MV/MZ 运行时字体 fallback：主字体链追加 CJK/Emoji 回退并暴露回执字段` PASS。
- Node 注入 JS 回归（`tools/runtime-injection-p0-tests/run-injection-js-tests.mjs`，现有 41 项）：**41/41 PASS**，无 M2/M3 回归。
- 真实 MZ 运行时宿主注入（`inject-ui-smoke.ps1`，`r127-mz-cdp\copies\kingdom` 副本，隔离数据/APPDATA）、H 安装/selftest/安装版 CLI 待补记。

## 3. 最终门禁（待补记）
- H 1.88.50 安装 / release selftest / 真实 MZ inject 冒烟（fontFallback=on）/ 镜像同步 待收尾。

## 4. 边界与后续
- 仅 MV/MZ 引擎补丁（WebView2 RuntimeHostWindow）；不覆盖 DOM 文本替换、Twine/Electron Canvas、Godot/Ren'Py/Unity/RGSS 字体链。
- 系统字体是否存在目标字形由用户环境决定（Windows 常有 Microsoft YaHei/SimSun/Segoe UI Emoji）；不打包 Noto/字体资产；未做真实缺字截图像素对比，仅真实 MZ 回执 + 主界面 OCR/截屏待确认。
- `mainFontFace`/`standardFontFace` 可能被游戏插件覆盖，未穷尽插件组合；修复只在本次注入启用期间生效，禁用/ dispose 还原。
- 仅单机离线；未测魔女；未改真实游戏/APPDATA；未 push/Release/签名。
