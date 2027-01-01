# Round395 T2 推送节点记录（2027-01-02）：从 E 推送 GitHub main（1.89.15 传送状态核对修复/发布/H 验证矩阵）

- 日期：2027-01-02
- 轮次：文档 Round395（goal round 394 自动轮；推送节点，Round385 后第 10 轮）
- 范围：仅本地 Git 推送；**未创建 Release/tag、未签名**；H 已为 **1.89.15+1146ff12dd8cbcc3cf7c07b359024f9365c07b31**；`dist/gtbox-update.json` 官方清单未更新（待 release 轮/授权）。

## 1. 推送核对

- 推送前：G/E HEAD `8291c931` clean；E `origin/main..main`=**11**；远端 main `14461061a6bcf8d1f767629b1c8987c2ffd86b2a`；merge-base 相同。
- 从 E 镜像 `git push origin main`：**成功** `14461061..8291c931  main -> main`（push_exit=0）。
- 推送后远端 main：**`8291c931ed13a104c5f207af358b4a8bfe4690df`**；ahead_after=0。
- 本推送记录提交在推送后创建；本地再领先 1 个提交，留待下一节点 **Round405** 推送。

## 2. 推送的 11 个提交（14461061..8291c931）

| 提交 | 摘要 |
|---|---|
| `f68d0e78` | Round385 推送节点记录 |
| `9eb91672` | 1.89.15 递增版本号（3 csproj + GTBox.iss）+ release-notes-1.89.15 + Release 构建 App/CLI 0 错误 |
| `d4199a67` | Round387 1.89.15 打包/安装前置核查（阻断/未打包/未安装） |
| `1146ff12` | release 1.89.15：递增 publish.ps1 默认版本到 1.89.15（官方构建提交） |
| `d6e51f24` | 1.89.15 publish（clean 1146ff12）+ Setup 编译 + H 静默安装；E dist 1.89.11–15 |
| `784362be` | H 1.89.15 隔离 selftest 1813/1813 + H 真机 UI rux 失败提示（r518，3.0s 新提示） |
| `7432cf0a` | H 1.89.15 sayoko 地图页传送成功路径（r519，(1,0)→(8,7)） |
| `1ba5efc5` | H 1.89.15 HeNTeRia 地图页传送复核（r520，旧成功 Toast 消失、玩家仍 (10,13)） |
| `94ebba14` | H 1.89.15 sayoko“修改”页 8 按钮抽检（r522 8/8 + ALL_MATCH True；r521 fail 对照） |
| `8d23f312` | Round393 1.89.15 发布完成记录（本地发布/H 矩阵齐；update/Release 未上传） |
| `8291c931` | Round394 Round395 推送前最终核对 |

## 3. 推送前验证与状态

- H 1.89.15 验证矩阵：r516 selftest **1813/1813 PASS**；r518 rux 地图页传送 3.0s 捕获新失败提示“RGSS 注入已执行，但未观察到玩家到达 (10,5)（当前 X 20, Y 9；可能在对话/事件中），请结束对话后再试”、旧成功 Toast 消失、玩家仍 (20,9)；r519 sayoko 成功保持 (1,0)→(8,7)、原 Toast；r520 HeNTeRia 旧成功 Toast 消失、玩家仍 (10,13)；r522 sayoko 8 按钮 8/8 + digest ALL_MATCH True。
- 发布：版本 1.89.15（构建提交 1146ff12…）；Setup **100,802,067B**（SHA 前缀 `20118845e005ebec`）、zip **111,786,014B**（SHA 前缀 `e0721695f86dd445`）；H app 74,708,162B / CLI 76,562,345B，均 `1.89.15+1146ff12…`；E dist 1.89.11–1.89.15。
- 推送前状态：G/E clean、ahead11、远端 `14461061…`、H 1.89.15、E dist 1.89.11–15、Godot APPDATA 2026-12-30 17:55、无残留进程；共享任务无 in_progress。

## 4. 边界与下一步

- **未创建 GitHub Release/tag、未签名**；`dist/gtbox-update.json` 未更新为 1.89.15 官方清单（`tools/release_github.py` 真实上传需单独授权；其 commit 参数须=当前 HEAD，而官方构建提交 1146ff12 已落后于文档 HEAD，需在 release 轮按流程处理）。
- 1.89.15 本地发布与 H 验证矩阵齐；HeNTeRia H 上仅验证“旧成功 Toast 消失/玩家仍 (10,13)”，新失败文案未在该轮 1/4s 快照捕获（同 H 构建 rux r518 已捕获）。
- 下一步：Round396+ 处理 `gtbox-update.json` 官方清单与 Release（如需授权）/签名，以及后续 T2 收尾/地图页传送在自由地图上的第二样本成功验收、M4/Core 边界；本记录提交留待 Round405 推送。
