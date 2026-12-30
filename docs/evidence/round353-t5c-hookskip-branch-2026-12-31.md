# Round257 证据：C# `GodotNativeSession` 的 `hooks_skipped` 分支故障注入实测（伪 injector 只写 receipt，不启动游戏）

日期：2026-12-31 06:2x；轮次：Round257；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，本轮无代码改动）；非作弊 UI 验收；审计 `r353-t5c-hookskip-branch`。

## 1. 目的与设置
- Round248 验证了 native bridge 在未请求 shm 时的 `hooks_skipped/no_shm_channel_requested` 事件；但 C# `--run` 始终请求 shm，其 `hooks_skipped` 处理分支仍未触发。本轮用审计目录内**测试用伪 injector** 故障注入该分支。
- 伪 injector：`r353-t5c-hookskip-branch/fake_injector/`（仅用于测试，独立 .NET 10 console，不进入产品/CSproj/发布）；解析 `--receipt` 后写入 `{"schema":1,"event":"hooks_skipped","reason":"fault_injection_test"}`，sleep 300ms 后退出；**不调用 CreateProcess/不启动任何游戏、不加载 DLL**。
- 命令：`H:\Game\Other\GTBox\gtbox-cli.exe godotnative --run --game "E:\Other\Game\F95Zon\未玩\JustanNPC0.2\JustanNPC_0.2.exe" --injector <伪injector.exe> --dll <G 实验桥DLL> --state-dir <r353\state> --observe-ms 1000 --ready-timeout-ms 5000 --stop-timeout-ms 5000`。游戏 exe 仅用于 C# 只读精确桶校验（未启动）。

## 2. 实测结果（`run-hookskip-branch.out.txt`、`state/`）
- **CLI exit1**；输出：
  - `已启动 injector pid=22924（godot_4_7_0_justan_x64，early-inject）；state_dir=…\r353…\state`
  - **`失败：hooks_skipped: fault_injection_test`**
  - `结果：会话失败（未伪造 clean；详见上方错误/状态目录日志）`
- state 文件：`receipt.jsonl` 69B（即上述 hooks_skipped 事件）、`stop.control` 5B（C# 写入终止控制）、`injector.out.log`/`injector.err.log` 0B；无 `injection.json`、无 clean report。
- 结束 `procs=none`（伪 injector 已退出；未启动真实 injector/目标）。
- 结论：C# `GodotNativeSession.Run` 实际处理了 receipt 中 `hooks_skipped` 事件，立即以 `hooks_skipped: <reason>` 失败返回 exit1，未等待完整 observe、未伪造 clean，并写入 stop.control；C# 分支已覆盖。

## 3. 边界与数据保护
- 该测试使用测试专用伪 injector 注入 receipt 故障，不代表真实 native bridge 会以该 reason 失败（真实 native `hooks_skipped` 已由 Round248 以 no_shm_channel_requested 实测）；也不覆盖真实 bridge 在 shm 下产生 hooks_skipped 的故障（如 trampoline 分配失败）。
- 伪 injector 不启动游戏/不写 APPDATA/不加载 DLL；Justan exe 仅只读校验；未触碰 H 安装/APPDATA/真实用户数据；无残留进程。
- 非作弊 UI 验收；无产品代码改动、未升版、未 push（下一节点 Round265，记录提交领先4）。
