# Round365 T2 推送节点记录（2027-01-01）：从 E 推送 GitHub main

- 日期：2027-01-01
- 轮次：文档 Round365（goal round 364 自动轮；推送节点，Round355 后第 10 轮）
- 范围：仅本地 Git 推送；**未创建 Release/tag、未签名**；未改产品代码/资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**；本轮无新的作弊 UI 验收（仍为实验/协议预研，操作入口不是 GTBox 按钮/UIA）。

## 1. 推送核对

- 推送前：G/E HEAD `2337f582` clean；E `origin/main..main`=**10**；远端 main `3ade629d3f1e2ca3edf62452ccc11680a138f489`；`merge-base`=该远端提交。
- 从 E 镜像（origin=`https://github.com/FunnyGold/GTBox.git`）执行 `git push origin main`：**成功** `3ade629d..2337f582  main -> main`。
- 推送后远端 main：**`2337f582c0d3bbfefb99f1448e591faf8f9c0c86`**；`ahead_after=0`。
- 本推送节点记录提交本身在推送之后创建；按既有节奏，本地将再领先 1 个提交，留待下一节点 **Round375** 推送。

## 2. 推送的 10 个提交（范围 3ade629d..2337f582）

| 提交 | 摘要 |
|---|---|
| `658f4bd0` | Round355 推送节点记录（本地上节点记录） |
| `985581fa` | T2 M3.5 nonce 1024 配额/TTL 恢复（1021 次后 signed quota、31s 后首次恢复） |
| `a4c45f0f` | T2 M3.5 StatePath Unicode/UTF-16（UTF-16 配置→UTF-8 Ruby + 宽文件 API） |
| `a41ab22e` | T2 M3.5 真实 rux running Eval<5s Disable（sleep3 触发、qDone 排空） |
| `a17b05b2` | T2 M3.5 CancelIoEx 有界取消（堆 OVERLAPPED/独立事件，安全泄漏不无限等待） |
| `ed406c62` | T2 M3.5 生命周期多线程并发压力（8 线程混合 400 调用 + 并发 G1Stop/Disable） |
| `ba21d5cb` | T2 M3.5 跨模块 bootstrap 旧 AuthRun（+77）与 G1 队列子类（+78）顺序共存 |
| `9a5234c7` | T2 M3.5 StatePath 补充平面 emoji（代理对）与长文件名路径 |
| `02fad315` | T2 M3.5 G1 慢 Eval 运行期间并发 bootstrap 旧 AuthRun（+77/+78 真正交错） |
| `2337f582` | T2 M3.5 G1 pending（窗口线程暂停）期间并发 bootstrap 旧 AuthRun（+77/+78） |

## 3. 推送前验证与状态

- 上一轮 r493 最终验证：
  - 真实 rux 默认 **3×79**（PID 49020/66460/58400；20,287/20,209/20,051ms；pending 并发 bootstrap AuthRun 0，等待 705/710/710ms；slowEval 并发 -1003 ~5005ms；emoji 长路径 193 UTF-16 码元；顺序共存/重启/Disable -2019）；
  - 真实 rux running-disable（sleep6）**3×82**（PID 43936/60552/56196；26,155/26,241/26,155ms；-2106 1500/1501/1501ms、EOF 6007/6008/6009ms、第二次 Disable 5/3/4ms）；
  - 真实 rux running-disable-fast（sleep3）**3×82**（PID 65040/39584/67176；23,125/23,149/23,191ms；-2106 1500ms×3、EOF 3006/3009/3010ms、第二次 Disable 4/3/4ms）；
  - lifecycle **3×13**（2,332/2,283/2,278ms；混合 400 调用 mismatch0、8 线程并发 G1Stop 全 0、8 线程并发 Disable 全 0）；
  - nonce **3×14**（39,364/38,922/38,967ms）；initwait **3×7**、队列 **3×25**、停止/Disable **3×39**、假 RGSS **3×9**、C# **3×98**、stub **23**；
  - 审计 r493 manifest **103** 文件全部一致；证据 `docs/evidence/round464-t2-stage2-m3-bootstrap-pending-2027-01-01.md`。
- 探针/资产：实验探针源码 84,518B SHA `2c8b0a78…e3b8ea`；DLL 243,712B SHA `6ae68158…34a68ed1`；产品探针/资产仍 40,960B SHA `0550fe354f4b341ff0499427e5afd3382133ffe5fff084a3255859cf8a0da909`；产品代码未改。
- 环境：H `1.89.14+ff210578…`；E dist 1.89.10–1.89.14（5 版）；E 根 `E:\LinShi\AI` 仅 `.gtbox-audit-tmp`/`DSH`/`tools`；真实 `%APPDATA%\Godot` 最新写入 2026-12-30 17:55（本地）；测试使用隔离 APPDATA/rux 副本（最新写入 2026-12-21、无 `Scripts.gtbox.rvdata2`）；无残留进程。

## 4. 未完成/下一步

- 仍未验：G1 Disable/Stop 过渡期间并发旧 AuthRun（+77）；`CancelIoEx` 取消后 500ms 仍未完成的极端驱动 I/O；Unicode 接近 255/MAX_PATH/UNC/多 emoji；Disable 约 1.5s 临界竞争；真实效果/F8/实时地图。
- 仍未改产品 `GTBox.Core`/`BridgeErrorCodes`/`RgssInjectionClient`/`RgssAudit`/产品探针/资产；M4 默认 OFF 灰度、真正 GTBox UI 按钮/UIA 作弊验收尚未做。
- 下一节点 **Round375**；G/E 需保持 clean/ff 同步后从 E 推送（本轮推送记录提交只同步本地/E，不随本次推送上 GitHub）。
