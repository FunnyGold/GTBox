# GTBox 1.89.17 发布说明（草稿/开发中，2027-01-02）

性质：**M4/Core 收敛 Phase 2（默认不启用，不改现有 Stage1 行为）**——开发中，未打包/未安装 H/未 Release/未签名。

## 变更（1.89.17，开发中）
- 产品 selftest 新增 `TestRgssG1OutboundPipe`：将实验工程的测试用 Fake 探针（`SelfTest.G1FakeProbe.cs`，仅 selftest；不加载游戏/DLL、不调用 RGSSEval）与 G1 真实命名管道传输/状态机测试（`SelfTest.RgssG1Transport.cs`，50 项）移植进 `GTBox.App`，覆盖：
  - 握手顺序（capabilities 先于 ping 拒绝）、ping/capabilities、状态初始/差异、固定命令白名单、gold/god/wall/noenc/speed/restore_all、非法 speed_set 在发送前拒绝；
  - 响应 MAC/nonce/seq 篡改拒绝 → 通道 Faulted 且无自动重试；请求超时（~300ms 界）、调用方取消、传输 Dispose in-flight → Faulted/拒绝复用；
  - unknown（阻断变更直至 state_read 成功）、busy/timeout_not_started（确定未执行、可显式重试、不置 Unknown）、unknown-after-apply、state_read busy 可重试异常；
  - 审计 sink：transport=g1-named-pipe、attach/ping/capabilities/action/state/stop kinds、stateDigest 与 `RgssAudit.StateDigest` 一致、审计不含状态原文/地图名/nonce/mac/payload。
- 版本六文件升 **1.89.17**（3 csproj + GTBox.iss + publish.ps1）。产品默认路径仍 Stage1 远程线程 HMAC；`GTBOX_RGSS_G1` 开关/探针资产/UI 接线/回退状态机仍未实现。

## 验证（开发中）
- 产品 Debug 构建 exit0（0 错误）；Debug 隔离 selftest **1912/1912 PASS**（原 1841 + 新增 71 项 G1 真实命名管道/状态机校验：50 个静态 Check 站点经故障循环展开为 71 项，全部 PASS）。
- 实验工程默认测试 98/98 PASS（不变）。
- **未打包/未安装 H**：H 仍 `1.89.16+8af41ef6…`；1.89.16 本地发布说明/产物未变；1.89.15 候选 r542 未变。
