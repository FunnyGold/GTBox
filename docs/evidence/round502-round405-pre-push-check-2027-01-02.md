# Round404 证据：Round405 推送前最终核对（2027-01-02）

- 日期：2027-01-02；轮次：Round404（goal round 403 自动轮）；无产品/探针/H 改动、无新 UI 运行。
- 结论：**推送前各核对项全部通过；G/E `36ec1103` clean 且同步，`origin/main..HEAD`=12（本轮核对记录提交后 13）；远端 GitHub main `8291c931ed13a104c5f207af358b4a8bfe4690df`；H `1.89.15+da224948…`；E dist 1.89.11–1.89.15；r539 发布候选与当前 notes 有效一致。Round405 从 E 镜像推送 GitHub main。**

## 1. 推送前核对结果
- **G/E**：G `36ec1103` clean；E `36ec1103` clean；G origin=`E:\LinShi\AI\DSH\软件\GTBox`，E origin=`https://github.com/FunnyGold/GTBox.git`；E `origin/main`=`8291c931ed13a104c5f207af358b4a8bfe4690df`。
- **待推送**：`git ls-remote origin refs/heads/main` = `8291c931ed13a104c5f207af358b4a8bfe4690df`；`ahead=12`；`merge-base`=`8291c931…`（无分叉）。12 个提交（`origin/main..HEAD`，按时间）：`ce6f6d97`（Round396 update 候选/HEAD 不一致）、`bb8daab5`（Round396）、`29d6f507`（1.89.15 重建 bb8daab5）、`fd0cffac`（传送审计）、`da224948`（LogRgssSafe 线程安全修复/官方构建提交）、`187e8c1e`（1.89.15 定稿说明+Round398）、`1571c299`（看门狗故障注入 r529/r530 + r531 DryRun）、`7edb9db4`（rux 第二样本 r533）、`6764bb25`（HeNTeRia 第三样本 r534）、`5146b3a5`（最终构建三样本 8 按钮 r536/r537/r538）、`635a9d7d`（Round403 矩阵复核 r539 + DryRun 刷新）、`36ec1103`（r539 notes 哈希口径澄清）。本轮核对记录提交后为 **13** 个提交，Round405 推送范围 `8291c931..<新HEAD>`。
- **H**：`H:\Game\Other\GTBox` app 74,708,771B / CLI 76,562,345B，均 `1.89.15+da2249483115a31d5f2f46df3e6752087b2e3f73`。
- **E dist**：版本 `1.89.11, 1.89.12, 1.89.13, 1.89.14, 1.89.15`（5 版）；G/E 的 `GTBox-1.89.15-Setup.exe` 均 100,803,977B sha256 前缀 `ef2726cf66b31e4d`、`GTBox-1.89.15-win-x64.zip` 均 111,802,039B 前缀 `d243dba8e29a54e7`；G/E `dist/gtbox-update.json` 均 1.89.14 且文件哈希一致（**未 Release，官方清单不指向尚不存在的 1.89.15 资产**）。
- **notes/候选**：`docs/release-notes-1.89.15.md` 原始字节 sha256 `e4887dcc…`、规范化文本 sha256 `fd083990a77a355da97066cc5352397ec3113c029ac165266a3015de510af72f`；r539 候选（8819B，sha256 `870fdec6c7d24de950d4b09100dfda397a65b7e2bbb2c0fde75a26145b5be239`，sourceCommit `da224948…`）内 notes 规范化 sha 与当前 notes **一致**（含 r527/r538 等最终矩阵），r539 `manifest-sha256.txt` 6/6 条目校验通过。
- **环境**：worktree 仅主仓 `G:\AI\DeepSeek\GTBox` 与历史 `G:\AI\DeepSeek\gtbox-ntragent-wt`；真实 `%APPDATA%\Godot` 最新写入仍 2026-12-30 17:55；无残留进程（GTBox/gtbox-cli/Game/rux/sayoko/hent 均为空）；E 工作树 clean。

## 2. Round405 推送计划与边界
- 从 E 镜像执行 `git -C E push origin main`（非 force），随后核对远端 main = 本地 E HEAD 与 `ahead_after=0`，创建 Round405 推送记录（按惯例该记录提交留在本地，下一节点 Round415 推送）。
- 本次推送**仅本地 Git 推送**：不 Release/tag、不签名、不上传资产；`dist/gtbox-update.json` 保持 1.89.14；真实 Release 上传仍需用户明确授权（授权轮按 r539 步骤在 `da224948` worktree 用当前定稿 notes 执行并回查三资产 digest；若 notes 再改须重跑 DryRun）。
- 已完成的 1.89.15 验证口径不变：r539 只读复核 55/55 PASS、三样本传送成功 r527/r533/r534、失败提示 r528、三样本 8 按钮 r536/r537/r538、看门狗 r529/r530、H selftest 1813/1813、Debug selftest 1814/1814；边界（HeNTeRia 夹具读档、各 1 个最终构建干净 run、stateDigest 非 HMAC、仍 Stage1 远程线程 HMAC、Stage2/M4 未做）见 r539 与 release-notes。
