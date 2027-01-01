# Round400 证据：rux 读档自由地图成功传送（第二样本，H 1.89.15+da224948，r532/r533）

- 日期：2027-01-02；轮次：Round400（goal round 399 自动轮）；产品/探针/H 未改（H 仍 `1.89.15+da2249483115a31d5f2f46df3e6752087b2e3f73`；本轮无代码提交）。
- 结论：**T2 地图页传送成功路径补齐第二样本 rux**——在 GTBox 真实 UI 中读取副本自带 Save09 进入自由地图 map97「ラスボス部屋」，经覆盖层“地图”页 X/Y=10/5 + 真实点击「传送到坐标」把玩家从 (12,23) 送到 (10,5)；1.5s 捕获原成功 Toast；新增审计 `overlay:map:teleport` ok + stateDigest 与探针真实状态文件独立重算一致；r533 干净退出（hostTestExit=0、200.24s、无残留）。

## 1. 方法（真实 GTBox UI → 宿主注入桥 → 真实状态读回）
- 操作入口=GTBox 覆盖层“地图”标签 → 滚轮直到可见 → X/Y Edit 输入 **10/5**（UIA 读回 10/5，isReadOnly=false）→ 真实点击「传送到坐标」；runner 指 H 安装版，隔离数据/home/游戏副本（new-engines2），`GTBOX_RGSS_INJECT=1`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`；注入桥 `RgssInjectionClient.Eval("$game_player.reserve_transfer($game_map.map_id, 10, 5, $game_player.direction)")`（legacy `GTBoxRgssRun` -2013、HMAC 会话；host 日志“悬浮层地图传送：已到达 (10,5)（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）”）。
- 进入自由地图的方式（非注入分支、非改存档）：rux 副本根目录自带 `Save09.rvdata2`（32,003B，2026-12-21 13:23:00，随游戏副本提供）；标题画面默认项按 **ENTER**（不按 UP）打开读档槽画面（OCR：“要读取档案吗？档案7 档案8 档案9 档案10”），随后 ENTER 选中并载入 → map97 `ラスボス部屋`（live-map id=97、25×40、可通行 **924/1000**、玩家 (12,23,d2)、waiting=false、ok=true）。与 r506/r509/r528 的 New Game→map3「冒険者ギルド」开场对话 busy 路径不同，本次是真正可通行自由地图。
- 副本只读核对：运行后 rux 根仍仅 `Save09.rvdata2`（大小/mtime 不变 32,003B/2026-12-21 13:23:00）、`Game.ini` mtime 仍 2026-12-21 13:23:00；`.gtbox` 仅空 cache；未新增/改写存档；真实 `%APPDATA%\Godot` 未写（最新 2026-12-30 17:55）。

## 2. r532 首跑（fail1：结果成功但 harness 收尾超时）
- tag `r434-rux-18915-hc`；game PID **50144**、HMAC 会话 **1f0a3c3b270e7b8b**；`waitSec=240`。
- 结果：`mapReady=true`、live-map before map97 (12,23,d2) → **playerAfter [10,5]**、`movedTo_target=true`、`editValuesAfterType` 10/5、toastTimeline 1.5s `已通过 RGSS 注入传送`；覆盖层 UIA 地图文本“地图：ラスボス部屋（#97）/ 尺寸：25 × 40 · 可通行 924/1000 / 玩家：X 10, Y 5 · 朝向 下 / 事件：11 个，其中当前可触发 10 个”。
- 审计 3 行：attach(pid 50144) → `kind=action initiator=overlay:map:teleport action=map_teleport result=ok evalRc=0 stateDigest=bb4328e90bb61b6df62c7330735f7aa28de744f254132a4c4e66ad60b0c9eb44 note=target=(10,5)` → disable_skip(target_exited)。真实状态文件（mapId 97 / mapName ラスボス部屋 / player (10,5) / gold 99648835 / modifiedCount 0）独立重算 = 同一摘要，**一致**。
- **收尾问题（非产品失败）**：`wmClose=true`、`hostTestExit=None`、elapsed 215.22s；留下 GTBox 进程 48468。原因：harness 在 WM_CLOSE 后 `p.wait(90)`，而 runner `waitSec=240`（约 260s 才自然结束/清理），90s 预算先到 → `p.kill()` 杀掉 runner，导致 runner finally 未清理宿主。已确认残留进程路径为 `H:\Game\Other\GTBox\GTBox.exe` 后 Stop-Process 清理；隔离 data/home/evidence 与 rux 缓存已清理。r532 保留为 fail1 对照。

## 3. r533 干净重跑（ok，manifest 51）
- 同脚本、tag `r434-rux-18915-hd`、`waitSec=180`；game PID **62888**、HMAC 会话 **28b9f3da535e7cca**。
- 结果：live-map before map97 (12,23,d2) → 点击后 **playerAfter [10,5]**、`movedTo_target=true`；`toastTimeline` 1.5s 捕获 **“已通过 RGSS 注入传送”**（3.0/4.5/6.0s 空）；`editValuesAfterType` 10/5；UIA 地图文本同 r532（玩家 X 10, Y 5）；**`hostTestExit=0`**、`wmClose=true`、elapsed **200.24s**、无残留进程。
- 审计 3 行：attach(pid 62888) → **action `overlay:map:teleport`/`map_teleport`/ok/evalRc=0/stateDigest `bb4328e9…eb44`/note target=(10,5)** → disable_skip(target_exited)；真实状态文件（mapId 97 / mapName ラスボス部屋 / player (10,5) / gold 99648835 / modifiedCount 0）独立重算 **一致**；会话一致。
- host 日志：04:29:48 探针已附加（会话 28b9f3da535e7cca）→ 04:30:19 注入桥已加载 → 04:30:53 悬浮层地图传送：已到达 (10,5) → 04:31:08 探针软禁用跳过（目标进程已退出）。
- runner 证据完整（result.json/timeline.txt/03-processes.json/05-after-close 等）；隔离目录 `rux-h18725-r434-rux-18915-hc|hd` 的 data/home/evidence 与 rux translation-cache 已清理。

## 4. 边界/未完成
- 本次第二样本成功只在 rux 上、仅一个干净 run（r533；r532 同结果但收尾超时保留 fail1）；目标固定 (10,5)，未做多次独立进程/冷暖重启/多目标/传送后行走战斗；前序失败提示运行 r528/r509 与本次成功并存（不同场景：开场对话 busy vs 自由地图）。
- 使用副本自带 Save09（游戏随附文件，未改/未写存档；不是 H 真实用户数据）；HeNTeRia 仍未到达真正自由地图验证成功路径（其副本有 `Save Files Update6 20$+` 子目录存档，尚未采用/未验证）。
- 审计仍为 Stage1 `transport=remote-thread-hmac-sha256`、stateDigest 为 SHA-256（非 HMAC）；未接 G1 命名管道；未 Release/tag/签名（需授权），dist 官方清单仍 1.89.14。
- 发布说明已更新上述边界；r531 用上一版定稿 notes 的候选清单（6608B a6b56fe0…）已被本次 notes 更新取代，授权发布轮须在 da224948 worktree 重新生成候选清单后上传。下一推送节点 Round405。
