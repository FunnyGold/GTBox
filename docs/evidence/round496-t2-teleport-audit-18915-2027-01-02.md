# Round398 证据：1.89.15 传送审计补齐（bridge-audit action + stateDigest）+ 发布说明定稿 + 重建/H 复核（2027-01-02）

- 日期：2027-01-02；轮次：Round398（goal round 397 自动轮）
- 结论：**T2“地图”页传送注入路径已写入统一审计 `bridge-audit.jsonl`（action + 真实 stateDigest + target/observed note），主机日志新增传送行；1.89.15 从 clean HEAD `da224948` 重建并安装 H，H selftest 1813/1813、Debug selftest 1814/1814；H 真机 UI sayoko 成功/rux 失败均通过且审计摘要独立重算一致。** 未 Release/tag/签名（上传需单独授权），`dist/gtbox-update.json` 仍为 1.89.14。

## 1. 产品改动
- `src/GTBox.App/NativeHostWindow.xaml.cs`（提交 `fd0cffac`，+22/−2；修复 `da224948`，+10/−4）：`TeleportRgssMapAsync` 注入路径：
  - Eval 非 0 → 主机日志失败 + `RgssAudit.Write(kind=action, initiator=overlay:map:teleport, action=map_teleport, evalRc=res, result=failed, note=target=(x,y))`；仍返回原失败文案。
  - Eval 0 后轮询真实状态（10×250ms，原逻辑不变）；到达 → 主机日志“已到达” + 审计 `ok/evalRc=0/stateDigest=RgssAudit.StateDigest(st)/note=target=(x,y)`，返回原成功 Toast；未到达 → 主机日志 + 审计 `failed/evalRc=0/stateDigest/note=target=(x,y); observed=(px,py)|unavailable`，返回新失败提示。
  - 异常 → 主机日志 + 审计 `exception`；`LogRgssSafe` 只写 Core.Log（不触碰 UI 绑定对象）。
- `src/GTBox.Core/Injection/RgssAudit.cs`（`fd0cffac`）：类注释补充“地图页传送 action”。未改探针/HMAC/协议/脚本分支；selftest 用例数不变（3 项传送校验为上一轮加入）。

## 2. r526 失败对照与修复（重要踩坑）
- H 上首次安装的传送审计构建 `1.89.15+fd0cffac…` 运行 sayoko（r526，manifest 41）：X/Y=8/7 点击后玩家 (1,0)→(8,7)，Toast/UIA 为 **“传送失败：调用线程无法访问此对象，因为另一个线程拥有该对象。”**；`bridge-audit.jsonl` 仅 attach + disable_skip，无 action 行。
- 根因：`TeleportRgssMapAsync` 在 `Task.Run` 线程池线程内调用 `LogRgss`，其 `Log(msg)` 触碰 UI 绑定对象（`ExecuteRgssModifierAsync` 是在 UI 上下文 await 后调用所以无此问题）；异常在 catch 中的 `LogRgss` 再次抛出，导致审计未写入、Toast 被调用方改为“传送失败：…”。
- 修复（`da224948`）：新增 `LogRgssSafe`（仅 `GTBox.Core.Log.Info/Warn`，try/catch），传送路径 4 处日志改用它；`RgssAudit.Write` 本身 lock + 文件写入，线程安全。r526 保留在审计目录作 fail 对照。

## 3. 最终构建与安装（HEAD `da2249483115a31d5f2f46df3e6752087b2e3f73` clean）
- `publish.ps1` exit0（175,769ms）→ `dist\GTBox-1.89.15-win-x64`（GTBox.exe 74,708,771B / gtbox-cli.exe 76,562,345B，ProductVersion `1.89.15+da224948…`）+ `GTBox-1.89.15-win-x64.zip` **111,802,039B** sha256 `d243dba8e29a54e7e075445fb0d5b23893010053ff0f721521e33d7cdfd905ac`。
- `build_setup.ps1` exit0（48,292ms，核对 clean commit=da224948…）→ `GTBox-1.89.15-Setup.exe` **100,803,977B** sha256 `ef2726cf66b31e4d2a8220fe5c885d0d036e42828a21fb6f521763c9209e8d3c`。
- 静默安装到 H exit0（28,224ms）→ H app **74,708,771B** / CLI **76,562,345B** = `1.89.15+da2249483115a31d5f2f46df3e6752087b2e3f73`；E dist Setup/zip 已同步同哈希（E dist 保留 1.89.11–1.89.15）。
- 隔离 selftest：Debug **1814/1814 PASS**（r525 `selftest-debug2.log`，最终源码）；H **1813/1813 PASS**（`h-selftest2.log`，3 项传送校验 PASS）。
- 同 HEAD `publish_release.ps1 -Version 1.89.15 -CommitSha da224948… -DryRun` **exit0**（未读令牌/未联网/未上传）：内嵌版本/来源可追溯性通过；官方序列化器候选清单 `r525/gtbox-update.candidate2-1.89.15.json` 1999B sha256 `2bca0c8c6aa21c9280052ba44f466028f1a3245ff3c1921f1503a3a5582bc94c`，sourceCommit=da224948…。r524（bb8daab5）与 r525 首版（fd0cffac）候选均已被取代。

