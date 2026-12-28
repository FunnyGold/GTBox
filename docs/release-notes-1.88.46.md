# GTBox 1.88.46 更新说明（Round75；本地构建，未 push/未 Release）

## G4.3：动态覆盖/运行时注入指标（WebView2）
- `EmbedMetrics` 新增 `inject` 事件：
  - 字段 `hits`/`misses`（`EmbedLaunchMetric.Hits/Misses`）；`TryRecordInject(ok, gameId, engineId, durationMs, hits, misses, note, path)`。
  - 仅在 `RuntimeHostWindow.InjectAsync` 一次注入尝试完成时记录：成功（回执 `installed=true`，`note=webview` 或 `cheat-only`）或失败（`FailInjection`，含超时/回执无效/异常摘要）。
  - 只记录元数据（游戏/引擎/耗时/hits/misses/note），不含词典/译文/脚本内容。
- 汇总 `EmbedMetricsSummary` 新增 `Injections/InjectOk/InjectFailed/InjectHits/InjectMisses`；`Stops` 排除 inject；`embed-metrics` 文本/JSON 输出运行时注入汇总与 `[inject]`/`[INJECT-FAIL]` 行。
- `EmbedMetricsDelta` 与 `embed-compare` 增加动态注入增量（次数/成功/失败/hits/misses）。
- `SelfTest.EmbedMetrics` 新增 inject 记录与汇总断言（不混入停止/回写/退出），Diff 断言加入 inject；Debug **1750/1750**。
- 新增 `tools/runtime-inject-ui-smoke/inject-ui-smoke.ps1`：在隔离数据中打开真实 MZ 副本的运行时宿主，等待 `inject` 指标后关闭并核对游戏目录未变。

## 实测（Debug）
- Debug selftest **1750/1750 PASS**（`r216-inject-metrics\selftest-debug\logs\selftest-20261228-175557.log`）。
- 真实 MZ 运行时宿主注入、H 安装版门禁待补记。

## 边界
- 仅覆盖 WebView2 `RuntimeHostWindow`（MV/MZ/Twine）的运行时注入努力；不含 Godot 覆盖包、Ren'Py 翻译覆盖层/字体 hook、Unity XUnity、RGSS 等。
- hits/misses 来自注入回执 `__gtboxStats()` 当场统计（可能随页面继续运行变化，不代表整局最终值）；失败时通常为 0。
- 一次注入尝试可能因页面导航/代次失效被取消而不记录（由新代次重新记录）；不记录 `Skipped`（无译文且无作弊面板）。
- 仅单机离线；未测魔女；未改真实游戏/APPDATA；未 push/Release/签名。证据：`docs/evidence/round216-inject-metrics-2026-12-28.md`。
