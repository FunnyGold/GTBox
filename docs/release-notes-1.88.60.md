# GTBox 1.88.60 更新说明（Round90；本地构建，未 push/未 Release）

## G7/G3.3：真实 RGSS 加密包（RGSSAD v3）验收 + `RgssFontFix` 原包备份/逐字节还原
- 真实样本：`E:\Other\Game\F95Zon\RPG\[RPG] HeNTeRia Chronicles Chap.1`（`Game.rgss3a` v3，1250 条目、26,989,119B；`Data\Scripts.rvdata2` 156,582B）。
- 规则：仅在游戏文件夹内建 `_gtbox_verify_r233` 副本/隔离数据（备份也在该文件夹内），不修改原游戏；结束删除副本并核对原目录。
- `RgssCheats`（加密包路径）真实验证：
  - `cheat --apply --god` exit0：`已安装 RGSS 作弊脚本（加密包 v3）：Data\Scripts.gtbox.rvdata2`；`Game.ini` → `Scripts=Data\Scripts.gtbox.rvdata2`。
  - `archdump`：1251 条目 v3；`Data\Scripts.rvdata2` SHA-256 仍 `0749A1F3…`；`Data\Scripts.gtbox.rvdata2` 161,544B、`sections=133 GTBoxCheats=1 Main=1`。
  - 第二次 `--apply` 幂等（消息“未重复写入”，`Game.rgss3a`/`Game.ini` 哈希不变）。
  - 启动副本：窗口 `HeNTeRia Chronicles (update 6 20$+ ver.)`（544×416），字体日志 `font_default_name=VL Gothic,Microsoft YaHei,Noto Sans SC,SimHei,SimSun,Segoe UI Emoji`，`WM_CLOSE` exit0。
  - `cheat --remove`：`加密包已从备份还原；Game.ini 已从备份还原`；`archdump` 回到 1250 条目、`Scripts.gtbox.rvdata2` 不存在、原脚本哈希不变；`Game.rgss3a`/`Game.ini` 哈希与原件一致；文件列表一致；标记无残留。
- `RgssFontFix`（加密包路径）真实验证：
  - 1.88.59 首次观察：安装新增 `Data\Scripts.gtboxfont.rvdata2`（157,185B；`sections=133 GTBoxFontFix=1 Main=1`；原脚本哈希不变），启动窗口正常并写字体日志，`--uninstall` 移除条目/还原 `Game.ini`；但卸载通过重建容器实现，`Game.rgss3a` 容器字节/大小与原件不一致（条目内容 semantically 相同）。→ 本轮修复。
  - 1.88.60：`RgssFontFix` 加密包安装时在标记目录保存原包 `Game.rgss3a.bak`（首次安装），卸载优先从备份逐字节还原（无备份的旧标记仍走移除条目兜底）；自测新增“加密包卸载从备份逐字节还原（容器字节一致）”断言。
  - 真实 `HeNTeRia` 复验（待 H 安装后补记）。
- 自测：Debug **1769/1769 PASS**（原 1768 + 1 条新断言）。

## 边界
- 真实 `HeNTeRia` 仅验证启动到标题窗口 + 字体日志，未自动化进入地图/F8 面板（其标题是否 Scene_Map 未验证）；未做字体像素/OCR 缺字 A/B。
- 原包备份保存在 GTBox 数据目录（`fonts\rgss\<gameId>\Game.rgss3a.bak`）；本次测试数据目录在游戏文件夹内临时副本下，已随副本删除。生产环境备份在 GTBox data（与 `RgssCheats` 既有行为一致）。
- 从干净 HEAD d8350e34 重建 publish+setup 成功；H 安装 `1.88.60+d8350e34b436e08d7764f8e8afc2f1a0b518dd39`；H release selftest **1768/1768 PASS**（Debug **1769/1769**）。
- 安装版 H CLI 1.88.60 重跑真实 `HeNTeRia` 加密包验收：
  - RgssCheats：安装→启动（PID 44688，窗口 `HeNTeRia Chronicles (update 6 20$+ ver.)`，fallback 日志，exit0）→卸载从备份还原；`arcSameAsOrig/iniSameAsOrig/filesSame` 均 True、无标记残留、1250 条目。
  - RgssFontFix：安装 1251 条目（新增 `Data\\Scripts.gtboxfont.rvdata2` 157,185B、`GTBoxFontFix=1`、原脚本 SHA-256 不变）→启动（PID 43332，fallback 日志，exit0）→卸载 **`加密包已从备份还原；Game.ini Scripts 已还原为 Data\\Scripts.rvdata2`**；**`arcSameAsOrig True iniSameAsOrig True filesSame True`**（容器字节与原件一致）。
  - 临时 `_gtbox_verify_r233` 副本/数据/备份已删除；原 `HeNTeRia` 目录 292 文件与哈希未变。
- 本地镜像/dist 同步 1.88.60；GitHub 保持 `6a68b715`（新提交未 push）；未 Release/签名。


## Round91 补记（无代码变更）：真实加密包 F8 面板实机验证
- 在真实 `HeNTeRia Chronicles` 的 `Game.rgss3a`（RGSSAD v3）临时副本上：`RgssCheats --apply --god` 后启动，标题（`Scene_Title` + `V's Animated Title Screen`）无 `Save*.rvdata2` 默认 New Game；`Enter` 进入 New Game，Shady Duck 开场对话期间 F8 因 `$game_message.busy?` 被忽略；推进对话结束后 F8 打开面板（`PANEL_OPENED at batch 4`）。
- OCR 读到全部 12 项中文面板项；状态窗 `金钱：… / 地图：… / GTBox 1.3.0`；`Enter` 加金钱后状态栏 4x `en-US` OCR 读到 `: 10000`；`无敌：开→关`、`穿墙：关→开`；WM_CLOSE exit0；`cheat --remove` 备份还原；原 `HeNTeRia` 目录 292 文件/哈希未变，`_gtbox_verify_r234` 临时副本已删。
- 未确认第二次 F8 重开/列表交互；未做字体像素 A/B；仅单机离线自有游戏验证。
- 证据：`docs/evidence/round234-rgss-archive-panel-2026-12-29.md`。
