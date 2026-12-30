# Round259 证据：H 1.88.99 + 固定时间戳 injector `--run-project` 失败路径复测（map_empty / map_failed，均 exit2 不进入 live）

日期：2026-12-31 06:3x；轮次：Round259；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，产品 C# 未改）；实验 injector/DLL 为 Round253 固定 PE 时间戳正式 `out/`；非作弊 UI 验收；审计 `r355-t5c-run-project-fail-paths-recheck`。

## 1. 测试设置
- 复用历史 baseline capture `r295.../runproject-launch-baseline/capture.jsonl`（不启动 baseline）；输入项目为历史失败样例：`r302.../empty.project.json`（Segments 有 2 条但 Translated 均不可用/空译文导致 0 条）与 `r302.../bad.project.json`（非合法 TranslationProject：`not a GTBox TranslationProject: expected object with Segments array`）。
- 游戏路径仅用于参数（不进入 live，未启动游戏/未注入）；injector/DLL 为 G 当前固定时间戳正式 out。

## 2. 实测结果
### empty（map_empty）
- 命令：`gtbox-cli.exe godotnative --run-project --project <empty.project.json> --game <Justan exe> --out-dir <r355/empty-out> --injector <G 正式 out injector> --dll <G 正式 out DLL> --baseline-capture <历史 capture> --observe-ms 5000 --ready-timeout-ms 10000 --stop-timeout-ms 10000`。
- 输出：`复用已有 baseline capture …（不启动 baseline）` → `project→map：entries=0 eligible=0 omitted=0 selection_mode=observed_capture_ranked` → `结果：map 0 条（fail-closed），不启动 live` → `结果：两阶段编排失败（status=map_empty；未伪造 clean）`。
- **CLI exit2**；`empty-out/run-summary.json`：`status=map_empty`、`exit_code=2`、`baseline_mode=reused`、`error=project→map 产出 0 条（fail-closed）`；`empty-out/live` 目录不存在；无游戏/injector 进程。

### bad（map_failed）
- 同命令换 `bad.project.json` → `project→map 失败：not a GTBox TranslationProject: expected object with Segments array` → `结果：两阶段编排失败（status=map_failed；未伪造 clean）`。
- **CLI exit2**；`bad-out/run-summary.json`：`status=map_failed`、`exit_code=2`、`baseline_mode=reused`、error 同上；`bad-out/live` 目录不存在；无游戏/injector 进程。

## 3. 结论与数据保护
- 当前 H 1.88.99 + 严格启动前 map 校验 + 固定时间戳 injector 下，`--run-project` 的 `map_empty` 与 `map_failed` 两条失败路径仍正确 fail-closed：exit2、不进入 live、不启动游戏、不伪造 clean。
- 两例均复用 baseline capture，不启动 baseline；未启动游戏/未注入/未触碰 APPDATA；结束 `procs=none`；无数据需还原。审计保留 `empty.out.txt`、`bad.out.txt`、两份 `run-summary.json`。
- 非作弊 UI 验收；无代码改动、未升版、未 push（下一节点 Round265，记录提交领先6）。