## 4. H 最终构建真机 UI 复核（runner 指向 H 安装版；GTBOX_DATA_DIR 隔离；无 F8/脚本安装）
### 4.1 sayoko 传送成功 + 审计（r527，manifest 41）
- 操作入口=GTBox 覆盖层“地图”标签 → 滚轮 4 次 → X/Y Edit 输入 **8/7**（UIA 值读回）→ 真实点击「传送到坐标」。
- 注入桥：`RgssInjectionClient.Eval("$game_player.reserve_transfer($game_map.map_id, 8, 7, $game_player.direction)")`，legacy `GTBoxRgssRun` **−2013**、HMAC 会话 **0f329001f01b0dad**；game PID **43208**（host PID/创建时间见 `runner-evidence`）。
- 真实读回：Toast **“已通过 RGSS 注入传送”**；live-map 玩家 **(1,0)→(8,7)**、`movedTo_8_7=true`；`hostTestExit=0`、`wmClose=true`、elapsed **170.1s**、无残留。
- 新增审计行（`bridge-audit.jsonl` 3 行 = attach/action/disable_skip）：`kind=action`、`initiator=overlay:map:teleport`、`action=map_teleport`、`result=ok`、`evalRc=0`、`stateDigest=84e31747605c25cb09ce24fa712980c847a2b970120ca01bd7a8573402bec813`、`note=target=(8,7)`、`sessionId=0f329001f01b0dad`、`probeVersion=0550fe354f4b`、`transport=remote-thread-hmac-sha256`。
- 独立重算：探针写入的真实状态文件 `tmp/rgss-modifier-617f7ce957be3f6082badfd04c981bb8.json`（mapId 96 / mapName “D 标题” / player (8,7) / gold 0 / god/wall/noEncounter false / speed 1 / modifiedCount 0）→ 规范化串 SHA-256 = `84e31747…bec813`，与审计 stateDigest **一致**。
### 4.2 rux 传送失败提示 + 审计（r528，manifest 49）
- 操作入口=覆盖层“地图”标签 → 滚轮 6 次 → X/Y Edit 输入 **10/5**（UIA 读回 `10/5`）→ 真实点击「传送到坐标」；注入桥同上（HMAC 会话 **35d670d9b8aba9c9**、legacy −2013、game PID **56760**）。
- 时间线（点击后 1.5/3.0/4.5/6.0s）：**3.0s** 捕获 **“RGSS 注入已执行，但未观察到玩家到达 (10,5)（当前 X 20, Y 9；可能在对话/事件中），请结束对话后再试”**，其余空；旧成功 Toast 未出现；玩家前后均 **(20,9)**、`movedTo_10_5=false`；`hostTestExit=0`、`wmClose=true`、elapsed **260.26s**、无残留。
- 新增审计行：`result=failed`、`evalRc=0`、`stateDigest=f62e2510a021d1e7e83aadd3d3b6ad5f5afb2c7c2c0d2a43ab7b7d9080a7ae27`、`note=target=(10,5); observed=(20,9)`；独立重算：真实状态文件（mapId 3 / mapName “冒険者ギルド” / player (20,9) / gold 0 / … / modifiedCount 0）→ 摘要一致。
- 清理：`sayoko-h18725-r434-sayoko-18915-ha|hb`、`rux-h18725-r434-rux-18915-hb` 的 data/home/evidence 已移除，sayoko/rux translation-cache 已清；真实 `%APPDATA%\Godot` 未写（最新 2026-12-30 17:55）；无残留进程（GTBox/gtbox-cli/Game/rux/sayoko/hent）。

## 5. 发布说明与未完成/边界
- `docs/release-notes-1.89.15.md` 已由草稿改为最终版：含修复、审计、Debug/H 验证矩阵（r511/r513/r516/r518/r519/r520/r522/r526/r527/r528）、最终产物哈希与边界；诚实写明 Release 尚未执行、需单独授权。
- 未完成：H 最终构建 `da224948` 上未重跑 8 按钮“修改”页与 HeNTeRia 传送（8 按钮/探针/协议未改；r522/r520 为前序 1.89.15 构建证据）；实机仅覆盖审计 ok/failed，exception 与 Eval 非 0 分支未真机触发；stateDigest 为 SHA-256 摘要（非 HMAC 签名）；transport 仍 remote-thread-hmac-sha256，RGSS 数据面未接 G1 命名管道；地图页传送成功仍仅 sayoko，rux/HeNTeRia 自由地图成功路径待补。
- 未真实 Release/tag/签名；`dist/gtbox-update.json` 仍 1.89.14。授权后需从构建提交 `da224948` 的干净 worktree 叠加最新定稿 notes（或按同 HEAD 重建）执行并回查三资产 digest，再同步 G/E dist 官方清单。
