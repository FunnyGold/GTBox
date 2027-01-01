# Round375 T2 推送节点记录（2027-01-01）：从 E 推送 GitHub main（RGSS 三样本 UI 验收 + M3.5 并发预研）

- 日期：2027-01-01
- 轮次：文档 Round375（goal round 374 自动轮；推送节点，Round365 后第 10 轮）
- 范围：仅本地 Git 推送；**未创建 Release/tag、未签名**；未改产品代码/资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**；本轮无新的作弊 UI 验收运行（沿用 r498/r499/r500/r502/r501/r503 六轮 + r504 总核验）。

## 1. 推送核对

- 推送前：G/E HEAD `0e835028` clean；E `origin/main..main`=**10**；远端 main `2337f582c0d3bbfefb99f1448e591faf8f9c0c86`；`merge-base`=该远端提交。
- 从 E 镜像（origin=`https://github.com/FunnyGold/GTBox.git`）执行 `git push origin main`：**成功** `2337f582..0e835028  main -> main`，`push_exit=0`。
- 推送后远端 main：**`0e835028030231293b990365304434b75486d3d7`**；`ahead_after=0`。
- 本推送节点记录提交本身在推送之后创建；按既有节奏，本地将再领先 1 个提交，留待下一节点 **Round385** 推送。

## 2. 推送的 10 个提交（范围 2337f582..0e835028）

| 提交 | 摘要 |
|---|---|
| `a1d10454` | Round365 推送节点记录（本地上节点记录） |
| `fa1107fe` | T2 M3.5 G1 running Disable 过渡期间并发 bootstrap 旧 AuthRun（-2106 1500ms、AuthRun -1003 ~5706ms、第二次 Disable 0、之后 AuthRun 0；running 3×85、default 3×79、fast 3×82；r495） |
| `78fd09bf` | T2 M3.5 G1 pending Disable 后窗口线程仍暂停期间并发 bootstrap 旧 AuthRun（恢复后 0，300–301ms；default 3×81、running 3×85、fast 3×82；r497） |
| `b704ccfa` | H1.89.14 rux 真实 GTBox UI 作弊验收首轮：覆盖层“修改”页 8 按钮 → RGSS HMAC 桥 → 真实状态读回；8/8、digest ALL_MATCH（与 H1.89.13 r429/r430 一致）、legacy -2013、干净退出（r498） |
| `3611fea9` | H1.89.14 rux 第二轮独立进程 UI 验收：新 PID/新会话、8/8、与 r498 序列一致（r499） |
| `bfb20bab` | H1.89.14 sayoko 真实 GTBox UI 验收：8/8、digest ALL_MATCH、map96「D 标题」(1,0)（r500） |
| `fcfd7c8f` | H1.89.14 HeNTeRia 真实 GTBox UI 验收：仅 ENTER 进 New Game 并推进至 map221「Skip Intro」(10,13)、8/8、digest ALL_MATCH（r501，含 fail1 等待参数调试） |
| `dde8628d` | H1.89.14 sayoko 第二轮独立进程 UI 验收：8/8、与 r500 序列一致（r502） |
| `310db1ad` | H1.89.14 HeNTeRia 第二轮独立进程 UI 验收：8/8、与 r501 序列一致（r503） |
| `0e835028` | Round374 三样本×两轮 UI 验收矩阵总核验：manifest 491 条目一致、8 按钮/ALL_MATCH/同两轮序列一致、H 与产品探针 SHA 未变（r504 ALL_RUNS_OK True） |

## 3. 推送前验证与状态

- 最近审计 r504（`r504-t2-rgss-ui-acceptance-matrix-2027-01-01\verification.json`）：六轮 rux r498/r499、sayoko r500/r502、HeNTeRia r501/r503 全部复核通过——manifest 491 条目一致；每轮 bridge-audit 10 行（attach+8 action `overlay:modifier:button` ok evalRc0 带 stateDigest+disable_skip）；8 按钮 ok；digest 独立重算 ALL_MATCH True；hostTestExit=0/wmClose=true；同样本两轮 action+stateDigest 序列完全一致；H1.89.14（app 74,707,298B SHA `28dec0fa…fa7f8b`）与产品探针 40,960B SHA `0550fe35…0909` 六轮一致。
- 推送前状态：H app/CLI 均 `1.89.14+ff210578…`；E dist **1.89.10–1.89.14**（5 版）；E 根仅 `.gtbox-audit-tmp/DSH/tools`；真实 `%APPDATA%\Godot` 最新 2026-12-30 17:55；无残留进程；共享任务无 `in_progress`。
- 未创建 Release/tag、未签名；未改产品代码/资产；H 未重装。

## 4. 边界

- 六轮 UI 验收均在同一 H1.89.14、同一 rux/sayoko/HeNTeRia 隔离样本上完成；**未做跨版本/OS 重启、强杀/超时矩阵、HeNTeRia map84 战斗/事件推进、字体/缺字验收**。
- `stateDigest` 是状态字段拼接后的 SHA-256 交叉校验，**不是 HMAC/签名**；RGSS 数据面仍为远程线程 HMAC-SHA256，**未接 G1 命名管道**；M4/Core 提升与默认 OFF 仍未实施。
- M3.5 并发组合（r495/r497）仍是实验宿主/实验探针协议预研，**不是 GTBox UI 验收**；当前真机 UI 验收覆盖“修改”页 8 按钮（三样本各两轮），未覆盖“地图”页传送等其它 UI 控件在当前版本的复验。

## 5. 下一步

1. 下一推送节点 **Round385**（本次推送记录提交在推送后创建，本地领先 1）。
2. 继续 T2/注入主线：评估在 H1.89.14 上补做“地图”页传送等其它 GTBox UI 控件真机验收、`RgssInjectionClient` 卸载边界、看门狗触发路径、Core/M4 边界与 G1 命名管道接入评估。
3. 保持保护真实 H 数据/APPDATA、不测“魔女的侵袭”、脚本/F8 不计注入的口径。
