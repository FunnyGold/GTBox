# GTBox 1.89.15 发布说明（2027-01-02）

日期：2027-01-02
性质：T2 修复 + 审计补齐——悬浮层“地图”页传送增加真实状态核对，并把每次注入传送写入 `bridge-audit.jsonl`（action + 真实 stateDigest）。

## 变更（1.89.15）
- **传送不再假成功**：`TeleportRgssMapAsync` 在注入桥 `Eval` 返回 0 后轮询 `ReadRgssModifierStateAsync()`（最多 10×250ms）核对真实 `PlayerX/PlayerY`；仅当 `Ok=true` 且玩家到达目标坐标时才显示原“已通过 RGSS 注入传送”。未到达时显示“RGSS 注入已执行，但未观察到玩家到达 (x,y)（当前 X…, Y…；可能在对话/事件中），请结束对话后再试”；状态不可读时提示“状态暂不可读”；Eval 非 0 仍失败。
- **地图页传送纳入统一审计**：注入路径每次传送写一条 `bridge-audit.jsonl`：`kind=action`、`initiator=overlay:map:teleport`、`action=map_teleport`、`evalRc`、`result`（ok/failed/exception）、`stateDigest`（用 `ReadRgssModifierStateAsync` 读回的真实状态按与“修改”页按钮相同的规范化串计算 SHA-256）、`note`（`target=(x,y)`；失败时附 `observed=(px,py)` 或 `unavailable`）。同时写主机日志“RGSS: 悬浮层地图传送：…”。
- **线程安全修复**：传送在 `Task.Run` 线程池线程内执行，新增 `LogRgssSafe` 仅写 Core 日志、不触碰 UI 绑定对象（避免跨线程异常）；`RgssAudit.Write` 本身为 lock + 文件写入。
- 仅宿主逻辑改动（`NativeHostWindow.xaml.cs`、`RgssAudit.cs`）；未改 RGSS 探针/HMAC/协议/脚本安装分支；selftest 用例数不变（3 项传送校验为上一轮加入）。

## 验证
- 构建：Debug 0 错误；版本文件为 1.89.15。
- 隔离 selftest：Debug **1814/1814 PASS**（最终源码 `da224948`）；H **1813/1813 PASS**（最终构建 `da224948`；3 项传送校验 PASS）。
- Debug 真实 GTBox UI（r511/r513，1.89.15 首次修复构建）：sayoko X/Y=8/7 → 原成功 Toast + live-map (1,0)→(8,7)；rux X/Y=10/5 → 3.0s 捕获新失败提示、旧成功 Toast 消失、玩家仍 (20,9)。
- H 1.89.15 真实 GTBox UI：
  - **r527 sayoko（最终构建 `da224948`）**：X/Y=8/7 → Toast“已通过 RGSS 注入传送”；live-map (1,0)→(8,7)；审计 `overlay:map:teleport`/`map_teleport`/ok/evalRc=0/stateDigest `84e31747605c25cb09ce24fa712980c847a2b970120ca01bd7a8573402bec813`/note target=(8,7)，与探针真实状态文件独立重算一致；`hostTestExit=0`、170.1s、无残留。
  - **r528 rux（最终构建 `da224948`）**：X/Y=10/5 → 3.0s 捕获“RGSS 注入已执行，但未观察到玩家到达 (10,5)（当前 X 20, Y 9；可能在对话/事件中），请结束对话后再试”；玩家仍 (20,9)；审计 result=failed、evalRc=0、stateDigest `f62e2510a021d1e7e83aadd3d3b6ad5f5afb2c7c2c0d2a43ab7b7d9080a7ae27`、note target=(10,5); observed=(20,9)，独立重算一致；`hostTestExit=0`、260.26s、无残留。
  - 首次审计实现 r526（H 中间构建 `fd0cffac`）：玩家到达 (8,7)，但 `LogRgss` 在 Task.Run 线程触碰 UI 绑定对象导致 Toast“传送失败：调用线程无法访问此对象…”且无 action 审计行；已修复，r526 保留为 fail 对照。
  - 前序构建矩阵（`1146ff12`/`bb8daab5`，除本轮审计外产品源码相同）：rux 3.0s 新失败提示 r518；sayoko 成功保持 r519；HeNTeRia 旧成功 Toast 消失、玩家仍 (10,13) r520；sayoko“修改”页 8 按钮 8/8 ok、stateDigest 独立重算 ALL_MATCH True r522（r521 点击未被命中 fail 对照）。
- 所有运行 `hostTestExit=0`、无残留；真实 `%APPDATA%\Godot` 未写（最新 2026-12-30 17:55）。

## 发布/H
- 构建提交 `da2249483115a31d5f2f46df3e6752087b2e3f73`（sourceTreeClean=true；`publish.ps1` exit0 175,769ms、`build_setup.ps1` exit0 48,292ms）。
- Setup `GTBox-1.89.15-Setup.exe` **100,803,977B**，SHA-256 `ef2726cf66b31e4d2a8220fe5c885d0d036e42828a21fb6f521763c9209e8d3c`。
- zip `GTBox-1.89.15-win-x64.zip` **111,802,039B**，SHA-256 `d243dba8e29a54e7e075445fb0d5b23893010053ff0f721521e33d7cdfd905ac`。
- H `1.89.15+da2249483115a31d5f2f46df3e6752087b2e3f73`（app 74,708,771B / CLI 76,562,345B）；E dist 保留 1.89.11–1.89.15。
- 构建时同 HEAD `publish_release.ps1 -Version 1.89.15 -CommitSha da224948… -DryRun` exit0：内嵌版本/来源可追溯性校验通过，候选清单 1999B sha256 `2bca0c8c…`（审计 r525；当时 notes 仍为草稿版本；未读令牌/未联网/未上传）。定稿后 Round399 已在 da224948 detached worktree 用上一版定稿 notes 演练 `-AllowDirty -DryRun` exit0（候选清单 6608B sha256 `a6b56fe0…`，r531）；Round400–402/406 更新本“边界与状态”后，授权发布轮须重新生成最新候选清单，旧候选不可用于上传。

