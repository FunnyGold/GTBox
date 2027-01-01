# Round408 证据：1.89.16 本地发布（publish/Setup/安装 H/H selftest）+ H 真机 sayoko 8 按钮冒烟（r544/r545）

- 日期：2027-01-02；轮次：Round408（goal round 407 自动轮）
- 结论：**1.89.16（M4/Core 收敛 Phase 1）已从 clean HEAD `8af41ef6` 完成 publish/Setup 并安装 H；H 隔离 selftest 1840/1840 PASS；H 真机默认 Stage1 路径 sayoko 8 按钮冒烟 8/8、ALL_MATCH True、状态序列与 1.89.15 r538/r522 完全一致。未 Release/tag/签名，dist 官方清单仍 1.89.14。**

## 1. 构建与安装（审计 r544）
- 构建提交 `8af41ef6cea2dc07fdd5d4a5c50e0d637198399c`（clean；version 1.89.16）。
- `publish.ps1` **exit0**（175,127ms）→ `dist\GTBox-1.89.16-win-x64`：GTBox.exe **74,727,715B**、gtbox-cli.exe **76,610,985B**，ProductVersion `1.89.16+8af41ef6…`；`GTBox-1.89.16-win-x64.zip` **111,883,030B** sha256 `60f6d1c1b6be0f679088eea82a2b87d8e19dcc61d4e35e2d1f2073eb4cf326fe`；build-info sourceCommit=8af41ef6…。
- `build_setup.ps1` **exit0**（48,337ms；核对 clean commit=8af41ef6，version=1.89.16）→ `GTBox-1.89.16-Setup.exe` **100,849,708B** sha256 `2f589ff62c9d721d30d3bae159ff320fa18cd8373912d362fe8f5997ad3839cf`。
- 静默安装到 `H:\Game\Other\GTBox`：**exit0**（33,174ms）→ H app **74,727,715B** / CLI **76,610,985B** = `1.89.16+8af41ef6cea2dc07fdd5d4a5c50e0d637198399c`。
- E dist：复制 1.89.16 Setup/zip；移除最旧 1.89.11 两件 → E dist 保留 **1.89.12, 1.89.13, 1.89.14, 1.89.15, 1.89.16** 五版；1.89.15 产物未改。
- `publish_release.ps1 -Version 1.89.16 -CommitSha 8af41ef6… -DryRun`：**exit0**（构建时 HEAD/notes 为开发稿）：候选清单 2862B sha256 `09035f1a1c7c8a726cb023a8306f189caca7b8025349fef8aea4d73cdc1b1185`；未读令牌/未联网/未上传；**因 notes 在构建后更新，此候选不用于正式发布**（授权轮需重新构建或从 8af41ef6 worktree 用最新说明叠加 + 重跑 DryRun）。
- H 隔离 selftest（`GTBOX_DATA_DIR=r544\h-selftest-data`）：`H:\Game\Other\GTBox\GTBox.exe --selftest` **exitcode=0** → **1840 / 1840 PASS**（1.89.15 H 基线 1813 + 27 项 G1 Core 校验；r544/h-selftest.log）。
- `dist/gtbox-update.json` 仍 **1.89.14**（G/E 一致；不指向未发布资产）。

## 2. H 1.89.16 真机 UI 冒烟（r545，默认 Stage1 路径未变）
- 操作入口=GTBox 覆盖层“修改”页 8 按钮（UIA 定位 + 真实点击）→ `ExecuteRgssModifierAsync` → `RgssInjectionClient.Eval`（legacy -2013、HMAC 会话）→ 真实状态回读；runner 指 H 安装版、隔离 new-engines2、`waitSec=150`；条目 odyssey：sayoko 到 map96 D 标题 (1,0)，stateBefore“金币 0 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 96 D 标题 (1,0) · 已修改 0 项”。
- 结果：**8/8 按钮 ok**（03-gold→gold 10000；04-god→god true/mod1；05-wall→wall true/mod2；06-restore→全 false/mod0/gold 保留；07-noenc→noenc true/mod1；08-speed2→speed2/mod2；09-speed4→speed4/mod2；10-restore→全 false/speed1/mod0/gold 10000）；末状态“金币 10,000 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 96 D 标题 (1,0) · 已修改 0 项”。
- `verify_digests.py`：8 action、8 done、digest_match 8/8 → **ALL_MATCH True**；8 步 parsed 状态序列与 r538（1.89.15）和 r522 **完全一致**（`sequence_equal_to_r538=True`、`equal_to_r522=True`）。
- 审计 10 行（attach + 8 action 全 ok/evalRc=0 + disable_skip）；game PID **70344**、`hostTestExit=0`、`wmClose=true`、elapsed **170.9s**、无残留；真实 `%APPDATA%\Godot` 未写（最新 2026-12-30 17:55）；隔离数据/evidence 与 sayoko 缓存已清。

## 3. 文档/状态
- `docs/release-notes-1.89.16.md` 更新为“本地发布（未 Release/签名）”：含变更、验证矩阵、最终哈希、构建提交、边界（M4 未启用；Release 需授权；notes 变更后 DryRun 刷新要求）。
- 1.89.15 发布候选未受影响：`docs/release-notes-1.89.15.md` 未改（r542 候选 9556B sha `ff048d5d…e96d803` 仍有效；构建提交 da224948…；1.89.15 Setup/zip 未变）。
- 未完成/下一步：1.89.16 的正式 Release 未做（需授权、需从最终 HEAD 重建或 worktree 叠加最新说明并 DryRun）；M4 下一步（产品探针资产/命令扩展、默认 OFF 开关、UI 接线、回退状态机、H 灰度矩阵、g1 审计接入）；下一推送节点 Round415（当前领先 3 个提交 + 本轮文档提交）。
