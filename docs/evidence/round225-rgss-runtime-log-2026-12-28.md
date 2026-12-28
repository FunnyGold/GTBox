# G7 RGSS 字体修复诊断日志（2026-12-28，Round84）

- 起点：H 安装 1.88.54+a6b08ebeb68feb7c016460cb996531dd1e33d2fe（commit a6b08ebe）；本轮产品推进到 1.88.55（本地，未 push/未 Release/未签名）。
- 目标：为 RGSS `GTBoxFontFix` 增加可选的运行时诊断日志，记录实际 `Font.default_name`，尝试在真实 `sayoko` 上安装→启动→读日志→卸载验证。

## 1. 代码改动
- `src/GTBox.Core/Engines/RgssFontFix.cs`
  - 新增 `DiagnosticLogPath(GameEntry)` = `AppPaths.DataDir\logs\rgss-font-fix-<gameId>.log`。
  - `BuildRubyScript(string? diagnosticLogPath = null)`：在设置 `Font.default_name` 后，若提供日志路径，追加 Ruby 代码读取当前 `Font.default_name`（数组 `join(",")`）并以 `font_default_name=...` 追加到日志；单独 `begin/rescue Exception` 包裹，失败不影响字体设置/游戏。
  - `InstallLoose`/`InstallArchive` 传 `DiagnosticLogPath(g)`。
- `SelfTest.RgssFontFix.cs`：Ruby 检查加入诊断日志路径/`font_default_name=`（`BuildRubyScript("C:/tmp/gtbox-rgss.log")`，734 字符）。

## 2. 验证
- Debug build exit0；Debug selftest **1762/1762 PASS**（`r225-rgss-runtime-log\selftest-debug\logs\selftest-20261228-223134.log`）；RGSS 6 条断言 PASS（Ruby 含诊断日志）。
- 真实 `sayoko` 安装/启动尝试/恢复：
  - `rgssfont --game sayoko --install` exit0（脚本含诊断日志路径）。
  - 启动 `Game.exe` 的命令在 `Start-Process` 阶段挂起 >180s 被移入后台；随后终止后台任务；未发现 sayoko `Game` 进程，`sayoko-data\logs` 只有 `gtbox-20261228.log`，**无 `rgss-font-fix-*.log`**。启动失败/挂起原因未定位（未继续冒险重试真实游戏）。
  - 手动 `rgssfont --game sayoko --uninstall` exit0：`Game.ini` SHA-256 `952EAADB7CC3BB787DD42C941F91A7AFE8E30D91419DFA7D04B95DCE7817FA3C`（与原始一致）；`Scripts.rvdata2` `4DD08CC02BAD4893F348D35729B5D2B90823CF5D73C2ADB60FDEF51C1798741C`；`Scripts.gtboxfont.rvdata2` 不存在；Data 仅 `Scripts.rvdata2`；文件数 4086；无 sayoko/GTBox 进程；隔离 APPDATA 0 文件。
- 从干净 HEAD 76347cd5 重建 publish+setup 成功；H 安装 `1.88.55+76347cd50b3a898c33ae1af6ce762cde3b0b88c5`（GTBox/CLI 一致）；H release selftest **1761/1761 PASS**（`r225-rgss-runtime-log\h-selftest\logs\selftest-20261228-225652.log`，Ruby 诊断日志断言 734 字符）。
- 安装版 H CLI 只读复核 `sayoko`：`Scripts=Data\Scripts.rvdata2；脚本段数=182；加密包=False；当前：未安装 RGSS 字体修复`；`iniSame=True scriptsSame=True dataListingSame=True files=4086`；exit0；无残留进程。
- 本地镜像/dist 同步 1.88.55；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。

## 3. 最终门禁（待补记）
- H 1.88.55 安装 / release selftest / 镜像同步 待收尾。

## 4. 边界与后续
- 真实 `sayoko` 启动未完成，诊断日志未产生，**未验证 RGSS 运行时 `Font.default_name` 生效/字体像素**；后续需查清真实启动挂起原因（可能是环境/启动方式/游戏保护，未确定）再验收。
- 诊断日志路径在安装时嵌入脚本；若之后 GTBox 数据目录变化，日志写入失败被吞（游戏不受影响）。
- 其余边界同 1.88.52–1.88.54：加密包仅合成 v3 自测；与 `RgssCheats` 互斥；系统字体依赖；仅单机离线；未测魔女；真实 `sayoko` 已恢复原状；未 push/Release/签名。
