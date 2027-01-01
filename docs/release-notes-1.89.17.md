# GTBox 1.89.17 发布说明（2027-01-02，本地发布；未 Release/签名）

性质：**M4/Core 收敛 Phase 2（默认不启用，不改现有 Stage1 行为）**——已本地 publish/打包并安装 H；未创建 GitHub Release/tag、未签名。

## 变更（1.89.17）
- 产品 selftest 新增 `TestRgssG1OutboundPipe`：将实验工程的测试用 Fake 探针（`SelfTest.G1FakeProbe.cs`，仅 selftest；不加载游戏/DLL、不调用 RGSSEval）与 G1 真实命名管道传输/状态机测试（`SelfTest.RgssG1Transport.cs`，50 个静态 Check 站点经循环展开为 **71 项运行时校验**）移植进 `GTBox.App`，覆盖：
  - 连接取消/内部超时；握手顺序（capabilities 先于 ping 拒绝）、ping/capabilities；真实命名管道 state_read 初始与差异、gold/god/wall/noenc/speed_set 2|4、restore_all 保留 gold、非法 speed_set 发送前拒绝、序号精确；
  - 响应 MAC/nonce/seq 篡改 → Faulted、拒绝后续、无自动重试；请求超时（~300ms 界）、调用方取消、传输 Dispose in-flight → Faulted/拒绝复用；
  - unknown、unknown-after-apply、busy、timeout_not_started、state_read busy 可重试异常等状态机；
  - 审计 sink：transport=g1-named-pipe、kinds attach/ping/capabilities/action/state/stop、stateDigest 与 `RgssAudit.StateDigest` 一致、审计 JSON 不含状态原文/地图名/nonce/mac/payload。
- 版本六文件升 **1.89.17**（3 csproj + GTBox.iss + publish.ps1 默认版本）。
- **默认不启用**：产品 `RgssInjectionClient` 仍走 Stage1 远程线程 HMAC（`transport=remote-thread-hmac-sha256`）；`GTBOX_RGSS_G1` 开关、产品探针资产更新（G1 导出/命令扩展含 teleport/speed 口径）、UI 接线与回退状态机尚未实现（M4 后续轮）。

## 验证
- 实验工程默认测试 **98/98 PASS**（口径不变）；产品 Debug 构建 0 错误；Debug 隔离 selftest **1912/1912 PASS**（1.89.16 基线 1841 + 71 项 G1 管道校验，G1 管道 71/71）。
- 发布构建/安装：从 clean HEAD `b81abbec0fce10503dbf013f7591ba28d01f5052` 运行 `publish.ps1` **exit0**（171,637ms；sourceTreeClean=true）与 `build_setup.ps1` **exit0**（48,176ms）；安装到 H **exit0**（33,146ms）→ H app **74,740,828B** / CLI **76,610,985B** = `1.89.17+b81abbec0fce10503dbf013f7591ba28d01f5052`。
- **H 隔离 selftest 1911/1911 PASS**（1.89.16 基线 1840 + 71 项 G1 管道校验；G1 管道 71/71）。
- **H 真机 UI 冒烟 r550**（sayoko，默认 Stage1 路径）：覆盖层“修改”页 8 按钮真实点击 → 8/8 ok、`verify_digests.py` **ALL_MATCH True**、8 步状态序列与 1.89.16（r545）/1.89.15（r538）**完全一致**、审计 8 条 action 全 ok/evalRc=0；game PID 29796、`hostTestExit=0`、`wmClose=true`、170.7s、无残留。
- 产物：Setup **100,872,368B** sha256 `6da6c0de6e2664d81cacc4ac310d4d54c32fc5f37e296ce6b42e3e280f7195f8`；zip **111,905,378B** sha256 `16bdb84fbc36fd6afef7c5b194c8dc1a958854bf6d0e2bb842035c734ae71348`；E dist 已同步并保留 **1.89.13–1.89.17** 五版。
- 构建时 DryRun（当时 HEAD/notes 为开发稿）：exit0；候选清单 2588B sha256 `3d409bb04b98382807e4f486461b6a3b5813f3a013bb39cf1c476e5774826d40`（审计 r549；未读令牌/未联网/未上传）。本说明在构建后更新 → 若将来正式 Release（需用户授权），须从最终 HEAD 重新构建或从构建提交 `b81abbec…` 干净 worktree 以最新本说明叠加并重跑 DryRun。

## 边界与状态
- **未 Release/tag/签名**；`dist/gtbox-update.json` 仍为 1.89.14 官方清单（不指向 1.89.17 资产）。真实 Release 上传需用户明确授权。
- M4 未启用：默认路径仍 Stage1 远程线程 HMAC；Fake/命名管道自测不含 FPC 真探针、RGSSEval、游戏进程或 GTBox UI（不计入 T2 作弊验收）；`g1-named-pipe` 未接入产品 `RgssAudit`。
- 1.89.16 本地发布说明/产物与 1.89.15 定稿 notes/r542 候选未变（1.89.15 构建提交 `da224948…`；1.89.16 构建提交 `8af41ef6…`；H 已升级为 1.89.17）。
- 既有 T2 验证边界不变（三样本传送/8 按钮见 1.89.15 发布说明与 r527/r528/r533/r534/r536/r537/r538/r541；stateDigest 非 HMAC；HeNTeRia 夹具/无夹具路径均有记录）。
