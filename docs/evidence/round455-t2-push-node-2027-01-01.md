# Round355 T2 推送节点记录（2027-01-01）：从 E 推送 GitHub main

- 日期：2027-01-01
- 轮次：文档 Round355（goal round 354 自动轮；推送节点，Round345 后第 10 轮）
- 范围：仅本地 Git 推送；**未创建 Release/tag、未签名**；未改产品代码/资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**；本轮无新的作弊 UI 验收（仍为实验/协议预研，操作入口不是 GTBox 按钮/UIA）。

## 1. 推送核对

- 推送前：G/E HEAD `3ade629d` clean；E `origin/main..main`=**10**；远端 main `94ef55086f7b471ab0067d2998bcc28ef84c40e2`；`merge-base`=该远端提交。
- 从 E 镜像（origin=`https://github.com/FunnyGold/GTBox.git`）执行 `git push origin main`：**成功** `94ef5508..3ade629d  main -> main`。
- 推送后远端 main：**`3ade629d3f1e2ca3edf62452ccc11680a138f489`**；`ahead_after=0`。
- 本推送节点记录提交本身在推送之后创建；按既有节奏，本地将再领先 1 个提交，留待下一节点 **Round365** 推送。

## 2. 推送的 10 个提交（范围 94ef5508..3ade629d）

| 提交 | 摘要 |
|---|---|
| `af44158f` | Round345 推送节点记录（本地上节点记录） |
| `77046a14` | T2 M3.5 停止语义：pending/running G1Stop + 窗口线程 WM_QUIT 修复 |
| `307252af` | T2 M3.5 Disable while pending/running 与 AuthInit 锁定 |
| `cec185f6` | T2 M3.5 G1Init/G1InitV2 有界等待（-2107）+ 状态文件删除失败失败关闭测试 |
| `61127851` | T2 M3.5 -2107 并发有界等待实测 |
| `6e7592cd` | T2 M3.5 真实 rux 主线程暂停 pending 超时（timeout_not_started） |
| `27d4771c` | T2 M3.5 真实 rux pending G1Stop 与二次会话 |
| `2288ea3e` | T2 M3.5 真实 rux pending Disable 与禁用后 -2019 |
| `fa326b78` | T2 M3.5 真实 rux running Eval>5s→unknown、state_read busy、完成后核对 |
| `3ade629d` | T2 M3.5 真实 rux running Disable（-2106 → 在途 EOF → 第二次 Disable 0） |

## 3. 推送前验证与状态

- 上一轮 r474 最终验证：
  - 默认模式真实 rux **3×66/66**（PID 55508/50860/58676；19,801/19,639/19,594ms；`wm_quit(1)` exit0；pending Disable 3/3/3ms→0）；
  - running-disable 真实 rux **3×69/69**（PID 59792/60236/58800；25,552/25,728/25,606ms；`wm_quit(1)` exit0；运行中 Disable -2106 1501/1500/1500ms、在途 EOF 6004/6005/6003ms 不报 ok、第二次 Disable 3/5/4ms→0、AuthInit/G1InitV2 -2019）；
  - 队列时序 **3×25/25**、停止/Disable **3×39/39**、initwait **3×7/7**、假 RGSS **3×9/9**、C# **3×98/98**、stub **23/23**；
  - 审计 r474 manifest **74** 文件全部一致；证据 `docs/evidence/round454-t2-stage2-m3-real-running-disable-2027-01-01.md`。
- 探针/资产：实验探针源码 80,923B SHA `d738a990…b838b148f`；DLL 243,200B SHA `2fcc7063…5a38c22`；产品探针/资产仍 40,960B SHA `0550fe354f4b341ff0499427e5afd3382133ffe5fff084a3255859cf8a0da909`；产品代码未改。
- 环境：H `1.89.14+ff210578…`；E dist 1.89.10–1.89.14（5 版）；E 根 `E:\LinShi\AI` 仅 `.gtbox-audit-tmp`/`DSH`/`tools`；真实 `%APPDATA%\Godot` 最新写入 2026-12-30 17:55（本地）；测试使用隔离 APPDATA/rux 副本（最新写入 2026-12-21、无 `Scripts.gtbox.rvdata2`）；无残留进程。

## 4. 未完成/下一步

- 仍未验：running Eval<5s 完成前 Disable、`CancelIoEx` 取消完成无限等待、多线程生命周期压力、跨模块 bootstrap 旧 +77 共存、`StatePath` Unicode/UTF-16、1024 nonce 满额/TTL、真实效果/F8/实时地图；慢执行由实验探针测试钩子触发。
- 仍未改产品 `GTBox.Core`/`BridgeErrorCodes`/`RgssInjectionClient`/`RgssAudit`/产品探针/资产；M4 默认 OFF 灰度、真正 GTBox UI 按钮/UIA 作弊验收尚未做。
- 下一节点 **Round365**；G/E 需保持 clean/ff 同步后从 E 推送（本轮推送记录提交只同步本地/E，不随本次推送上 GitHub）。