## 边界与状态
- 地图页传送成功：sayoko（r519/r527）与 **rux（r533，构建 `da224948`）**——rux 在标题画面按 ENTER 读取副本自带 Save09（未改存档）→ 自由地图 map97「ラスボス部屋」（25×40，可通行 924/1000）；覆盖层“地图”页 X/Y=10/5（UIA 读回）→ 真实点击「传送到坐标」→ 玩家 **(12,23)→(10,5)**、1.5s 捕获原成功 Toast，审计 `action ok/evalRc=0/stateDigest bb4328e9…` 与探针真实状态文件独立重算一致；`hostTestExit=0`、200.24s（r532 同结果但 harness 等待预算不足导致 runner 被 kill/宿主残留，已清理，非产品失败）。以及 **HeNTeRia（r534，构建 `da224948`）**——隔离副本根部放置测试夹具 `Save01.rvdata2`（内容=随附 `Save Files Update6 20$+/Save65.rvdata2`“Beginning of Update 2”，原件未改、夹具 sha 一致、测后移除）→ 标题默认 ENTER 读档槽载入 → 自由地图 **map59「Casio's Room」**（17×13，可通行 164/221，玩家 (11,7,d4)）；覆盖层“地图”页 X/Y=10/5（UIA 读回）→ 真实点击「传送到坐标」→ 玩家 **(11,7)→(10,5)**、1.5s 捕获原成功 Toast，审计 `action ok/evalRc=0/stateDigest d57d4d37…82a3f` 与探针真实状态文件独立重算一致；`hostTestExit=0`、200.69s（会话 c60fd9613b4f8833、game PID 24724）；HeNTeRia 历史 r520 的旧成功 Toast 消失/仍 (10,13) 属 New Game→map221 Skip Intro 早期路径，新失败文案未在 1/4s 快照捕获。**HeNTeRia 另有无需夹具的 New Game 路径 r541（构建 da224948）**：标题 ENTER → 新游戏，约 40 次真实 ENTER 后从 map221 Skip Intro 转移到 map59 Casio's Room (12,7,d2)，再 30 次 ENTER 推进后续对话，地图页 X/Y=10/5 → 真实点击「传送到坐标」→ **(12,7)→(10,5)**、1.5s 捕获原成功 Toast，审计 `ok/stateDigest 9a3f1705…824d42`（gold 0/map59/player (10,5)/modified 0）与真实状态独立重算一致，`hostTestExit=0`、230.44s（会话 41ebd27799d71c7e、game PID 44624）；r540 同路径转移后立即传送（对话仍占用）→ 3.0s 失败提示、玩家仍 (12,7)、审计 `failed/stateDigest 7965c4bd…7258cd`（独立重算一致，保留对照）。
- 传送 stateDigest 为 SHA-256 状态摘要（同“修改”页按钮，非 HMAC 签名）；审计 `transport=remote-thread-hmac-sha256`，RGSS 数据面仍未接 G1 命名管道。
- 实机仅覆盖审计 ok/failed 分支；exception 与 Eval 非 0 分支未真机触发；`RgssInjectionClient` 仍为软禁用（探针 DLL 驻留至游戏退出）。
- 最终构建 `da224948` 上已验证：r527 sayoko 传送成功+审计 ok、r528 rux 失败提示+审计 failed、r529/r530 看门狗受控故障注入（FORCE_DARK）、r533 rux 读档自由地图传送成功+审计 ok、r534 HeNTeRia 夹具读档自由地图传送成功+审计 ok；**“修改”页 8 按钮三样本均通过**：r538 sayoko（8/8、stateDigest 独立重算 ALL_MATCH True、8 步状态序列与 r522 完全一致、170.7s）、r536 rux 自由地图 map97（8/8、ALL_MATCH True、金币 99,648,835→99,658,835、200.5s）、r537 HeNTeRia 自由地图 map59（8/8、ALL_MATCH True、金币 42→10,042、200.1s），均 `hostTestExit=0`、无残留（r535 rux 首跑因 harness 按新游戏金币 0 写死期望而断言失败，改动态期望后 r536 通过，非产品回归）。
- **GitHub Release `v1.89.15`（tag `v1.89.15`，目标提交 `da224948…`；安装包/绿色版/gtbox-update.json 三资产）尚未执行**：真实上传需用户单独授权；当前未创建 Release/tag、未签名，`dist/gtbox-update.json` 仍为 1.89.14 官方清单。正式发布时 HEAD 已因定稿说明/文档提交前移，按 1.89.14 先例需从构建提交 `da224948…` 的干净 worktree 以最新定稿 notes 覆盖（`publish_release.ps1 -AllowDirty` 或 `tools/release_github.py --allow-dirty`，需授权）并回查三资产 digest；授权轮应把本“边界与状态”中的未发布句更新为发布完成记录。
