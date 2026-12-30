# Round158 证据（注入主线，T5-C 静态复核）：C# 控制面负向/超时路径代码审查（1.88.96，无产品改动；未运行游戏/未碰 APPDATA）

日期：2026-12-30 18:4x；轮次：Round 158（非推送节点，下一节点 Round165）；性质：静态代码审查（无执行、无真机证据）。

## 审查结论（只读 `src/GTBox.Core/Engines/GodotNativeSession.cs` / `GodotNativeRunProject.cs`）
- `GodotNativeSession`：等待 hooks 期间遇到 `hooks_skipped` 或等待超时→`SignalStop(control, proc)`（写 stop.control 后 `WaitForExit(5000)`）并返回失败；**不调用 Kill**、不把失败报成 `stopped_clean`；报告校验要求 `module_unloaded && alive_after_unload && unload_worker_clean == true`（`ReportHealthy`）且 injector exitCode=="0"，否则失败。
- 停止路径：`proc.WaitForExit(Math.Max(1000, StopTimeoutMs))` 超时→返回 `安全卸载超时（…ms）；injector pid=… 仍在运行，未杀目标/未伪造 clean`。
- `GodotNativeRunProject`：输出目录非空/不存在→exit2；baseline 失败→`baseline_failed` 不进入 live；map 0 条→`map_empty` exit2 不进入 live；live 失败→`live_failed` 且 summary `ok=false`；summary 只从 live report 读取三卸载字段。
- 边界：以上为**代码阅读结论**，非运行证据；`--ready-timeout-ms 1/100`、`--stop-timeout-ms 100`、`hooks_skipped`、强杀 A/B/C、bad map/热更新仍**未真机执行**（见 `docs/计划-T5-C-热更新坏map强杀超时-2026-12-30.md`）；不得据此宣称负向用例通过。
- 状态：产品/H 保持 1.88.96（`4a970c4f…`）；Debug1797/H1796 沿用；E dist 1.88.92–1.88.96；远端 main `137b27b6…`；未 push（本轮 docs 提交后领先 4，下一节点 Round165）；无残留/无 in_progress。
