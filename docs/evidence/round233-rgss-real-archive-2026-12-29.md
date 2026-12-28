# Round90 证据：真实 RGSSAD v3 加密包上的 RgssCheats / RgssFontFix（1.88.60）

日期：2026-12-29（Asia/Shanghai）
版本：1.88.60（本地构建，未 push/未 Release/未签名）
审计根：`H:\File\DeepSeek\gtbox-audit-20261224\r233-rgss-real-archive`

## 1. 真实样本与规则
- 样本：`E:\Other\Game\F95Zon\RPG\[RPG] HeNTeRia Chronicles Chap.1`（H 库 VX Ace；非「魔女的侵袭」）。
- `Game.rgss3a`：RGSSAD v3，`archive --list` 报告 1250 条目、26,989,119B；`Data\Scripts.rvdata2` 156,582B SHA-256 `0749A1F3B397B72AB34246E8EDC88BDB9EC1B4AF3E1C71AF323F82C92B264B96`。
- 原目录：`Game.ini` SHA-256 `AB241AF5AB0D757A16DD797548D8CB2B03B5F0CE5723F0612531DBA5537C264F`；`Game.rgss3a` SHA-256 `000BEA0A30CAAF59637EA52A6EB078D6DE89CCFCD896F43DBA36ECE7CBE7D8B6`；292 文件。
- 规则：不直接改原目录；在游戏文件夹内创建 `_gtbox_verify_r233\game` 副本，`GTBOX_DATA_DIR`/`APPDATA`/`LOCALAPPDATA` 也放在 `_gtbox_verify_r233` 内（备份只在游戏文件夹内）；结束后删除 `_gtbox_verify_r233` 并核对原目录 292 文件/哈希不变。
- 工具：安装版 H CLI 1.88.59（首轮观察）与审计目录 `archdump`（引用仓库 `GTBox.Core`，只读检查 `RgssArchive` 条目/脚本哈希/段数）。

## 2. 1.88.59 首轮真实加密包实测
### RgssCheats
- `cheat --check` → 未安装；`cheat --apply --god` exit0：`已安装 RGSS 作弊脚本（加密包 v3）：Data\Scripts.gtbox.rvdata2（F8 呼出面板）`。
- 安装后：`Game.rgss3a` 27,150,693B；`Game.ini` `Scripts=Data\Scripts.gtbox.rvdata2`。
- `archdump`：`ENTRIES=1251 VERSION=3`；`Data\Scripts.rvdata2` SHA-256 仍 `0749A1F3…`；`Data\Scripts.gtbox.rvdata2` 161,544B SHA-256 `91472D0F…`；`sections=133 GTBoxCheats=1 GTBoxFontFix=0 Main=1`。
- 备份位于 `_gtbox_verify_r233\data\cheats\23812cdef4a87b3a55f723d992ca62d9\Game.rgss3a.bak`（26,989,119B，位于游戏文件夹内测试目录）。
- 第二次安装：exit0 `RGSS 作弊脚本已安装（未重复写入；如需更改选项请先卸载后重装）。`；`Game.rgss3a`/`Game.ini` 哈希不变。
- 启动：PID 38576，窗口 `HeNTeRia Chronicles (update 6 20$+ ver.)`（客户区 544×416）；字体日志 87B：`font_default_name=VL Gothic,Microsoft YaHei,Noto Sans SC,SimHei,SimSun,Segoe UI Emoji`；`WM_CLOSE` exit0。
- 卸载：`加密包已从备份还原；Game.ini 已从备份还原`；`archdump` 回到 `ENTRIES=1250`、`Data\Scripts.gtbox.rvdata2=absent`、原脚本哈希 `0749A1F3…`；`Game.rgss3a`/`Game.ini` 哈希与原件一致；文件列表一致；标记目录无残留。
### RgssFontFix
- `rgssfont --game <copy>`：`Scripts=Data\Scripts.rvdata2；脚本段数=132；加密包=True`，提示可新增 `Scripts.gtboxfont` 条目。
- `--install` exit0：`已安装 RGSS 字体修复（加密包 v3）：Data\Scripts.gtboxfont.rvdata2（原脚本条目未改；需重启游戏）`；`archdump`：`ENTRIES=1251 VERSION=3`、原脚本 SHA-256 不变、`Data\Scripts.gtboxfont.rvdata2` 157,185B SHA-256 `92173074…`、`sections=133 GTBoxFontFix=1 GTBoxCheats=0 Main=1`。
- 启动：PID 46640，窗口同上（544×416）；字体日志同一 fallback 列表；`WM_CLOSE` exit0。
- `--uninstall` exit0：`已从加密包移除 Data\Scripts.gtboxfont.rvdata2；Game.ini Scripts 已还原为 Data\Scripts.rvdata2`；`archdump` `ENTRIES=1250`、`Data\Scripts.gtboxfont.rvdata2=absent`、原脚本哈希不变；`Game.ini` 与原件一致。
- **发现**：`Game.rgss3a` 哈希与原件不一致、`filesSame=False`——卸载用“移除条目+重建容器”而非原包备份，容器字节/大小变化（条目与内容语义正确）。→ 1.88.60 修复。

