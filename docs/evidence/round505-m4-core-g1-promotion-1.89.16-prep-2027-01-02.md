# Round407 证据：M4/Core 收敛 Phase 1——G1 宿主组件迁入 GTBox.Core + 产品 selftest，开启 1.89.16 开发线（2027-01-02）

- 日期：2027-01-02；轮次：Round407（goal round 406 自动轮）
- 结论：**将实验 `experimental/RgssG1M3` 的 4 个宿主侧 G1 组件迁入产品 `GTBox.Core/Injection`（命名空间 `GTBox.Core.Injection`），实验工程改为引用 Core 类型并保持测试通过（默认测试 98/98 PASS）；产品 selftest 新增 27 项 G1 Core 纯模型/响应绑定校验，Debug 构建 0 错误、Debug 隔离 selftest 1841/1841 PASS（原 1814+27）；版本六文件升 1.89.16 并新建开发中发布说明草稿。默认路径不变（仍 Stage1 远程线程 HMAC），未打包/未安装 H（H 仍 1.89.15+da224948…），未 Release/签名。**

## 1. 代码改动（M4/Core 收敛 Phase 1，默认不启用）
- `git mv` 实验 → 产品 Core（命名空间 `GTBox.Experimental.RgssG1M3` → `GTBox.Core.Injection`）：
  - `experimental/RgssG1M3/BridgeOutboundPipeServer.cs` → `src/GTBox.Core/Injection/BridgeOutboundPipeServer.cs`（Host-Outbound 请求发送服务端：CurrentUserOnly 单实例命名管道、连接/请求超时、坏帧/停止隔离；`SendAsync` 保持 `internal`）
  - `experimental/RgssG1M3/RgssG1CommandChannel.cs` → `src/GTBox.Core/Injection/RgssG1CommandChannel.cs`（seq/nonce、签名请求、响应 MAC+nonce/seq/sid/version 绑定、单 in-flight、Faulted/Unknown/busy/timeout_not_started 语义）
  - `experimental/RgssG1M3/RgssG1Models.cs` → `src/GTBox.Core/Injection/RgssG1Models.cs`（固定命令白名单/speed_set 2|4、capabilities/profile、state 解析校验、StateDigest 映射、响应绑定校验）
  - `experimental/RgssG1M3/RgssG1Audit.cs` → `src/GTBox.Core/Injection/RgssG1Audit.cs`（g1-named-pipe 审计记录/`IRgssG1AuditSink`）
- `src/GTBox.Core/Properties/AssemblyInfo.cs`：新增 `[assembly: InternalsVisibleTo("GTBox.Experimental.RgssG1M3")]`（仅让实验测试调用 Core 的 `SendAsync`；产品程序集不暴露）。
- 新增 `src/GTBox.App/SelfTest.RgssG1.cs::TestRgssG1CoreModels()`（27 项）并在 `SelfTest.cs` 的 `TestG1Session()` 后调用：命令负载 11 项（含 speed_set 1/3/空 拒绝、未知命令、额外参数、未知字段、坏 JSON）、capabilities 5 项（往返、额外操作、未知/重复字段、audit/max_in_flight）、state 7 项（往返含中文 mapName、缺字段、modified 不一致/与标志不一致、速度越界、不完整 JSON、摘要与 `RgssAudit.StateDigest` 一致且 64 位）、响应绑定 4 项（valid、nonce/seq 不匹配即使 MAC 有效也拒绝、MAC 篡改拒绝）。
- 版本六文件升 **1.89.16**：`GTBox.App/Cli/Core.csproj`（Version 1.89.16 / FileVersion 1.89.16.0）、`dist/setup_pkg/GTBox.iss`（AppVersion）、`publish.ps1` 默认版本；新建 `docs/release-notes-1.89.16.md`（草稿/开发中；未打包/未安装/未 Release）。
- **未接产品默认路径**：`RgssInjectionClient` 仍走 Stage1 远程线程 HMAC（`transport=remote-thread-hmac-sha256`）；`GTBOX_RGSS_G1` 开关、产品探针资产更新（G1 导出/命令扩展，含 teleport 缺口）、UI 接线与回退状态机仍未实现（M4 后续轮）。

## 2. 验证（审计 r543）
- **实验工程** `experimental/RgssG1M3/GTBox.Experimental.RgssG1M3.csproj`（引用迁移后 Core）：Release 构建 **exit0**（7,429ms）；默认测试（无参：模型/响应绑定/真实命名管道传输，使用 `FakeRgssProbeClient`）**RESULT passed=98 failed=0 → ALL_TESTS_PASSED**（3,332ms；输出 `exp-pure-tests.txt`，日志 `exp-build2.txt`）。
- **产品 Debug 构建**：`dotnet build src/GTBox.App/GTBox.App.csproj -c Debug` **exit0**（17,798ms；0 错误/35 警告；`debug-build2.txt`；期间修复 `SelfTest.RgssG1.cs` 缺 `using GTBox.Core;`）。
- **产品 Debug 隔离 selftest**：`GTBOX_DATA_DIR=r543\selftest-debug-data` → **exitcode=0，结果：通过 1841 / 1841 ✔ 全部通过**（1.89.15 既有 1814 + 新增 27 项；日志 `selftest-debug.log`；新增项全 PASS 抽样见输出）。
- 产品 `ProductVersion=1.89.16+f117c139…`（Debug exe 195,072B，构建时 HEAD 未提交）。
- 未打包/未安装 H：H 仍 `1.89.15+da2249483115a31d5f2f46df3e6752087b2e3f73`（74,708,771B / 76,562,345B）；G/E dist 仍 1.89.11–1.89.15（1.89.15 Setup/zip 未变）；`dist/gtbox-update.json` 仍 1.89.14；1.89.15 定稿 notes 未改（r542 候选 9556B sha `ff048d5d…e96d803` 仍对应当前 release-notes-1.89.15.md）。

## 3. 边界/未完成
- 本轮是 M4/Core 收敛的 Phase 1（宿主侧纯组件入库 + 覆盖），**不改变任何运行时行为**：产品没有启用 G1 模式，没有新探针资产，没有 UI 生效；G1 实验的 FPC 真机/队列/并发验证仍是对实验探针与实验 harness（非 GTBox UI 验收），不计入 T2 作弊验收。
- 后续 M4 步骤（未做）：产品探针资产更新（7+ 导出与 G1InitV2/命令扩展含 teleport/speed 1..4 决策）、`RgssInjectionClient` G1 连接/初始化/状态机与默认 OFF 开关、`BridgeOutboundPipeServer`/`RgssG1CommandChannel` 与 `NativeHostWindow` 悬浮层按钮/状态/传送接线、回退规则（仅会话未建立/清理成功后回退，unknown 绝不双发）、H 真机灰度与回退矩阵（G1 ON/OFF）、`g1-named-pipe` 审计接入 `RgssAudit`。
- 1.89.16 处于开发中：仅 Debug 构建+selftest；未打包/未安装/未更新 dist/E dist/未 Release/签名。H 仍 1.89.15；下一轮 Round408 可更新 1.89.16 说明、commit 后 publish/build_setup/安装 H/H selftest（或继续 M4 下一步）。
- 1.89.15 Release 上传仍需用户明确授权（r542 候选对应当前 notes）。
