# G7 RGSS 字体修复支持加密包（2026-12-28，Round81）

- 起点：H 安装 1.88.52+06ff2ed2be73065ec7633a7231cd103544189820（commit 06ff2ed2）；本轮产品推进到 1.88.53（本地，未 push/未 Release/未签名）。
- 目标：上一轮 `RgssFontFix` 对 `Game.rgss*` 直接拒绝；本轮支持在加密包内新增字体脚本条目，保持原脚本条目字节不变，并支持卸载还原。

## 1. 代码改动
- `src/GTBox.Core/Engines/RgssFontFix.cs`
  - Marker 增加 `ArchivePath/ArchiveEntry`；`IsInstalled` 对加密包校验标记+包内新增条目+Game.ini 指向；`Status` 读取加密包有效脚本段数/安装状态/提示。
  - `Install`：有 `Game.rgss*` 时走 `InstallArchive`：`RgssArchive.Read` → 找 `Data/Scripts.*` 原条目 → 插入 `GTBoxFontFix` → 校验新脚本段数+1 → 新条目 `Data/Scripts.gtboxfont.*` 加入包并 Build → 重新读取验证新条目存在且原条目字节完全一致 → 写标记/加密包/Game.ini；失败以原包字节回滚并删标记；不再直接拒绝。
  - `Uninstall`：有 `ArchiveEntry` 时读包、移除新增条目、Build 写回；还原 `Game.ini Scripts=`；删标记；失败保留标记重试。
  - 松散脚本安装/卸载逻辑保持；`RgssCheats` 互斥保持。
- `src/GTBox.App/SelfTest.RgssFontFix.cs`：合成 v3 包（`Data\Scripts.rvdata2` + `Data\Actors.rvdata2`）安装/卸载断言（原条目字节不变、新条目 3 段/GTBoxFontFix、Game.ini 指向新条目、卸载后移除新条目/还原 ini）。

## 2. 验证
- Debug build exit0；Debug selftest **1762/1762 PASS**（`r223-rgss-font-archive\selftest-debug\logs\selftest-20261228-212043.log`）。
- 6 条 RGSS 字体修复断言全部 PASS：松散 4 条 + 加密包安装/卸载 2 条；加密包安装输出 `已安装 RGSS 字体修复（加密包 v3）：Data\Scripts.gtboxfont.rvdata2（原脚本条目未改；需重启游戏）`；卸载输出 `已从加密包移除 Data\Scripts.gtboxfont.rvdata2；Game.ini Scripts 已还原为 Data\Scripts.rvdata2`。
- H 安装/selftest/安装版 CLI 只读检查/镜像同步待补记。

## 3. 最终门禁（待补记）
- H 1.88.53 安装 / release selftest / 安装版 CLI 只读检查 / 镜像同步 待收尾。

## 4. 边界与后续
- 仅合成 v3 加密包自测；未在真实 `Game.rgss*` 游戏上安装/启动/字体像素验收；`RgssArchive` 对不同版本/加密格式支持范围仍有限。
- 与 `RgssCheats` 互斥（都改 Scripts 指向）；Ruby `Font.default_name` 只设默认字体；游戏显式窗口字体/位图字不受控；需重启；不打包字体。
- 仅单机离线；未测魔女；未改真实游戏/APPDATA；未 push/Release/签名。
