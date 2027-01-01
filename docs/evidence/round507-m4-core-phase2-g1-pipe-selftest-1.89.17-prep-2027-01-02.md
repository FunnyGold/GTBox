# Round409 证据：M4/Core 收敛 Phase 2——G1 真实命名管道/状态机测试移植进产品 selftest（1.89.17 开发线）

- 日期：2027-01-02；轮次：Round409（goal round 408 自动轮）
- 结论：**产品 selftest 新增 `TestRgssG1OutboundPipe`（Fake 探针 + 真实命名管道 + 命令通道状态机/审计，71 项运行时校验全部 PASS）；产品 Debug 构建 0 错误；Debug 隔离 selftest 1912/1912 PASS（原 1841+71）。版本六文件升 1.89.17（开发中）；默认路径不变（仍 Stage1 远程线程 HMAC）；未打包/未安装 H（H 仍 1.89.16+8af41ef6…），未 Release/签名。**

## 1. 代码改动（M4/Core Phase 2，默认不启用）
- 新增 `src/GTBox.App/SelfTest.G1FakeProbe.cs`：从 `experimental/RgssG1M3/FakeRgssProbeClient.cs` 复制为 `GTBox.App` 命名空间的测试用 C# 假探针（`FakeProbeFault`/`FakeProbeOptions`/`FakeRgssProbeClient`；仅 selftest 使用，不加载游戏/DLL、不调用 RGSSEval、不监听外部连接；补 `using System.IO;`）。实验工程中的 Fake 保留不动。
- 新增 `src/GTBox.App/SelfTest.RgssG1Transport.cs`：将实验 `Program.cs::TransportTestsAsync` 全量移植为 `TestRgssG1OutboundPipe → G1OutboundTransportAsync`（同步包装 `.GetAwaiter().GetResult()`；本地 helper `G1Check(bool,string)`→产品 `Check`、`G1ExpectThrowsAsync<T>`、`G1SessionRunAsync`）。覆盖：
  - 连接取消/内部连接超时（~150ms 有界）；
  - 握手顺序（capabilities 先于 ping 拒绝）、ping pong、capabilities 子集、channel Ready；
  - 真实命名管道状态差异：state_read 初始（gold 0/全关/speed1/modified 0/map96 D 标题/cheatModule）；gold_add_10000、toggle_god、speed_set 2/4、toggle_wall、toggle_no_encounter → modified 4；restore_all 保留 gold 10000；非法 speed_set 1 发送前拒绝且不 Faulted；12 响应序号精确；
  - 响应 MAC/nonce/seq 篡改（3 种 Fault，循环展开）→ `InvalidDataException`、通道 Faulted、拒绝后续、无自动重试；
  - 请求超时（延迟 1200ms/超时 300ms，~300ms 有界）→ TimeoutException/Faulted/无重试；调用方取消（OCE）；传输 Dispose in-flight → Faulted/拒绝复用；
  - 签名 `unknown`（阻断变更直至 state_read 成功；未应用）；`unknown-after-apply`（state_read 见到已应用并清除）；`busy`/`timeout_not_started`（原样返回、Unknown=false、Faulted=false、Ready、显式重试成功且不重复执行）；`state_read` busy → `RgssG1NotStartedException` 可重试、不 Faulted、Unknown 保持；
  - 审计 sink：transport=g1-named-pipe、kinds attach/ping/capabilities/action/state/stop、stateDigest 与 `RgssAudit.StateDigest` 一致、审计 JSON 不含状态原文/地图名/nonce/mac/payload。
- `src/GTBox.App/SelfTest.cs`：`TestRgssG1CoreModels()` 后新增调用 `TestRgssG1OutboundPipe();`。
- 版本六文件升 **1.89.17**（3 csproj Version 1.89.17/FileVersion 1.89.17.0、GTBox.iss AppVersion、publish.ps1 默认版本）+ 新建 `docs/release-notes-1.89.17.md` 草稿。
- 产品默认路径未改：`RgssInjectionClient` 仍 Stage1 远程线程 HMAC；`GTBOX_RGSS_G1` 开关/探针资产/UI 接线/回退状态机仍未实现。

## 2. 验证（审计 r547）
- 产品 Debug 构建：`dotnet build src/GTBox.App/GTBox.App.csproj -c Debug` **exit0**（22,575ms；0 错误/35 警告；`debug-build4.txt`）。过程踩坑：生成脚本首版误用未替换的 body 且重复方法括号（CS1513）→ 重写；复制 Fake 后缺 `using System.IO;`（Stream）→ 补上；最终 exit0。
- 产品 Debug 隔离 selftest（`GTBOX_DATA_DIR=r547\selftest-debug-data`）：exitcode=0 → **结果：通过 1912 / 1912 ✔ 全部通过**；其中 `M4/Core RGSS G1 管道` 校验 **71 项全 PASS**（`g1_pipe_pass=71`、`g1_pipe_fail=0`；50 个静态 `Check` 站点经篡改故障循环等展开为 71 项）；新增前基线 1841（1814 原版 +27 Phase 1）→ 1912=1841+71。
- Debug exe ProductVersion `1.89.17+5baf0341…`（构建时 HEAD 未提交，仅本地验证）。
- 实验工程未改，仍为 Phase 1 验证过的 98/98 PASS 口径。

## 3. 边界/未完成
- Phase 2 仍是**测试/收敛**工作，不改变产品运行时行为；Fake 探针/命名管道测试只覆盖 Core G1 组件与协议状态机，不含 FPC 真探针、RGSSEval、游戏进程或 GTBox UI（不计入 T2 作弊验收）。
- M4 后续（未做）：产品探针资产更新（G1 导出/命令扩展含 teleport/speed 口径）、`RgssInjectionClient` G1 连接/初始化/状态机与 `GTBOX_RGSS_G1` 默认 OFF 开关、`NativeHostWindow` 悬浮层接线、回退规则、H G1 ON/OFF 灰度矩阵、`g1-named-pipe` 接入产品 `RgssAudit`。
- **1.89.17 未打包/未安装 H**：H 仍 `1.89.17` 之前即 `1.89.16+8af41ef6…`（app 74,727,715B/CLI 76,610,985B）；E/G dist 仍 1.89.12–1.89.16；`dist/gtbox-update.json` 仍 1.89.14；1.89.16 本地发布说明/产物未变；1.89.15 定稿 notes 未改（r542 候选 9556B sha ff048d5d… 仍有效）。下一轮 Round410 可：更新 1.89.17 说明后提交→publish/build_setup/安装 H/H selftest（预计 H 1928=1813+27+71?——按产品 H 基线 1813+27+71=1911? 以实际为准）→快速 UI 冒烟（默认路径未变）。
