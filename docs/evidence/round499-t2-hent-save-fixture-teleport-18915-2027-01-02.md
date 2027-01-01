# Round401 证据：HeNTeRia 夹具读档自由地图成功传送（第三样本，H 1.89.15+da224948，r534）

- 日期：2027-01-02；轮次：Round401（goal round 400 自动轮）；产品/探针/H 未改（H 仍 `1.89.15+da2249483115a31d5f2f46df3e6752087b2e3f73`；本轮无代码提交）。
- 结论：**T2 地图页传送成功补齐第三个样本 HeNTeRia**——在隔离副本内用测试夹具读档进入自由地图 map59「Casio's Room」，经 GTBox 覆盖层“地图”页 X/Y=10/5 + 真实点击「传送到坐标」把玩家从 (11,7) 送到 (10,5)；1.5s 捕获原成功 Toast；审计 `overlay:map:teleport` ok + stateDigest 与探针真实状态文件独立重算一致；`hostTestExit=0`、200.69s、无残留。

## 1. 存档夹具（仅隔离副本内的测试夹具；不触碰 H/真实 APPDATA/原存档）
- HeNTeRia 副本根原本**没有** `Save*.rvdata2`（New Game→map221 Skip Intro 路径）；随附存档位于子目录 `Save Files Update6 20$+`（含 Save01–43/50–56/65–68 与说明 PDF）。按 PDF：Save65 = “Beginning of Update 2”。
- 夹具做法：把 `Save Files Update6 20$+/Save65.rvdata2`（53,382B）复制为副本根 `Save01.rvdata2`（以便读档菜单第一槽/第一页直接可见；内容不变）；源文件 sha256 与夹具 sha256 均为 `5bd0a5f60c99205cd8e721b66daf72fdcaa7a1eec9aec04af27dbc39f81bbc2b`。这是**对隔离游戏副本的测试夹具添加**（非产品行为、非 H 用户数据、非修改原存档）；运行后夹具 sha 仍为 `5bd0a5f6…`（未被游戏改写），测后已删除夹具；副本根恢复 0 个 `Save*.rvdata2`；源 Save65 sha 不变；`.gtbox` 仅空 cache。

## 2. 操作流程与真实读回（r534，manifest 51）
- 操作入口=GTBox 覆盖层“地图”标签 → 滚轮至可见 → X/Y Edit 输入 **10/5**（UIA 读回 10/5、isReadOnly=false）→ 真实点击「传送到坐标」；runner 指 H 安装版，隔离数据/home/游戏副本（`GTBOX_RGSS_INJECT=1`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`、`waitSec=180`）。
- 进入地图：标题默认 ENTER 打开读档槽（OCR“Load which file? File 1 e.neria Chrnni…”等）→ ENTER 载入槽 1（夹具=Save65 内容）→ live-map **id=59、name="Casio's Room"、17×13、可通行 164/221、玩家 (11,7,d4)**、waiting=false、ok=true。
- 注入桥：`RgssInjectionClient.Eval("$game_player.reserve_transfer($game_map.map_id, 10, 5, $game_player.direction)")`；legacy `GTBoxRgssRun` -2013、HMAC 会话 **c60fd9613b4f8833**；host 日志 04:39:44 探针已附加 → 04:40:15 注入桥已加载 → **04:40:48 悬浮层地图传送：已到达 (10,5)（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）** → 04:41:02 探针软禁用跳过（目标进程已退出，探针随进程消失）。
- 读回：玩家 **(11,7)→(10,5)**、`movedTo_target=true`；Toast 时间线 **1.5s** 捕获 **“已通过 RGSS 注入传送”**（3.0/4.5/6.0s 空）；UIA 地图文本“地图：Casio's Room（#59）/ 尺寸：17 × 13 · 可通行 164/221 / 玩家：X 10, Y 5 · 朝向 左 / 事件：15 个，其中当前可触发 10 个”。
- 审计 3 行：attach(pid **24724**) → **action `overlay:map:teleport`/`map_teleport`/result=ok/evalRc=0/stateDigest `d57d4d374c8614034369c5304946af585507854ee4177fcf3327c94e4ad82a3f`/note target=(10,5)** → disable_skip(target_exited)；会话一致。真实状态文件（mapId 59 / mapName "Casio's Room" / player (10,5) / gold 42 / modifiedCount 0）独立重算 = 同一摘要，**一致**。
- 进程：game PID **24724**、`hostTestExit=0`、`wmClose=true`、elapsed **200.69s**、无残留（GTBox/gtbox-cli/Game/hent 均无）。真实 `%APPDATA%\Godot` 未写（最新 2026-12-30 17:55）；隔离 `data/home/evidence`（`hent-h18725-r434-hent-18915-fixture`）与 hent translation-cache 已清理。

## 3. 三样本现状（T2 地图页传送成功路径）
- **sayoko**：r519/r527（H 1.89.15；r527 构建 da224948；X/Y=8/7，live-map (1,0)→(8,7)，原成功 Toast，审计 ok/stateDigest 84e31747…）。
- **rux**：r533（da224948；标题 ENTER 读副本自带 Save09 → map97 ラスボス部屋；X/Y=10/5，live-map (12,23)→(10,5)，原成功 Toast，审计 ok/stateDigest bb4328e9…；r532 同结果但 harness 收尾超时 fail1）。
- **HeNTeRia**：r534（da224948；夹具读档 → map59 Casio's Room；X/Y=10/5，live-map (11,7)→(10,5)，原成功 Toast，审计 ok/stateDigest d57d4d37…）。
- 失败提示路径（历史/对照）：rux r518/r528（X/Y=10/5，3.0s 新失败提示，玩家仍 (20,9)，审计 failed/stateDigest f62e2510…）；HeNTeRia r520（New Game→map221 Skip Intro，旧成功 Toast 消失、玩家仍 (10,13)，新失败文案未在 1/4s 快照捕获）。

## 4. 边界/未完成
- HeNTeRia 成功路径使用**隔离副本内测试夹具**（复制随附 Save65 内容为槽 1；原件/源目录未改、夹具未改写并已移除）；不是“无存档 New Game”路径；New Game 的 map221 Skip Intro 仍未到达自由地图。
- 三样本成功各 1 个干净 run（sayoko 另有 r519 前序构建同结果；rux 另有 r532 同结果）；未做每样本多轮独立进程/冷暖重启/多目标/传送后行走战斗的完整矩阵；目标坐标均为固定 X/Y 输入方式，未用网格点击。
- 审计仍 Stage1 `transport=remote-thread-hmac-sha256`、stateDigest 为 SHA-256（非 HMAC）；未接 G1 命名管道；未 Release/tag/签名（需授权），dist 官方清单仍 1.89.14。
- 发布说明边界已更新为三样本；r531 候选清单（上一版 notes）进一步作废；授权发布轮须在 da224948 worktree 用最新定稿 notes 重新生成候选清单后上传。下一推送节点 Round405。
