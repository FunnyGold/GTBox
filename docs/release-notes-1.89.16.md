# GTBox 1.89.16 发布说明（草稿/开发中，2027-01-02）

性质：**M4/Core 收敛 Phase 1（默认不启用，不改现有 Stage1 行为）**——开发中，未打包/未安装 H/未 Release/未签名。

## 变更（1.89.16，开发中）
- 将实验 `experimental/RgssG1M3` 的宿主侧 G1 RGSS 组件迁入产品 `GTBox.Core/Injection`（命名空间 `GTBox.Core.Injection`）：
  - `BridgeOutboundPipeServer`（Host-Outbound 请求发送服务端，CurrentUserOnly 单实例命名管道、超时/停止/坏帧隔离）；
  - `RgssG1CommandChannel`（会话 seq/nonce、签名请求、响应 MAC+nonce/seq/sid/version 绑定、单 in-flight、Faulted/Unknown/busy/timeout_not_started 语义）；
  - `RgssG1Models`（固定命令白名单、capabilities/profile、state 解析与校验、StateDigest 映射、响应绑定校验；speed_set 仅 2|4）；
  - `RgssG1Audit`（g1-named-pipe 审计记录/sink）。
- 原实验工程改为引用 Core 类型（不再自带副本）；Core `InternalsVisibleTo("GTBox.Experimental.RgssG1M3")` 保留 `SendAsync` 仅实验测试可见（产品程序集不暴露）。
- **默认不启用**：产品 `RgssInjectionClient` 仍走 Stage1 远程线程 HMAC（`transport=remote-thread-hmac-sha256`）；`GTBOX_RGSS_G1` 开关、产品探针资产更新（G1 导出/命令扩展）、UI 接线与回退状态机尚未实现（M4 后续轮）。
- 产品 selftest 新增 `TestRgssG1CoreModels`（27 项：命令白名单/负载校验、capabilities、state 校验与摘要口径、响应绑定）。
- 版本六文件升 **1.89.16**（3 csproj + GTBox.iss + publish.ps1 默认版本；README 发布说明链接仍指向已公开版本）。

## 验证（开发中）
- 实验工程 `GTBox.Experimental.RgssG1M3` Release 构建 0 错误；默认测试 **98/98 PASS（ALL_TESTS_PASSED）**（纯模型/响应绑定 + 真实命名管道传输，运行在迁移后的 Core 类型上）。
- 产品 Debug 构建 0 错误；Debug 隔离 selftest **1841/1841 PASS**（原 1814 + 新增 27 项 G1 Core 模型校验；含 1.89.15 既有全部测试）。
- **未打包/未安装 H**：H 仍 `1.89.15+da224948…`；1.89.15 Release 候选/发布说明/产物未变（Release 上传仍需授权）。
