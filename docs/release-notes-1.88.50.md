# GTBox 1.88.50 更新说明（Round78；本地构建，未 push/未 Release）

## G7：MV/MZ 运行时字体 fallback
- `RuntimeInjection` 注入脚本（`src/GTBox.Core/Runtime/RuntimeInjection.cs`）：
  - 新增 `gtboxCjkFallback` / `withCjkFallback(font)`：保留原主字体在前，在通用族之前追加 `"Microsoft YaHei", "Noto Sans SC", "SimSun", "Segoe UI Emoji"`；已含 `Microsoft YaHei/Noto Sans SC/GTBoxFallback` 时幂等返回。
  - `patchEngine`：包装 `Game_System.prototype.mainFontFace` 与 `Window_Base.prototype.standardFontFace`，`stats.enabled=true` 时返回追加 fallback 的字体链；`stats.enabled=false` 时返回原值。
  - `restoreStaleEngine`：恢复 `Window_Base.standardFontFace` 与 `Game_System.mainFontFace`；`__gtboxDispose` 走同一还原路径。
  - `engineHooksPresent` 将 `Game_System.__gtboxFontPatched` 纳入（若 Game_System 存在），确保字体补丁挂上后才算 enginePatched。
  - `stats` / `__gtboxStats()` 新增 `fontFallbackInstalled`、`fontFallbackCalls`；`RuntimeInjectionStats` 解析 `FontFallbackInstalled/FontFallbackCalls`。
- `RuntimeHostWindow.RecordInjectMetric`：`webview` 成功注入的指标 note 记录 `fontFallback=on/off`（cheat-only/失败不带）。
- `SelfTest.RuntimeInjectionP0` 新增字体 fallback 脚本/回执断言。

## 验证
- Debug selftest **1755/1755 PASS**（`r220-runtime-font-fallback\selftest-debug\logs\selftest-20261228-193658.log`）；Node 注入回归 **41/41 PASS**（M2 Canvas/M3 等无回归）。
- 从干净 HEAD e60bd9df 重建 publish+setup 成功；H 安装 `1.88.50+e60bd9dffcd700aba3f743b0760c2d5c8640ae7c`；H release selftest **1754/1754 PASS**（`r220-runtime-font-fallback\h-selftest\logs\selftest-20261228-194626.log`）。
- 真实 MZ 运行时宿主注入（隔离数据/APPDATA；MZ 副本含 3 条译文）：宿主 `GTBox · kingdom` 可见→自动注入；`inject` 指标 `{ok:true, engine:"mz", duration_ms:124, hits:0, misses:2, note:"webview;fontFallback=on"}`；`hostGone=True`、`gameDirUnchanged=True`、`diffCount=0`；无残留。
- H CLI `embed-metrics` 复核：`运行时注入 1 次：成功 1，失败 0；命中 0，漏译 2`；`note=webview;fontFallback=on`；JSON `Injections=1/InjectOk=1/InjectFailed=0`。
- 本地镜像/dist 同步 1.88.50；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。
- 边界：仅 MV/MZ 引擎补丁路径（WebView2/`RuntimeHostWindow`）；不覆盖 DOM 文本替换、Twine/Electron Canvas、Godot/Ren'Py/Unity/RGSS 字体链；系统字体是否含目标字形由用户环境决定；不打包 Noto 字体；未实测 CJK 缺字截图对比（仅通过真实 MZ 回执 `fontFallback=on` + OCR 主界面无回归确认，待补）；仅单机离线；未测魔女；未改真实游戏/APPDATA；未 push/Release/签名。证据：`docs/evidence/round220-runtime-font-fallback-2026-12-28.md`。
