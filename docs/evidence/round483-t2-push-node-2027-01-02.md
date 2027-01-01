# Round385 T2 推送节点记录（2027-01-02）：从 E 推送 GitHub main（地图页传送验收/边界 + 传送状态核对修复）

- 日期：2027-01-02
- 轮次：文档 Round385（goal round 384 自动轮；推送节点，Round375 后第 10 轮）
- 范围：仅本地 Git 推送；**未创建 Release/tag、未签名**；H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**（1.89.15 尚未发布/安装，修复代码已在源码中）。

## 1. 推送核对

- 推送前：G/E HEAD `14461061` clean；E `origin/main..main`=**10**；远端 main `0e835028030231293b990365304434b75486d3d7`；merge-base 相同。
- 从 E 镜像 `git push origin main`：**成功** `0e835028..14461061  main -> main`（push_exit=0）。
- 推送后远端 main：**`14461061a6bcf8d1f767629b1c8987c2ffd86b2a`**；ahead_after=0。
- 本推送记录提交在推送后创建；本地再领先 1 个提交，留待下一节点 **Round395** 推送。

## 2. 推送的 10 个提交（0e835028..14461061）

| 提交 | 摘要 |
|---|---|
| `b6ce7b30` | Round375 推送节点记录 |
| `261245c2` | H1.89.14 sayoko 地图页传送真实 GTBox UI 验收通过：X/Y=8/7→(1,0)→(8,7)，Toast+UIA+live-map（r505） |
| `ea366512` | H1.89.14 rux 地图页传送尝试边界（未通过）：X/Y=10/5、Toast 成功但玩家仍 (20,9)（r506） |
| `bfaa633e` | H1.89.14 HeNTeRia 地图页传送尝试边界（未通过）：X/Y=12/12、玩家仍 (10,13)；map221 Skip Intro 0/625 可通行+EV001（r507） |
| `c7cfb151` | H1.89.14 sayoko 地图页传送第二轮独立进程通过：(1,0)→(8,7)，与 r505 一致（r508） |
| `94ee8429` | H1.89.14 rux 地图页传送加强复核（40 次 ENTER+OCR，仍未通过/边界）；发现 Toast 仅=Eval rc0（r509） |
| `36b06678` | Round381 只读设计：传送状态核对修复 + M4/Core、RgssInjectionClient 软禁用、看门狗边界 |
| `f3dd6cd2` | T2 产品修复：TeleportRgssMapAsync 轮询 ReadRgssModifierStateAsync 核对 PlayerX/Y 再报成功，否则明确失败提示；新增 3 项 selftest；Debug 0 错、selftest 1814/1814（r510） |
| `49c76337` | Debug 构建真实 GTBox UI 复核：sayoko 成功保持（r511）；rux 旧成功 Toast 消失、r513 3.0s 捕获新失败提示（hostTestExit=0） |
| `14461061` | Round384 1.89.15 发布与验收清单（版本文件/构建/打包/H 安装/H 真机 UI 验收；未 bump/未构建/未安装） |

## 3. 推送前验证与状态

- r511（Debug sayoko）：X/Y=8/7 → Toast“已通过 RGSS 注入传送”、live-map (1,0)→(8,7)、UIA“玩家：X 8, Y 7”；host 50592/game 72292/会话 9c957f54bdc7b52f；174.86s；hostTestExit=0；manifest 40。
- r512/r513（Debug rux）：X/Y=10/5 读回，旧成功 Toast 不再出现；r513 3.0s 捕获“RGSS 注入已执行，但未观察到玩家到达 (10,5)（当前 X 20, Y 9；可能在对话/事件中），请结束对话后再试”；live-map 仍 (20,9)；host 71052/game 75428/会话 77f7e5bc07002d56；264.2s；hostTestExit=0；manifest 48。
- r510：Debug 构建 0 错误；隔离 selftest 1814/1814 全部通过（含 T2 地图页传送 3 项）；补丁仅 NativeHostWindow.xaml.cs + SelfTest.RgssMap.cs + SelfTest.cs；未改探针/HMAC/协议/脚本分支。
- 推送前状态：H app/CLI 均 `1.89.14+ff210578…`；E dist 1.89.10–1.89.14；真实 Godot APPDATA 2026-12-30 17:55；无残留；共享任务无 in_progress。

## 4. 边界与下一步

- **H 仍为 1.89.14，修复尚未发布/安装**；HeNTeRia 失败提示未用 Debug/H 复核；sayoko 传送成功两轮（r505/r508）；rux/HeNTeRia 传送在自由行走地图上仍待补成功验收。
- 下一步：1.89.15 版本 bump（3 csproj + GTBox.iss）→Debug/Release 构建→selftest→Setup/zip 打包→E dist→H 安装/H selftest→H 1.89.15 真机 UI 验收（sayoko 成功保持、rux/HeNTeRia 明确失败提示、8 按钮抽检），详见 `docs/计划-1.89.15发布与验收清单-2027-01-02.md`。`release_github.py` 真实 Release 上传需单独授权；未 Release/未签名。
- 本推送记录提交留待 Round395。
