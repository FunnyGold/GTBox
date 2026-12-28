# GTBox 1.88.53 更新说明（Round81；本地构建，未 push/未 Release）

## G7：RGSS 字体修复支持加密脚本包
- `RgssFontFix`：
  - 不再拒绝 `Game.rgssad/rgss2a/rgss3a`：打开加密包找到 `Data/Scripts.*` 原条目，解析并插入 `GTBoxFontFix`（Main 前），生成 `Data/Scripts.gtboxfont.*` 新条目加入包内；原条目字节不变；`Game.ini` 的 `Scripts=` 指向新条目。
  - 写入前校验：新条目可解压且 `GTBoxFontFix` 存在、原条目字节未变；任一步失败回滚加密包/标记并保持 `Game.ini` 不变。
  - 卸载：从加密包移除新增条目（重新 Build）、还原 `Game.ini Scripts=` 到之前值、删除标记；原条目保留。若包处理失败保留标记供重试。
  - 仍遇已安装 `RgssCheats` 拒绝；`Status` 支持读取加密包内有效脚本段数/已安装状态；松散脚本路径保持 1.88.52 行为。
- 自测：`SelfTest.RgssFontFix` 的“加密包拒绝”改为 v3 合成包安装/卸载两条断言（新增条目 3 段 `Intro/GTBoxFontFix/Main`、原条目字节不变、Game.ini 指向新条目、卸载后移除新条目且原条目仍一致）。

## 实测
- Debug selftest **1762/1762 PASS**（`r223-rgss-font-archive\selftest-debug\logs\selftest-20261228-212043.log`）：
  - `加密包新增Scripts.gtboxfont条目/原条目字节不变/Game.ini指向新条目 — 已安装 RGSS 字体修复（加密包 v3）…`
  - `加密包卸载移除新增条目/还原Game.ini/原条目不变 — 已从加密包移除 Data\Scripts.gtboxfont.rvdata2；Game.ini Scripts 已还原…`
  - 松散脚本 4 条断言仍通过。
- 从干净 HEAD b5f32d86 重建 publish+setup 成功；H 安装 `1.88.53+b5f32d865183e493aacc9d38f7d5e3ec24babe75`；H release selftest **1761/1761 PASS**（`r223-rgss-font-archive\h-selftest\logs\selftest-20261228-213137.log`）。
- 安装版 H CLI 只读检查真实 sayoko：`Scripts=Data\Scripts.rvdata2；脚本段数=182；加密包=False；当前：未安装 RGSS 字体修复`；检查前后 `Game.ini`/`Scripts.rvdata2` SHA-256 与 `Data\Scripts*` 列表一致（未改真实游戏）。
- 本地镜像/dist 同步 1.88.53；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。
- 边界：加密包仅合成 v3 包自测；未在真实 `Game.rgss*` 游戏上安装/启动/字体像素验收；加密包格式/版本覆盖依赖 `RgssArchive` 支持范围；与 `RgssCheats` 互斥；Ruby `Font.default_name` 只设默认字体；不打包字体（依赖系统字体）；仅单机离线；未测魔女；未改真实游戏/APPDATA；未 push/Release/签名。证据：`docs/evidence/round223-rgss-font-archive-2026-12-28.md`。
