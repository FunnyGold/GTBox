# Round393 证据：GTBox 1.89.15 发布完成记录（本地发布/H 验证矩阵；未 Release 上传）

- 日期：2027-01-02；轮次：Round393（goal round 392 自动轮）
- 版本/构建：1.89.15；构建提交 **1146ff12dd8cbcc3cf7c07b359024f9365c07b31**（publish.ps1 从 clean HEAD 构建，ProductVersion `1.89.15+1146ff12…`）。
- 产物：`dist\GTBox-1.89.15-win-x64`（GTBox.exe 74,708,162B / gtbox-cli.exe 76,562,345B，build-info.json/checksums.txt/docs/g1/own-locale/tests/README）；`GTBox-1.89.15-win-x64.zip` 111,786,014B（SHA 前缀 `e0721695f86dd445`）；`GTBox-1.89.15-Setup.exe` 100,802,067B（SHA 前缀 `20118845e005ebec`）；E dist 已同步并保留 1.89.11–1.89.15。
- H 安装：`H:\Game\Other\GTBox` app 74,708,162B / CLI 76,562,345B，均 `1.89.15+1146ff12dd8cbcc3cf7c07b359024f9365c07b31`；真实 Godot APPDATA 未写；无残留进程。
- **H 1.89.15 真机验证矩阵**：
  - r516：H 隔离 selftest **1813/1813 PASS**（含 3 项新增 T2 地图页传送校验）。
  - r518：H 真机 UI rux 地图页传送：X/Y=10/5 读回→点击传送到坐标→3.0s UIA 捕获“RGSS 注入已执行，但未观察到玩家到达 (10,5)（当前 X 20, Y 9；可能在对话/事件中），请结束对话后再试”；旧成功 Toast 未出现；玩家仍 (20,9)；hostTestExit=0、265.77s、无残留。
  - r519：H 真机 UI sayoko 地图页传送成功保持：X/Y=8/7→原 Toast“已通过 RGSS 注入传送”、live-map (1,0)→(8,7)、UIA“玩家：X 8, Y 7”；hostTestExit=0、176.28s、无残留。
  - r520：H 真机 UI HeNTeRia 地图页传送：X/Y=12/12 读回→旧成功 Toast 未出现、玩家仍 (10,13)（Skip Intro 0/625 可通行+EV001）；hostTestExit=0、185.69s、无残留（新失败文案未在 1/4s 快照捕获；同 H 构建 r518 rux 3.0s 已捕获）。
  - r521/r522：H 真机 UI sayoko“修改”页 8 按钮：r521 首次 06-restore 点击未命中（fail 对照）；**r522 干净 8/8 按钮 ok、digest 独立重算 ALL_MATCH True、hostTestExit=0、175.5s、无残留**（host 71920/game 69088，创建 01:28:40，manifest 64）。
- 未完成：**`dist/gtbox-update.json` 未更新为 1.89.15 官方清单；GitHub Release 未创建/tag 未打/未签名**（`tools/release_github.py` 真实上传需单独授权，且其 commit 参数须等于当前 HEAD；官方构建提交为 1146ff12，后续文档提交使 HEAD 前移，需在 release 轮按流程处理；可先 `--dry-run` 检查）。未把未授权 Release 当作完成。
- 下一步：Round394 可补 `gtbox-update.json` 方案/最终核对；**Round395 推送节点**（G/E clean、ahead10、远端 main 14461061…）；Release 上传/签名另行授权后执行。
