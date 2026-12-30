# Round263 证据：T5-C 覆盖矩阵收口盘点 + 四桶只读 `--check` 门禁回归

日期：2026-12-31 06:5x；轮次：Round263；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，本轮无代码改动）；非作弊 UI 验收；审计 `r359-t5c-coverage-matrix`。

## 1. 四桶只读 `--check`（H 1.88.99 CLI；未注入/未启动/未碰 APPDATA）
- Justan `godot_4_7_0_justan_x64` exit0 `校验通过（early-inject 计划；仅只读校验）`
- pone `godot_4_6_0_x64` exit0 `校验通过（suspended-inject 计划；仅只读校验）`
- Mobhent `godot_4_7_2_mobhent_x64` exit0 `校验通过（suspended-inject 计划；仅只读校验）`
- GoingFlat `godot_4_4_1_goingflat_x64` exit0 `校验通过（suspended-inject 计划；仅只读校验）`
- 输出保存 `r359/check-*.txt`；结束 `procs=none`。

## 2. T5-C 已验证矩阵（汇总至 Round263）
### 启动前 map（C# `StartupMapFileProblem`；H 1.88.99，r324/r326，15 例）
- 缺失、空、仅空白、仅注释、非法 UTF-8、重复 key、65 条、from128、to256、缺分隔、TAB、NUL、嵌套 `=>`、`#` key、空 from/to：全部 **exit2、不建 state、不启动 injector/目标**；合法 CRLF/注释+有效行通过（selftest）。合法 14 条 LF（r327）与 CRLF（r356）真机 applied 14/14。
### 运行中热更新（新 native injector；r328/r338/r339/r342/r357/r358）
- 合法 LF 新表：success1、generation2、maps15、applied15，新 Start 译文 `text_applied`。
- 合法 **CRLF** 新表（r357）：success1、generation2、applied15，新译文 `text_applied`。
- 坏表均 success0/errors1/generation0、旧 14 表保留、applied14、clean：重复 key、空表、NUL、TAB、孤立 CR、嵌套`=>`、from128、to256、65 条、非法 UTF-8、缺分隔、空 from、空 to、`#` key、CRLF 重复 key、CRLF+NUL。
### 强杀 A/B/C（H 1.88.99）
- A（r334）：强杀宿主 CLI 后 injector/目标继续；stop.control 后 4.58s/0.69s 退出、报告三卸载 true、procs=none。
- B（r335）：强杀 injector 后目标残留；CLI exit1 无 report/不伪造 clean；人工清理副本目标后 procs=none。
- C（r333）：强杀目标后 CLI exit1、injector rc10；报告 module_unloaded/unload_worker_clean/alive_after_* 全 false；procs=none。
### 超时
- `--ready-timeout-ms 1`：Justan 在 1000ms 下限内就绪 exit0 clean（r330）；Mobhent 触发 `bridge 在 1ms 内未就绪` exit1、stop.control 收敛、不伪造 clean（r331）。
- `--stop-timeout-ms 1`：Justan exit1 `安全卸载超时（1ms）；…未杀目标/未伪造 clean`，随后自行收敛 procs=none（r332）。
### hooks_skipped
- native 无 shm 直跑：receipt `hooks_skipped reason=no_shm_channel_requested`、无 hooks_installed、exit0 安全卸载（r344）。
- C# `--run` 分支：审计目录伪 injector 只写 receipt `hooks_skipped/fault_injection_test` → CLI exit1 `hooks_skipped: fault_injection_test`、写 stop.control、无 report、不伪造 clean（r353；测试专用伪 injector，非真实 bridge 故障）。
### `--run` / `--run-project`
- 四桶新 injector 正常路径：Justan（r338，15/15）、pone（r345，捕获182/applied0未命中）、Mobhent（r346，1/1）、GoingFlat（r347，7/7）；均 exit0 clean。
- `--run-project` Justan：复用 baseline capture（r343，status ok/map14/applied14）；自动 baseline（r354，baseline PID23200+live PID3904、status ok、applied14）；失败路径（r355，map_empty/map_failed exit2 不进入 live）。
### 构建与声明
- 固定 PE 时间戳（Round253）：同机同工具链两次独立构建+正式 out 三产物 SHA 完全一致；更新声明/计划哈希；Round256 固定时间戳正式二进制 Justan 冒烟 applied14/14。
- 新 injector 声明：injector `E98D542A…99AD`、DLL `8BBDF214…954D`、host_stub `E8900DB4…535E`；许可声明与 T5 计划一致。

## 3. 仍未完成 / 边界（不宣称全目标完成）
- 跨机器/跨工具链 bit-for-bit 复现未验证（同机同工具链已达成）。
- 真实 bridge 在请求 shm 后产生 `hooks_skipped` 的故障（如 trampoline 分配失败）未注入；C# 分支仅用测试伪 injector receipt 故障注入覆盖。
- `--run-project` 自动 baseline/失败路径仅 Justan；其他三桶未复跑。
- T5-C 之外目标（T5-D 文本覆盖、T5-E 字体 hook、T6/T7 等）未在本轮推进；门槛②（资源嵌入/完整性）仍未产品化。
- 非作弊 UI 验收；无代码改动、未升版、未 push（下一节点 Round265，记录提交领先10）。
