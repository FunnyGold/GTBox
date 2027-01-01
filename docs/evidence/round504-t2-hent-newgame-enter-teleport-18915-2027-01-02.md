# Round406 证据：HeNTeRia 无夹具 New Game 路径到达自由地图并 UI 传送成功（r540/r541，H 1.89.15+da224948）+ Release 候选 r542 刷新

- 日期：2027-01-02；轮次：Round406（goal round 405 自动轮）；产品/探针/H 未改（H 仍 `1.89.15+da2249483115a31d5f2f46df3e6752087b2e3f73`；本轮无代码提交，仅更新 release-notes 边界 + 文档）。
- 结论：**HeNTeRia 不再依赖夹具存档**——无存档 New Game 路径：标题 ENTER → map221「Skip Intro」(10,13) → 约 40 次真实 ENTER 后转移到自由地图 map59「Casio's Room」(12,7,d2) → 再 30 次真实 ENTER 推进后续剧情对话 → 覆盖层“地图”页 X/Y=10/5 + 真实点击「传送到坐标」→ 玩家 **(12,7)→(10,5)**、1.5s 捕获原成功 Toast、审计 ok/stateDigest 独立重算一致；`hostTestExit=0`、230.44s、无残留。r540 同路径在转移后立即传送（对话仍占用）→ 3.0s 失败提示、玩家仍 (12,7)、审计 failed（独立重算一致），保留对照。

