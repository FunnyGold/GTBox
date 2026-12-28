# GTBox 1.88.55 更新说明（Round84；本地构建，未 push/未 Release）

## G7：RGSS 字体修复诊断日志
- `RgssFontFix`：
  - 新增 `DiagnosticLogPath(g)` → `data\logs\rgss-font-fix-<gameId>.log`。
  - `BuildRubyScript(diagnosticLogPath = null)`：安装时传入日志路径；`GTBoxFontFix` 设置 `Font.default_name` 后把实际字体列表追加一行 `font_default_name=...` 到该日志；日志写入包在独立 `begin/rescue Exception` 中，失败不影响游戏。
  - `InstallLoose`/`InstallArchive` 使用带日志路径的脚本（脚本内嵌安装时的绝对 data 路径；若 data 目录之后变化，日志写入失败被吞）。
  - 松散脚本/加密包安装、卸载、字节级 `Game.ini` 还原逻辑不变。
- `SelfTest.RgssFontFix`：Ruby 断言更新为含 `File.open("C:/tmp/gtbox-rgss.log", "a")` / `font_default_name=`（734 字符）。

## 实测
- Debug selftest **1762/1762 PASS**（`r225-rgss-runtime-log\selftest-debug\logs\selftest-20261228-223134.log`）；RGSS 6 条断言全部 PASS。
- 真实 `sayoko` 尝试：
  - 安装成功（`Scripts=Data\Scripts.gtboxfont.rvdata2`，新脚本存在，原 `Scripts.rvdata2` 不变）。
  - 启动 `Game.exe` 的命令在 `Start-Process` 阶段挂起 >180s（后台任务随后终止）；未发现 sayoko 游戏进程、未产生 `rgss-font-fix-*.log`；**未能验证 RGSS 运行时字体/诊断日志**。
  - 手动 `--uninstall` 成功：`Game.ini` SHA-256 回到 `952EAADB7CC3BB787DD42C941F91A7AFE8E30D91419DFA7D04B95DCE7817FA3C`；`Scripts.rvdata2` 仍 `4DD08CC0…`；`Scripts.gtboxfont.rvdata2` 删除；Data 仅 `Scripts.rvdata2`；文件数 4086；无 sayoko 进程；隔离 APPDATA 无文件。
- 从干净 HEAD 76347cd5 重建 publish+setup 成功；H 安装 `1.88.55+76347cd50b3a898c33ae1af6ce762cde3b0b88c5`；H release selftest **1761/1761 PASS**（`r225-rgss-runtime-log\h-selftest\logs\selftest-20261228-225652.log`）。
- 安装版 H CLI 只读复核 sayoko：未安装/182 段/散装；前后哈希/列表一致、4086 文件；exit0。
- 本地镜像/dist 同步 1.88.55；GitHub 保持 45d74f8f（新提交未 push）；未 Release/签名。
- 边界：诊断日志只在游戏实际运行并执行到 `GTBoxFontFix` 时产生；真实 sayoko 启动未完成，不宣称字体/日志运行时生效。其余边界同 1.88.52–1.88.54（散装/加密包合成自测、与 RgssCheats 互斥、Ruby 默认字体仅影响未显式覆盖的窗口、系统字体依赖、未做像素/OCR）。仅单机离线；未测魔女；真实 `sayoko` 已恢复原状；未 push/Release/签名。证据：`docs/evidence/round225-rgss-runtime-log-2026-12-28.md`。
