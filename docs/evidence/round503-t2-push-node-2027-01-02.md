# Round405 T2 推送节点记录（2027-01-02）：从 E 推送 GitHub main（1.89.15 定稿/重建与验证矩阵、传送审计、看门狗故障注入、三样本传送与 8 按钮、最终复核）

- 日期：2027-01-02
- 轮次：文档 Round405（goal round 404 自动轮；推送节点，Round395 后第 10 轮）
- 范围：仅本地 Git 推送；**未创建 Release/tag、未签名、未上传资产**；H 为 **1.89.15+da2249483115a31d5f2f46df3e6752087b2e3f73**；`dist/gtbox-update.json` 官方清单仍为 1.89.14（Release 上传需用户明确授权）。

## 1. 推送核对与结果
- 推送前：G/E HEAD `041beabf` clean；E `origin/main..main`=**13**；远端 main `8291c931ed13a104c5f207af358b4a8bfe4690df`；merge-base 相同（无分叉）。
- 从 E 镜像执行 `git push origin main`：**成功 `8291c931..041beabf  main -> main`**（`push_exit=0`）。
- 推送后远端 main：**`041beabfb710d0fd906236dd9b3f3f57b97a6367`**；E `origin/main` 与 E HEAD 相同；`ahead_after=0`；E clean。
- 本推送记录提交在推送后创建：本地再领先 1 个提交，按节奏留待下一节点 **Round415** 推送。
- 推送前状态：H app 74,708,771B / CLI 76,562,345B = `1.89.15+da224948…`；E dist 1.89.11–1.89.15；G/E 1.89.15 Setup 100,803,977B sha `ef2726cf…`、zip 111,802,039B sha `d243dba8…` 一致；G/E `dist/gtbox-update.json` 均 1.89.14 且一致；真实 Godot APPDATA 2026-12-30 17:55；无残留进程；worktree 仅主仓与历史 `gtbox-ntragent-wt`。

## 2. 推送的 13 个提交（8291c931..041beabf）
| 提交 | 摘要 |
|---|---|
| `ce6f6d97` | Round395 推送节点记录（上一节点） |
| `bb8daab5` | Round396：1.89.15 候选更新清单（不覆盖 dist）+ publish_release DryRun 阻断（1146ff12≠HEAD） |
| `29d6f507` | 1.89.15 从 clean HEAD bb8daab5 重建（zip/Setup）+ H 安装 + H selftest 1813/1813 + DryRun r524 |
| `fd0cffac` | T2 传送审计：overlay Map 传送写 bridge-audit action（overlay:map:teleport/map_teleport、evalRc/result/stateDigest、target/observed）+ 主机日志 |
| `da224948` | 修复传送审计线程安全：Task.Run 不调 UI 绑定 LogRgss，新增 LogRgssSafe（官方构建提交） |
| `187e8c1e` | 1.89.15 定稿发布说明 + Round398 文档；从 clean HEAD da224948 重建（zip 111,802,039B/Setup 100,803,977B）；H selftest 1813/1813；r527 sayoko/r528 rux 审计复核 |
| `1571c299` | 看门狗受控黑屏故障注入 r529/r530（FORCE_DARK）：attach→watchdog_abort→disable、无 live-map、按钮禁用、RunAuth/AuthInit -2019、Run -2013；r531 DryRun 演练 |
| `7edb9db4` | rux 读档自由地图成功传送（第二样本 r533，map97 ラスボス部屋 (12,23)→(10,5)，审计 digest bb4328e9…；r532 fail1） |
| `6764bb25` | HeNTeRia 夹具读档自由地图成功传送（第三样本 r534，map59 Casio's Room (11,7)→(10,5)，审计 digest d57d4d37…） |
| `5146b3a5` | 最终构建 da224948 三样本 8 按钮回归：r538 sayoko 8/8+ALL_MATCH True+序列=r522、r536 rux 8/8（金币 99,648,835→99,658,835）、r537 HeNTeRia 8/8（金币 42→10,042）；r535 fail1 |
| `635a9d7d` | Round403：r539 只读复核 55/55 PASS ALL_OK True + 当前定稿 notes 的 da224948 worktree DryRun exit0（候选 8819B sha 870fdec6…，notes 规范化 sha fd083990…） |
| `36ec1103` | Round403 文档：r539 notes 哈希口径澄清（候选 notes=规范化文本 fd083990…；文件字节 e4887dcc…） |
| `041beabf` | Round404：Round405 推送前最终核对（G/E clean、ahead 12→13、远端/ H/ E dist/ APPDATA/ 候选与 notes 一致） |

## 3. 已推送的 1.89.15 验证口径（截至 Round405）
- 1.89.15 构建提交 `da224948…`（产品源码含传送状态核对 + 传送 action 审计 + LogRgssSafe 修复）；H `1.89.15+da224948…`；Debug selftest 1814/1814、H selftest 1813/1813；E dist 1.89.11–1.89.15。
- r539 只读复核 **55/55 PASS、ALL_OK True**：三样本传送成功 r527/r533/r534（Toast 1.5s、live-map、审计 ok、stateDigest 独立重算一致：84e31747… / bb4328e9… / d57d4d37…）；rux 失败提示 r528（3.0s、failed、observed (20,9)、f62e2510…）；三样本 8 按钮 r536/r537/r538（8/8、verify_digests 重跑 ALL_MATCH True）；看门狗 r529/r530（attach→watchdog_abort→disable、RunAuth/AuthInit -2019、Run -2013）。
- Release 候选（r539，当前定稿 notes）：8819B sha256 `870fdec6c7d24de950d4b09100dfda397a65b7e2bbb2c0fde75a26145b5be239`，sourceCommit `da224948…`，notes 规范化 sha `fd083990…`（与当前 release-notes-1.89.15.md 一致）；未读令牌/未联网/未上传。

## 4. 未完成/边界
- **未 Release/tag/签名**；`dist/gtbox-update.json` 仍 1.89.14（不指向尚不存在的 1.89.15 资产）。真实 Release 上传需用户明确授权；授权轮按 r539 步骤在 `da224948` worktree 用当前定稿 notes 执行并回查三资产 digest，notes 若再改须重跑 DryRun。
- 验证边界：三样本传送成功各 1 个最终构建干净 run（sayoko 另有 r522 跨构建序列一致）；HeNTeRia 成功用隔离副本夹具读档（Save65→槽1，原件未改、测后移除）；stateDigest 为 SHA-256 非 HMAC；审计仍 Stage1 `transport=remote-thread-hmac-sha256`，RGSS 数据面未接 G1 命名管道；Stage2/M4、`RgssInjectionClient` 卸载边界未做。
- 下一节点 Round415（再推 10 轮）；当前记录提交后 `origin/main..HEAD`=1。