## 1. 方法
- 操作入口=GTBox 覆盖层“地图”标签 → 滚轮至可见 → X/Y Edit 输入 **10/5**（UIA 读回 `10/5`）→ 真实点击「传送到坐标」；runner 指 H 安装版、隔离 new-engines2 数据/home/游戏副本、`GTBOX_RGSS_INJECT=1`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`、`waitSec=200/210`；legacy `GTBoxRgssRun` -2013、HMAC 会话。
- HeNTeRia 副本根无 `Save*.rvdata2`（本轮未使用任何存档夹具）；标题默认 ENTER → New Game → map221 Skip Intro（0/625 可通行、EV001 自动事件、玩家 (10,13,d2)）。连续真实 ENTER（0.72s 间隔）推进；live-map 轮询每 5 次记录。
- 注入桥 `RgssInjectionClient.Eval("$game_player.reserve_transfer($game_map.map_id, 10, 5, $game_player.direction)")`。

## 2. r540 首跑（转移成功但立即传送失败，保留对照，manifest 49）
- game PID **21120**、session **8a30bac22ffab310**；`hostTestExit=0`、`wmClose=true`、elapsed 220.37s。
- introSteps：i=0/4/9/14/19/24/29/34 均 map221 Skip Intro (10,13)；**i=39 已为 map59 Casio's Room (12,7,d2)** → 约 35–40 次 ENTER 完成过场转移。liveMapBefore map59 (12,7,d2)、可通行 164/221。
- 立即传送（未再推进对话）：玩家仍 **(12,7)**、`movedTo_target=false`；toastTimeline 3.0s 捕获 **“RGSS 注入已执行，但未观察到玩家到达 (10,5)（当前 X 12, Y 7；可能在对话/事件中），请结束对话后再试”**；UIA 地图文本“玩家：X 12, Y 7 · 朝向 下”；审计 `action overlay:map:teleport/map_teleport/result=failed/evalRc=0/stateDigest 7965c4bdc73088e446f5c098ea3b5da2bb4a5581bb1bf3a39ca415b2577258cd/note target=(10,5); observed=(12,7)`；探针真实状态文件（gold 0/mapId 59/Casio's Room/player (12,7)/modified 0）独立重算一致。说明：到达 map59 后续剧情对话仍在占用（非产品回归）。
- 清理：隔离 `hent-h18725-r434-hent-18915-newgame` 的 data/home/evidence 与 hent translation-cache 已清。

## 3. r541 复跑（过场后再推进对话 → 传送成功，manifest 49）
- game PID **44624**、session **41ebd27799d71c7e**、`hostTestExit=0`、`wmClose=true`、elapsed **230.44s**、无残留。
- 路径：New Game → introSteps i=34 仍 map221、i=39 已为 map59 Casio's Room (12,7,d2)；**随后再 30 次真实 ENTER**（postIntroSteps 记录 i=0/4/9/14/19/24/29 均 map59 (12,7,d2)，无地图跳转/位移）清完占用对话；然后覆盖层“地图”页 X/Y=10/5（UIA 读回 `10/5`）→ 真实点击「传送到坐标」。
- 读回：玩家 **(12,7)→(10,5)**、`movedTo_target=true`；toastTimeline **1.5s** 捕获 **“已通过 RGSS 注入传送”**（3.0/4.5/6.0s 空）；UIA 地图文本“地图：Casio's Room（#59）/ 尺寸：17 × 13 · 可通行 164/221 / 玩家：X 10, Y 5 · 朝向 下 / 事件：15 个，其中当前可触发 8 个”。
- 审计 3 行：attach(pid 44624) → **action `overlay:map:teleport`/`map_teleport`/result=ok/evalRc=0/stateDigest `9a3f17057794b12fad90d062f60afd34be7aa3d5f5a5bef568ba6c40a7824d42`/note target=(10,5)** → disable_skip(target_exited)；会话一致。探针真实状态文件（mapId 59 / mapName “Casio's Room” / player (10,5) / gold 0 / modifiedCount 0）独立重算 = 同一摘要，**一致**。
- 清理：隔离 `hent-h18725-r434-hent-18915-newgame2` 的 data/home/evidence 与 hent translation-cache 已清；hent 根仍 0 个 `Save*.rvdata2`；真实 `%APPDATA%\Godot` 未写（最新 2026-12-30 17:55）；无残留进程。

## 4. HeNTeRia 路径口径更新
- 无夹具 New Game：r541 成功（约 40 次 ENTER 过场 + 30 次 ENTER 清后续对话 → map59 (12,7) → UI 传送 (10,5)；审计 ok `9a3f1705…`）；r540 对照（转移后立即传送、对话仍占用 → 失败提示 3.0s、玩家仍 (12,7)；审计 failed `7965c4bd…`）。
- 夹具读档路径 r534 仍有效（Save65 内容→槽1→map59 (11,7)→UI 传送 (10,5)，审计 ok `d57d4d37…`）。
- 历史 r520（New Game→map221 早期未推进过场即传送）：旧成功 Toast 消失、仍 (10,13)；新失败文案未在 1/4s 快照捕获。
- 其他样本不变：sayoko r527（(1,0)→(8,7)，`84e31747…`）；rux r533（(12,23)→(10,5)，`bb4328e9…`）。

## 5. Release 候选 r542 刷新（notes 已更新，未读令牌/未联网/未上传）
- 发布说明边界已加入 r541/r540 的 HeNTeRia 无夹具 New Game 路径与失败对照（规范化 notes 长度 5621 字符、sha256 `9423c4f764c212c851f4e98dcd14d5f56b8223a0bc9cc412c7b2cac3652087f9`）。
- 在 `da224948` detached worktree 复制 G dist Setup/zip、用当前定稿 notes 覆盖（仅 notes dirty）运行 `publish_release.ps1 -Version 1.89.15 -CommitSha da224948… -AllowDirty -DryRun`：**exit0（8,936ms）**；候选清单 **9556B**、sha256 `ff048d5d1c734b98b745b54c059594850258ae6c8d441e9f4b71d98e4e96d803`，sourceCommit `da224948…`，Setup sha `ef2726cf…`、zip sha `d243dba8…`；notes 含 r541/r540；未读令牌/未联网/未上传；worktree 已移除、G 除本次 notes 修改外 clean。
- **r539 候选（8819B `870fdec6…`）因 notes 更新被 r542 取代**；授权发布轮须重新刷新 DryRun 后再上传（若 notes 再改同理）。

## 6. 边界/未完成
- r541 为无夹具 New Game 路径的 1 个干净 run（r540 为同路径早期传送失败对照）；ENTER 次数/时序可能随游戏内剧情状态变化，未做多轮重复/不同对话选择。
- 仍 Stage1：`stateDigest` 为 SHA-256 非 HMAC、审计 `transport=remote-thread-hmac-sha256`、未接 G1 命名管道；Stage2/M4、`RgssInjectionClient` 卸载边界未做。
- 未 Release/tag/签名（需用户明确授权）；dist `gtbox-update.json` 仍 1.89.14。产品/探针/H 未改；本轮同时更新 release-notes 与文档（docs 提交后 da224948 仍为构建提交，授权轮照 r542 步骤）。
