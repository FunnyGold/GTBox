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

## 实测
- Debug selftest **1750/1750 PASS**（`r216-inject-metrics\selftest-debug\logs\selftest-20261228-175557.log`）。
- 从干净 HEAD 93d1907f 重建 publish+setup 成功；H 安装 `1.88.46+93d1907ff303f674b0c5c4eff600e937d604a8ec`；H release selftest **1749/1749 PASS**（`r216-inject-metrics\h-selftest\logs\selftest-20261228-180634.log`）。
- 真实 MZ 运行时宿主注入（隔离数据/APPDATA；MZ 副本 `.gtbproj` 含 3 条译文）：`RunModeButton`→`运行 · kingdom`→`以所选方式运行`→`GTBox · kingdom` 宿主；`inject` 指标 `{ok:true, engine:"mz", duration_ms:117, hits:0, misses:2, note:"webview"}`；`hostGone=True`、`gameDirUnchanged=True`、`diffCount=0`；无残留。
- 说明：首跑曾报 `gameDirUnchanged=False`，原因是 GTBox 自身在 `.gtbox` 下创建/清理 `.write-probe-*` 可写性探针；脚本已排除该探针并复跑通过；游戏文件无 mtime 变化。
- 安装版 H CLI：`embed-metrics` → `运行时注入 1 次：成功 1，失败 0；命中 0，漏译 2`；`embed-compare`（回写→inject）→ `运行时注入：0 → 1（成功 +1；命中 +0，漏译 +2）`，exit0。
- 本地镜像/dist 同步 1.88.46；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 边界
- 仅覆盖 WebView2 `RuntimeHostWindow`（MV/MZ/Twine）的运行时注入努力；不含 Godot 覆盖包、Ren'Py 翻译覆盖层/字体 hook、Unity XUnity、RGSS 等。
- hits/misses 来自注入回执 `__gtboxStats()` 当场统计（可能随页面继续运行变化，不代表整局最终值）；失败时通常为 0。
- 一次注入尝试可能因页面导航/代次失效被取消而不记录（由新代次重新记录）；不记录 `Skipped`（无译文且无作弊面板）。
- 仅单机离线；未测魔女；未改真实游戏/APPDATA；未 push/Release/签名。证据：`docs/evidence/round216-inject-metrics-2026-12-28.md`。
