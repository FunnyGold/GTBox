# G4.3 动态覆盖/运行时注入指标（2026-12-28，Round75）

- 起点：H 安装 1.88.45+f7feea84e9af1b834e07a2d2e23e4c1ba465a810（commit f7feea84）；本轮产品推进到 1.88.46（本地，未 push/未 Release/未签名）。
- 目标：补 G4.3 “动态覆盖”维度：记录 WebView2 运行时注入的成功/失败、耗时与命中/漏译，并纳入汇总/对比。

## 1. 代码改动
- `src/GTBox.Core/Runtime/EmbedMetrics.cs`
  - `EmbedLaunchMetric` 新增 `hits`/`misses`；`EmbedMetricsSummary` 末尾新增 `Injections/InjectOk/InjectFailed/InjectHits/InjectMisses`；`EmbedMetricsDelta` 末尾新增对应增量。
  - 新增 `TryRecordInject(...)`：kind=inject，Ok=注入成功，Hits/Misses 非负；新增 `IsInject`，`IsStop` 排除 inject；`Summarize`/`Diff` 计算注入汇总与增量。
- `src/GTBox.Core/CommandLine/EmbedMetricsCommand.cs`：新增运行时注入汇总行与 `[inject]`/`[INJECT-FAIL]`、`hits/misses` 字段。
- `src/GTBox.Core/CommandLine/EmbedCompareCommand.cs`：新增“运行时注入”对比行。
- `src/GTBox.App/RuntimeHostWindow.xaml.cs`
  - 新增 `_injectMetricStartedAt`/`_injectMetricRecorded` 与 `RecordInjectMetric(ok, note)`（首次完成才写；`_stats?.Hits/Misses`）。
  - `InjectAsync` 起始记录时间戳；作弊-only 成功（installed）→ `cheat-only`；翻译注入成功（installed+回执）→ `webview`；`FailInjection` → `ok=false`+reason（在清空 `_stats` 前）。
  - `Skipped`（无译文且非引擎补丁宿主）不记录。
- 新增 `tools/runtime-inject-ui-smoke/inject-ui-smoke.ps1`：隔离数据/APPDATA 启动 H，UI 点击运行→默认嵌入模式→以所选方式运行→等待 `GTBox · kingdom` 宿主→轮询 `inject` 指标→关闭→比对游戏目录。
- `src/GTBox.App/SelfTest.EmbedMetrics.cs`：增加 inject 记录（ok + hits10/misses2；fail + timeout）与独立 Check；Diff 断言加入 inject。

## 2. 验证
- Debug build CLI/App exit0；Debug selftest **1750/1750 PASS**（`r216-inject-metrics\selftest-debug\logs\selftest-20261228-175557.log`）。
- 真实 MZ 运行时宿主注入（`r127-mz-cdp\copies\kingdom`，隔离数据/APPDATA）、H 安装/selftest、镜像同步待补记。

## 3. 最终门禁（待补记）
- H 1.88.46 安装 / release selftest / 真实 MZ inject 冒烟 / 镜像同步 待收尾。

## 4. 边界与后续
- 仅 WebView2 `RuntimeHostWindow`（MV/MZ/Twine）；不含 Godot 覆盖包、Ren'Py 覆盖层/字体 hook、Unity XUnity、RGSS。
- hits/misses 为注入回执当场统计，非整局最终值；失败通常 0；导航/代次失效的取消尝试不记录；Skipped 不记录。
- 真实 MZ 副本为之前 CDP 审计的副本，工程只有 3 条译文，仅用于触发真实注入；不代表完整翻译验收。
- 仅单机离线；未测魔女；未改真实游戏/APPDATA；未 push/Release/签名。
