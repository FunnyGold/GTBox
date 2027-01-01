# GTBox 1.89.16 发布说明（2027-01-02，本地发布；未 Release/签名）

性质：**M4/Core 收敛 Phase 1（默认不启用，不改现有 Stage1 行为）**——已本地 publish/打包并安装 H；未创建 GitHub Release/tag、未签名。

## 变更（1.89.16）
- 将实验 `experimental/RgssG1M3` 的宿主侧 G1 RGSS 组件迁入产品 `GTBox.Core/Injection`（命名空间 `GTBox.Core.Injection`）：
  - `BridgeOutboundPipeServer`（Host-Outbound 请求发送服务端，CurrentUserOnly 单实例命名管道、超时/停止/坏帧隔离；`SendAsync` 保持 internal）；
  - `RgssG1CommandChannel`（seq/nonce、签名请求、响应 MAC+nonce/seq/sid/version 绑定、单 in-flight、Faulted/Unknown/busy/timeout_not_started 语义）；
  - `RgssG1Models`（固定命令白名单 speed_set 2|4、capabilities/profile、state 解析校验、StateDigest 映射、响应绑定校验）；
  - `RgssG1Audit`（g1-named-pipe 审计记录/sink）。
- 原实验工程改为引用 Core 类型（不再自带副本）；Core `InternalsVisibleTo("GTBox.Experimental.RgssG1M3")` 仅保留 `SendAsync` 给实验测试（产品程序集不暴露）。
- **默认不启用**：产品 `RgssInjectionClient` 仍走 Stage1 远程线程 HMAC（`transport=remote-thread-hmac-sha256`）；`GTBOX_RGSS_G1` 开关、产品探针资产更新（G1 导出/命令扩展，teleport 缺口与 speed 口径）、UI 接线与回退状态机尚未实现（M4 后续轮）。
- 产品 selftest 新增 `TestRgssG1CoreModels`（27 项：命令白名单/负载校验、capabilities、state 校验与摘要口径、响应绑定）。
- 版本六文件升 **1.89.16**（3 csproj + GTBox.iss + publish.ps1 默认版本）。

## 验证
- 实验工程 `GTBox.Experimental.RgssG1M3` Release 构建 exit0；默认测试 **98/98 PASS（ALL_TESTS_PASSED）**（模型/响应绑定/真实命名管道传输，迁移后的 Core 类型）。
- 产品 Debug 构建 0 错误；Debug 隔离 selftest **1841/1841 PASS**（原 1814 + 新增 27 项）。
- 发布构建/安装：`publish.ps1` exit0（175,127ms；clean HEAD `8af41ef6cea2dc07fdd5d4a5c50e0d637198399c`，sourceTreeClean=true）、`build_setup.ps1` exit0（48,337ms）；安装到 H exit0（33,174ms）→ H app **74,727,715B** / CLI **76,610,985B** = `1.89.16+8af41ef6cea2dc07fdd5d4a5c50e0d637198399c`；H 隔离 selftest **1840/1840 PASS**（含 27 项 G1 Core 校验）。
- H 真机 UI 冒烟 r545（sayoko，默认 Stage1 路径）：覆盖层“修改”页 8 按钮真实点击 → 8/8 ok、`verify_digests.py` **ALL_MATCH True**、8 步状态序列与 1.89.15 的 r538/r522 **完全一致**、审计 8 条 action 全 ok/evalRc=0；game PID 70344、`hostTestExit=0`、`wmClose=true`、170.9s、无残留。
- 产物：Setup **100,849,708B** sha256 `2f589ff62c9d721d30d3bae159ff320fa18cd8373912d362fe8f5997ad3839cf`；zip **111,883,030B** sha256 `60f6d1c1b6be0f679088eea82a2b87d8e19dcc61d4e35e2d1f2073eb4cf326fe`；E dist 已同步并保留 **1.89.12–1.89.16** 五版。
- 构建时 DryRun（当时 HEAD/notes 为开发稿）：exit0；候选清单 2862B sha256 `09035f1a1c7c8a726cb023a8306f189caca7b8025349fef8aea4d73cdc1b1185`（审计 r544；未读令牌/未联网/未上传）。本说明在构建后更新，正式 Release 前需从最终 HEAD 重新构建或从构建提交 `8af41ef6…` 干净 worktree 以最新本说明叠加并重跑 DryRun。

## 边界与状态
- **未 Release/tag/签名**；`dist/gtbox-update.json` 仍为 1.89.14 官方清单（不指向 1.89.16 资产）。真实 Release 上传需用户明确授权。
- M4 未启用：默认路径仍 Stage1 远程线程 HMAC；G1 FPC 真机/队列测试仍是实验 harness（非 GTBox UI 验收，不计入 T2 作弊验收）；`g1-named-pipe` 未接入 `RgssAudit`。
- 1.89.15 发布候选独立保留（构建提交 `da224948…`，其定稿 notes 与 r542 候选未改）；H 已升级为 1.89.16（1.89.15 notes 中 H 版本为当时验证记录）。
- 既有 T2 验证边界不变（三样本传送/8 按钮见 1.89.15 发布说明与 r527/r528/r533/r534/r536/r537/r538/r541；stateDigest 非 HMAC；HeNTeRia 夹具/无夹具路径均有记录）。
