# Round104 证据（注入主线，T2）：真实注入 F8 交互闭环（加钱 0→10000、无敌开关→true）+ Round105 GitHub 推送

日期：2026-12-29（Asia/Shanghai）
轮次：Round 104（goal round 105；**Round105 每 10 轮 GitHub 推送节点**）
工作根：`G:\DeepSeek`；仓库：`G:\DeepSeek\GTBox`；审计：`G:\DeepSeek\gtbox-audit-20261224\r246-t2-f8-maptest`
版本：1.88.71（本轮无产品源码/版本改动；审计与推送轮）
本轮性质：**注入主线**（T2 真实注入 F8 面板交互引擎效果验证）+ **Round105 GitHub 推送**，非脚本安装/非字体分支。

## 1. 目的

Round103 已证明 sayoko 直注下 F8 面板可打开、MapProbe 可写 JSON；本轮补**真实按键交互的引擎效果闭环**：
- 面板默认项「金钱 +10000」按 ENTER 后 `$game_party.gold` 实际变化；
- 移光标到「无敌」按 ENTER 后 `GTBoxCheats.god?` 实际变化；
- 用 RGSSEval 执行只读探针脚本读值写标记文件（不写游戏文件），并核对 OCR/清单/退出。

## 2. 方法（`sayoko_f8_gold_audit.py`）

- 原版 `E:\Other\Game\F95Zon\玩一半\sayoko\Game.exe`（RGSS301，x86/WOW64）；隔离 `APPDATA`/`LOCALAPPDATA`；探针 `GTBoxRgssProbe32.dll`（v3）+ `RgssCheats.BuildRubyScript`（`sayoko-cheat-root.rb`，含首行 `# encoding: UTF-8` 与 `::` 根命名空间变换）。
- 注入后先 RGSSEval 写 `gold_before.txt`（`$game_party.gold.to_s`）→ 前台发送 F8 → OCR/截图 → 发送 ENTER（默认首项 金钱+10000）→ OCR → RGSSEval 写 `gold_after.txt` → 发送 DOWN×2+ENTER（移光标到第 3 项「无敌」并切换）→ OCR → RGSSEval 写 `god_after.txt`（`::GTBoxCheats.god?.to_s`）→ WM_CLOSE。
- 标记文件目录：`r246-t2-f8-maptest\sayoko-gold-run\markers\`。

## 3. 结果（`sayoko-gold-run\sayoko-f8-gold-result.json`、`sayoko-gold.out.txt`）

- `evalCheatReturn=0`（完整作弊脚本执行成功）；`mapExists=true`（live-map JSON）。
- **金钱**：`gold_before.txt = 0` → F8 打开 GTBox 面板（OCR 读取命令列表 + 「地图：96 … GTBox 1.3.9」）→ ENTER → **`gold_after.txt = 10000`**；OCR afterEnter 仍显示面板/地图状态。
- **无敌**：DOWN×2+ENTER 后 OCR 读到「无敌：**开** 穿墙：关 不遇敌：关 …」且 **`god_after.txt = true`**。
- 关闭：`WM_CLOSE` → `exited=true exitCode=0`；无残留 `Game`/`GTBox`。
- 清单：sayoko 运行后 **4086 文件/450,027,368 字节 same=true**（`sayoko-manifest-compare-after-round104.json`）；未写 Scripts/Game.ini/存档；APPDATA 隔离。
- 结论：**通过真实注入 Ruby + 真实 F8/ENTER/DOWN 按键，修改器面板的加钱/无敌引擎效果已用目标内变量读回确认**（非脚本安装、非伪造界面）；此前 Round103 的 F8 面板/MapProbe 证据与本轮闭环一致。
- 说明：仍为**探针直注**路径（sayoko 宿主嵌入路径子窗黑屏属宿主/游戏自身问题，未修复）；rux 宿主嵌入 F8 仍受长对话 message busy 限制未打开面板（Round102/103 记录）；不把直注结果冒充宿主嵌入 F8 验收。

## 4. Round105 GitHub 推送（本节点）

- 推送前：G/E clean、HEAD 一致（ff 同步）、`git ls-remote https://github.com/FunnyGold/GTBox.git refs/heads/main` 回读旧值 `dd6ae9630409a3325a7692ef939196da4fc1f875`；E 镜像 `origin`=`https://github.com/FunnyGold/GTBox.git`、`dev`=`G:\DeepSeek\GTBox`。
- 推送：仅从 E 镜像执行 `git push origin main`；范围 **`dd6ae963..<本轮最终 docs 提交>`**；推送后回读远端 main 与本地 E/G HEAD 一致；未 Release、未签名、未推其他分支/标签。
- 远端 main 最终 SHA 与提交数见本轮最终回复/交接快照（文档在推送前提交，无法在文档内写入自身提交哈希）。
- E dist 保留 **1.88.67–1.88.71 五版**（Round103 已复制）；H 安装仍 `1.88.71+d0085297605a4b5475d387887b1e184a635c47a4`；无残留进程。

## 5. 门禁/状态
- 本轮无产品源码/版本改动（1.88.71 保持）；Debug 1777 / H 1776 沿用 Round103 门禁；H CLI bridge 烟测沿用 Round103（PID 5376/298ms）。
- 推送前核对：G/E clean、ff、ls-remote；推送后回读远端 SHA=HEAD（见最终回复）。

## 6. 边界与下一步（Round105 后 / T2 继续）
- 宿主嵌入路径 F8 面板（rux 对话 busy / sayoko 嵌入黑屏）仍未在 GTBox 宿主内实际打开；直注路径 F8 面板/加钱/无敌/MapProbe 已真实闭环。
- sayoko 嵌入黑屏根因未定位（Round101 已证非 RGSS 注入；属宿主嵌入/游戏自身）。
- 看门狗“探针导致黑屏”路径未真实触发；RGSS 探针仍未接统一 G1 桥/IPC/HMAC 审计；`RgssInjectionClient` 无卸载。
- 下一步（Round105 后续，T2 收尾/T3 准备）：①宿主嵌入 F8 的无 busy 场景验收（rux 对话结束/切可操作地图，或 sayoko 嵌入修复）；②定位 sayoko 嵌入黑屏；③RGSS 探针接统一 G1 桥/会话 token/HMAC 审计；④T2 完成度评估与 T3（MZ CDP 完整产品+G4.1）规划；保持每轮文档/记忆记录与每 10 轮（115）推送节奏。

## 7. 证据文件清单
- `r246-t2-f8-maptest\sayoko_f8_gold_audit.py`、`sayoko-gold.out.txt`、`sayoko-gold-run\sayoko-f8-gold-result.json`、`sayoko-gold-run\markers\{gold_before,gold_after,god_after}.txt`、`sayoko-gold-run\gold-0*.png`
- `r246-t2-f8-maptest\sayoko-manifest-compare-after-round104.json`
- 推送前后回读：最终回复 / 交接快照
