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
### 2.1 Debug / H 门禁
- Debug build CLI/App exit0；Debug selftest **1750/1750 PASS**（`r216-inject-metrics\selftest-debug\logs\selftest-20261228-175557.log`）。
- 从干净 HEAD 93d1907f 重建 publish+setup 成功；H 安装 `1.88.46+93d1907ff303f674b0c5c4eff600e937d604a8ec`（GTBox/CLI 一致）；H release selftest **1749/1749 PASS**（`r216-inject-metrics\h-selftest\logs\selftest-20261228-180634.log`）。

### 2.2 真实 MZ 运行时宿主注入（UI 冒烟）
- 脚本：`r216-inject-metrics\inject-ui-smoke.ps1`（来自 tools；隔离 `GTBOX_DATA_DIR`/`APPDATA`/`LOCALAPPDATA`；MZ 副本 `r127-mz-cdp\copies\kingdom`，`.gtbproj` 含 3 条译文；非真实游戏原目录）。
- UI：主窗 `RunModeButton` → `运行 · kingdom` 弹窗（`RunModeEmbedButton:嵌入模式 enabled=True`）→ `以所选方式运行` → 宿主 `GTBox · kingdom` 可见（hwnd 6424718）→ 自动注入并落盘指标。
- 最终复跑结果（`mz-inject.result.json`）：`ok=True`、`hostFound=True`、`hostGone=True`、`gameDirUnchanged=True`、`diffCount=0`、`appPid=20848`、`injectMetric={"kind":"inject","ok":true,"game":"f848ca69225ab8a170a551a7309e07ea","engine":"mz","duration_ms":117,"adopted":false,"owned":0,"files":0,"values":0,"bytes":0,"exit_code":0,"hits":0,"misses":2,"note":"webview"}`。
- 指标文件（`gtbox-compat-20261221\embed\mz-inject-metrics\data\logs\embed-metrics.jsonl`）仅 1 行 inject，无 launch/stop/writeback/exit 混计。
- 首跑/二跑曾出现 `gameDirUnchanged=False`：排查为 GTBox 自身在游戏目录 `.gtbox` 下创建/清理 `.write-probe-<pid>-<rand>` 可写性探针（非游戏文件；18:00 后无游戏文件 mtime 变化，仅 `.gtbox` 探针）。脚本的 `ListGameFiles` 已排除 `\.gtbox\.write-probe-` 后复跑通过；另增加 `gameDirDiff` 输出。

### 2.3 H CLI 复核
- `gtbox-cli embed-metrics --file <mz metrics>`：`运行时注入 1 次：成功 1，失败 0；命中 0，漏译 2（WebView2 动态覆盖；不含 Godot/Ren'Py 覆盖）`；recent `[inject] ... engine=mz dur=117ms hits=0 misses=2 note=webview`；JSON `Injections=1/InjectOk=1/InjectFailed=0/InjectHits=0/InjectMisses=2`。
- `embed-compare --before r213回写 --after <mz inject>`：`运行时注入：0 → 1（成功 0→1 [+1]，失败 0→0 [+0]；命中 +0，漏译 +2）`；`回写：1 → 0（…字节 -89）`；exit0。
- 测后无 GTBox/Game 残留进程。

## 3. 最终门禁（已收尾）
- 干净 HEAD 93d1907f 重建 publish+setup 成功；H 安装 `1.88.46+93d1907ff303f674b0c5c4eff600e937d604a8ec`；H release selftest **1749/1749 PASS**；Debug **1750/1750 PASS**；真实 MZ inject 冒烟通过（hits0/misses2、117ms、游戏文件未变）。
- 本地镜像/dist 同步 1.88.46；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 4. 边界与后续
- 仅 WebView2 `RuntimeHostWindow`（MV/MZ/Twine）；不含 Godot 覆盖包、Ren'Py 覆盖层/字体 hook、Unity XUnity、RGSS。
- hits/misses 为注入回执当场统计，非整局最终值；失败通常 0；导航/代次失效的取消尝试不记录；Skipped 不记录。
- 真实 MZ 副本为之前 CDP 审计的副本，工程只有 3 条译文，仅用于触发真实注入；不代表完整翻译验收。
- 仅单机离线；未测魔女；未改真实游戏/APPDATA；未 push/Release/签名。
