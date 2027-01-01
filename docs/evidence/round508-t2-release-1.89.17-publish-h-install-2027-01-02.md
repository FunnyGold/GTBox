# Round410 证据：1.89.17 本地发布（publish/Setup/安装 H/H selftest 1911/1911）+ H 真机 sayoko 8 按钮冒烟（r549/r550）

- 日期：2027-01-02；轮次：Round410（goal round 409 自动轮）
- 结论：**1.89.17（M4/Core 收敛 Phase 2）已从 clean HEAD `b81abbec` 完成 publish/Setup 并安装 H；H 隔离 selftest 1911/1911 PASS（含 71 项 G1 管道校验）；H 真机默认路径 sayoko 8 按钮冒烟 8/8、ALL_MATCH True、状态序列与 1.89.16 r545 / 1.89.15 r538 完全一致。未 Release/tag/签名，dist 官方清单仍 1.89.14。**

## 1. 构建与安装（审计 r549）
- 构建提交 `b81abbec0fce10503dbf013f7591ba28d01f5052`（clean；version 1.89.17）。
- `publish.ps1` **exit0**（171,637ms）→ dist\GTBox-1.89.17-win-x64：GTBox.exe **74,740,828B**、gtbox-cli.exe **76,610,985B**，ProductVersion `1.89.17+b81abbec…`；zip **111,905,378B** sha256 `16bdb84fbc36fd6afef7c5b194c8dc1a958854bf6d0e2bb842035c734ae71348`；build-info sourceCommit=b81abbec…。
- `build_setup.ps1` **exit0**（48,176ms；核对 clean commit=b81abbec，version=1.89.17）→ `GTBox-1.89.17-Setup.exe` **100,872,368B** sha256 `6da6c0de6e2664d81cacc4ac310d4d54c32fc5f37e296ce6b42e3e280f7195f8`。
- 静默安装到 `H:\Game\Other\GTBox`：**exit0**（33,146ms）→ H app **74,740,828B** / CLI **76,610,985B** = `1.89.17+b81abbec0fce10503dbf013f7591ba28d01f5052`。
- E dist：复制 1.89.17 Setup/zip；移除最旧 1.89.12 两件 → E dist 保留 **1.89.13, 1.89.14, 1.89.15, 1.89.16, 1.89.17** 五版；旧版产物未改。
- `publish_release.ps1 -Version 1.89.17 -CommitSha b81abbec… -DryRun`：**exit0**（构建时 HEAD/notes 为开发稿）：候选清单 2588B sha256 `3d409bb04b98382807e4f486461b6a3b5813f3a013bb39cf1c476e5774826d40`；未读令牌/未联网/未上传；**notes 构建后更新 → 此候选不用于正式发布**（授权轮需从最终 HEAD 重建或 b81abbec worktree 叠加最新说明 + 重跑 DryRun）。
- **H 隔离 selftest**（`GTBOX_DATA_DIR=r549\h-selftest-data`）：exitcode=0 → **1911 / 1911 PASS**（1.89.16 H 基线 1840 + 71 项 G1 管道校验；G1 管道 `g1_pipe_pass=71`、`g1_pipe_fail=0`；r549/h-selftest.log）。
- `dist/gtbox-update.json` 仍 **1.89.14**（不指向未发布资产）。

## 2. H 1.89.17 真机 UI 冒烟（r550，默认 Stage1 路径未变）
- 操作入口=GTBox 覆盖层“修改”页 8 按钮（UIA + 真实点击）→ `ExecuteRgssModifierAsync` → `RgssInjectionClient.Eval`（legacy -2013、HMAC 会话）→ 真实状态回读；runner 指 H 安装版、隔离 new-engines2、`waitSec=150`；sayoko map96 D 标题 (1,0)，stateBefore 金币 0 / 全关 / 移速 1× / modified 0。
- 结果：**8/8 按钮 ok**（03-gold→10000、04-god true/mod1、05-wall true/mod2、06-restore 全 false/mod0/gold 保留、07-noenc true/mod1、08-speed2 speed2/mod2、09-speed4 speed4/mod2、10-restore 全 false/speed1/mod0/gold 10000）；末状态“金币 10,000 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 96 D 标题 (1,0) · 已修改 0 项”。
- `verify_digests.py`：8 action、8 done、digest_match 8/8 → **ALL_MATCH True**；8 步 parsed 状态序列与 r545（1.89.16）及 r538（1.89.15）**完全一致**（`sequence_equal_to_r545=True`、`sequence_equal_to_r538=True`）。
- 审计 10 行：attach + 8 action 全 ok/evalRc=0 + disable_skip；game PID **29796**、`hostTestExit=0`、`wmClose=true`、elapsed **170.7s**、无残留；真实 `%APPDATA%\Godot` 未写（2026-12-30 17:55）；隔离数据/evidence 与 sayoko 缓存已清。

## 3. 文档/状态
- `docs/release-notes-1.89.17.md` 更新为“本地发布（未 Release/签名）”：含变更、验证矩阵、最终哈希、构建提交、边界（M4 未启用；Release 需授权；notes 变更后需重建/worktree+DryRun）。
- 1.89.16 本地发布说明/产物与 1.89.15 定稿 notes（r542 候选 9556B sha ff048d5d…）未变。
- 未完成/下一步：1.89.17 的正式 Release 未做（需授权；需从最终 HEAD 重建或 worktree 叠加最新说明并 DryRun）；M4 下一步（产品探针资产/命令扩展、`GTBOX_RGSS_G1` 默认 OFF 开关、UI 接线、回退状态机、H G1 ON/OFF 灰度矩阵、g1 审计接入）；下一推送节点 Round415（当前领先 5 个提交 + 本轮文档提交）。