## 3. 1.88.60 修复
- `src/GTBox.Core/Engines/RgssFontFix.cs`：
  - `RgssFontMarker` 新增 `ArchiveBackupPath`。
  - `InstallArchive`：首次安装把原 `Game.rgss3a` 复制到标记目录 `Game.rgss3a.bak`（`Directory.CreateDirectory(MarkerDir(g))` 后；失败回滚时若本次新建备份则删除）。
  - `Uninstall`：若 `ArchiveBackupPath` 存在且归档存在，优先 `File.ReadAllBytes(backup)` 写回 `ArchivePath`（`加密包已从备份还原`）；仅当无备份/旧标记时走原“移除条目并重建容器”兜底。
- `src/GTBox.App/SelfTest.RgssFontFix.cs`：
  - 记录 `archiveOrig = File.ReadAllBytes(archivePath)`；安装后检查 `AppPaths.DataDir\fonts\rgss\<id>\Game.rgss3a.bak` 存在且字节等于原包。
  - 新增断言“G7 RGSS字体修复：加密包卸载从备份逐字节还原（容器字节一致）”：`ok4 && backupSaved && !File.Exists(archBackup) && msg4.Contains("加密包已从备份还原") && File.ReadAllBytes(archivePath).AsSequenceEqual(archiveOrig)`。
- Debug selftest：**1769/1769 PASS**（`r233-rgss-real-archive\selftest-debug\logs\selftest-20261229-022445.log`）。

## 4. 1.88.60 H 门禁与真实加密包复验
- 从干净 HEAD d8350e34 重建 publish+setup 成功；H 安装 `1.88.60+d8350e34b436e08d7764f8e8afc2f1a0b518dd39`（GTBox/CLI 一致）；H release selftest **1768/1768 PASS**（`r233-rgss-real-archive\\h-selftest\\logs\\selftest-20261229-023325.log`，含新断言“加密包卸载从备份逐字节还原（容器字节一致）”）。
- 安装版 H CLI 1.88.60 重跑 `r233_archive_test.py`（隔离 `_gtbox_verify_r233` 副本；摘要 `r233-rgss-real-archive\\summary.txt`）：
  - RgssCheats：启动 PID 44688、窗口 `HeNTeRia Chronicles (update 6 20$+ ver.)`（544×416）、日志 `font_default_name=VL Gothic,Microsoft YaHei,Noto Sans SC,SimHei,SimSun,Segoe UI Emoji`、exit0；卸载 `加密包已从备份还原；Game.ini 已从备份还原`；`CHEAT AFTER REMOVE state arcSameAsOrig True iniSameAsOrig True filesSame True markerDirs []`；`archdump` 1250 条目、原脚本哈希不变、新增条目不存在。
  - RgssFontFix：安装后 `Game.rgss3a` 27,146,338B；`archdump` 1251 条目、原脚本 SHA-256 `0749A1F3…` 不变、`Data\\Scripts.gtboxfont.rvdata2` 157,185B SHA-256 `92173074…`、`sections=133 GTBoxFontFix=1 GTBoxCheats=0 Main=1`；启动 PID 43332、窗口同上、同一 fallback 日志、exit0；卸载输出 **`加密包已从备份还原；Game.ini Scripts 已还原为 Data\\Scripts.rvdata2`**；`archdump` 1250 条目、`Scripts.gtboxfont.rvdata2=absent`、原脚本哈希不变；**`FONT AFTER UNINSTALL state arcSameAsOrig True iniSameAsOrig True filesSame True`**（1.88.59 时的容器字节不一致已修复）。
  - `CLEANUP verifyExists False origIniSame True origArcSame True origFilesSame True origFiles 292`：`_gtbox_verify_r233` 副本与测试数据/备份已删除；原 `HeNTeRia` 目录 292 文件、`Game.ini` `AB241AF5…`、`Game.rgss3a` `000BEA0A…` 未变。
- 本地镜像/dist 同步 1.88.60；GitHub 保持 `6a68b715`（新提交未 push）；未 Release/签名。

## 5. 边界
- `HeNTeRia` 启动到标题窗口并写字体日志；未自动化进入地图/F8 面板。
- 生产环境 `RgssFontFix` 归档备份位于 GTBox data（`fonts\rgss\<id>`），与 `RgssCheats` 既有备份位置一致；本次测试数据目录在游戏文件夹内临时副本内，已随副本删除。
- 未做字体像素/OCR 缺字 A/B；未验证 HeNTeRia 的 F8 面板（仅启动）；未验证其他真实加密包游戏。
