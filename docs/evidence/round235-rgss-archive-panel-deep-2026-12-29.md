# Round92 证据（非注入分支）：真实 HeNTeRia 加密包副本上的 F8 面板深入交互

日期：2026-12-29（Asia/Shanghai）
版本：1.88.60（无 bump；脚本安装型非注入分支）
审计根：`G:\DeepSeek\gtbox-audit-20261224\r235-rgss-archive-panel-deep`（原 H 路径同内容）
说明：用户 2026-12-29 指出该方向偏到“F8 脚本安装测试作弊，而非注入作弊”。本记录**只作为 G3.3/G7 脚本型分支证据，不计入注入进度**。

## 1. 样本与规则
- 样本：`E:\Other\Game\F95Zon\RPG\[RPG] HeNTeRia Chronicles Chap.1`（`Game.rgss3a` 为真实 RGSSAD v3；上一轮已验）。
- 仅在游戏文件夹内建立 `_gtbox_verify_r235` 临时副本/隔离数据（备份也在其内）；不修改原目录；结束删除副本。
- 使用安装版 H CLI 1.88.60 `cheat --apply --god` 安装（写 `Data\Scripts.gtbox.rvdata2` + `Game.ini Scripts=`，**脚本安装，非注入**）；结束时 `cheat --remove`。

## 2. 实际结果（脚本：`r235-rgss-archive-panel-deep\r235_panel_deep.py`）
- 原目录：`Game.ini` `AB241AF5…`、`Game.rgss3a` `000BEA0A…`、292 文件；副本文件数/哈希一致。
- 安装 exit0：`已安装 RGSS 作弊脚本（加密包 v3）：Data\Scripts.gtbox.rvdata2（F8 呼出面板）`。
- 启动：PID 41524，窗口 `HeNTeRia Chronicles (update 6 20$+ ver.)`，客户区 544×416。
- `Enter`（New Game）→ Shady Duck 开场对话（多批）；批次 3 推进完后按 F8：`PANEL_OPENED at batch 3`。
- 面板主项 OCR（2x）读到全部 12 项：`金钱 +10000`、`全员恢复`、`无敌：开`、`穿墙：关`、`不遇敌：关`、`移速：1x`、`物品 / 武器 / 防具`、`技能`、`开关`、`变量`、`传送（地图）`、`关闭`；状态窗 `金钱：… / 地图：… / GTBox 1.3.0`（数字 OCR 不稳，不据此断言坐标）。
- 状态切换（OCR 确认）：
  - `11-gold`：Enter（金钱 +10000）后状态行 OCR 仅见 `金钱．`，本轮未清晰读到 `10000`（Round91 的其它运行中 4x 英文 OCR 曾读到 `: 10000`）。
  - `12-god-off` / `13-noclip-on`：`无敌：关`、`穿墙：开`。
  - `14-encounter-on`：`无敌：关 穿墙：开 不遇敌：开`（OCR 近似 `丶遇敌：开`）。
  - `15-speed-2x`：`无敌：关 穿墙：开 不遇敌：开 移速：2x`（OCR `速：2x`）。
- 列表交互时序有偏差：`16-switches-list`–`19-vars-list` 截图仍显示主面板；到 `20-var-incremented` 才显示开关列表（`…Off Moving [OFF] Fadeout… [OFF] …`）。此时按键落在了列表模式，**是否翻转首项未能在 OCR 中确认**；变量列表本轮未到达。此前 Round88 在 sayoko 松散包已确认开关 `[OFF]→[ON]` 与变量 +1；本轮不作为已确认项。
- `21-main-after-var`：Esc 回到主面板；`22-closed`：Esc 回地图（OCR 空/转场）；`23-after-enter` 空白；`24-reopen`：再按 F8 **重新打开面板**（`REOPEN_DETECTED True`），OCR 读到状态保持 `无敌：关 穿墙：开 不遇敌：开 移速：2x`；`26-closed-again` 关闭（OCR 空）。
- `PostMessageW WM_CLOSE` → 游戏 exit 0。
- `cheat --remove`：`加密包已从备份还原；Game.ini 已从备份还原`。
- 清理：`CLEANUP verifyExists False origIniSame True origArcSame True origFilesSame True origFiles 292`；无残留进程。

## 3. 结论与边界
- 在真实加密包（RGSSAD v3）副本上，**脚本安装型** F8 面板可进入新游戏后打开，加金钱/无敌/穿墙/不遇敌/移速状态切换由 OCR 确认，关闭后 F8 可重开并保持状态；卸载从备份逐字节还原。
- 证据局限：开关列表翻转/变量+1 在本轮加密包运行中未清晰确认（时序偏差）；状态数字 OCR 不稳；该验证不涉及进程注入。
- 本轮无代码变更、无版本 bump；测试副本已删、原目录未改。
- 2026-12-29 工作根迁移到 `G:\DeepSeek`；本证据已归档到 G 审计目录（H 历史保留）。
