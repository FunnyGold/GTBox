# Round345 T2 推送节点记录（2027-01-01）：从 E 推送 GitHub main

- 日期：2027-01-01
- 轮次：文档 Round345（goal round 344 自动轮；推送节点，Round335 后第 10 轮）
- 范围：仅本地 Git 推送；**未创建 Release/tag、未签名**；未改产品代码/资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**；本轮无新的作弊 UI 验收（仍为实验/协议预研，操作入口不是 GTBox 按钮/UIA）。

## 1. 推送核对

- 推送前：G/E HEAD `94ef5508` clean；E `origin/main..main`=**11**；远端 main `d61bb256ed1f4d7aaf08adbe343749f01c23cff3`；`merge-base`=该远端提交。
- 从 E 镜像（origin=`https://github.com/FunnyGold/GTBox.git`）执行 `git push origin main`：**成功** `d61bb256..94ef5508  main -> main`。
- 推送后远端 main：**`94ef55086f7b471ab0067d2998bcc28ef84c40e2`**；`ahead_after=0`。
- 本推送节点记录提交本身在推送之后创建；按既有节奏，本地将再领先 1 个提交，留待下一节点 **Round355** 推送。

## 2. 推送的 11 个提交（范围 d61bb256..94ef5508）

| 提交 | 摘要 |
|---|---|
| `19384e7a` | Round335 推送节点记录（本地上节点记录） |
| `3ec15d2d` | T2 Stage2 M2 加固：overlapped I/O/停止超时/Disable-in-Active；M3 HO 设计冻结 |
| `57f90596` | T2 Stage2 M3.1/M3.2：C# G1 模型 + Host-Outbound 传输/命令通道 + 假探针 77 测试 |
| `6a4f1fcd` | T2 Stage2 M3.3：FPC stub HO 请求循环 + C# 宿主真实管道联测 18/18 |
| `0ccee77f` | T2 Stage2 M3.3 stub 生命周期：nonce TTL/quota + Disable-in-Active + 错误 sid/version；FPC 23×3 |
| `43e9e421` | T2 Stage2 M3.4 首段：G1InitV2 + 固定 Ruby + 主线程 RGSSEval + 状态文件（假 RGSS301） |
| `6d988e53` | T2 Stage2 M3.4 真实 rux 隔离：实验注入宿主 + Real 探针（状态 Ruby/AnsiString 清理/关闭） |
| `a74434b5` | T2 Stage2 M3.4 重启加固：固定缓冲（SID/statePath/nonce）+ 活动态二次 Init 拒绝 + 同进程第二会话 + WM_QUIT 关闭 |
| `20c89d92` | T2 Stage2 M3.4 生命周期加固：递归入口锁 + G1 模式锁（旧 Run/AuthInit/RunAuth 拒绝；G1InitV2 重启允许）+ 陈旧状态文件失败关闭 |
| `e3a2d8b0` | M3.5 主线程队列只读设计审查文档（G1QueueCs/WM_APP+78/1000-5000ms/busy-unknown） |
| `94ef5508` | T2 Stage2 M3.5 主线程队列核心：WM_APP+78 单槽队列 + 1000ms timeout_not_started/5000ms unknown；C# 分类 + 假探针故障；queue22×3+fake9×3+C#98×3+real39×3 |

## 3. 推送前验证与状态

- 上一轮 r455 最终验证：真实 rux **3×39/39**（仅正常执行路径；PID 21704/56136/55032；wm_quit(3) exit0）、假 RGSS **3×9/9**、队列时序 **3×22/22**（pending 1002–1004ms、unknown 5003ms、晚到 +78 不执行、running state_read busy、完成后核对清 Unknown）、C# **3×98/98**、r443 stub **23/23**；审计 r455 manifest 47 文件全部一致；证据 `docs/evidence/round444-t2-stage2-m3-queue-2027-01-01.md`。
- 产品/资产：主探针/产品资产仍 40,960B SHA `0550fe354f4b341ff0499427e5afd3382133ffe5fff084a3255859cf8a0da909`；产品代码未改。
- 环境：H `1.89.14+ff210578…`；E dist 1.89.10–1.89.14（5 版）；E 根 `E:\LinShi\AI` 仅 `.gtbox-audit-tmp`/`DSH`/`tools`；真实 `%APPDATA%\Godot` 最新写入 2026-12-30 17:55（本地）；测试使用隔离 APPDATA/rux 副本（最新写入 2026-12-21、无 `Scripts.gtbox.rvdata2`）；无残留进程。

## 4. 未完成/下一步

- M3.5 仍未验：G1Stop while pending/running、Disable while running、真实 rux 卡顿/长 Eval 下的 `busy`/`timeout_not_started`/`unknown`；G1Init 对旧 Eval 的有界等待；跨模块 bootstrap 旧 +77 与 +78 共存；`CancelIoEx` 后取消完成无限等待；`StatePath` UTF-16/Unicode；生命周期并发压力、`-2106` 失败注入、1024 nonce 满额/TTL 压力、真实效果/F8/实时地图。
- 仍未改产品 `GTBox.Core`/`BridgeErrorCodes`/`RgssInjectionClient`/`RgssAudit`/产品探针/资产；M4 默认 OFF 灰度、真正 GTBox UI 按钮/UIA 作弊验收尚未做。
- 下一节点 Round355；G/E 需保持 clean/ff 同步后从 E 推送。
