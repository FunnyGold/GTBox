# Round87 证据：RGSS 作弊脚本内置 fallback 诊断日志 + 真实 `sayoko` 运行时验证（1.88.57）

日期：2026-12-29（Asia/Shanghai）
版本：1.88.57（本地构建，未 push/未 Release/未签名）
审计根：`H:\File\DeepSeek\gtbox-audit-20261224\r230-rgss-cheat-runtime`

## 1. 代码变更
- `src/GTBox.Core/Engines/RgssCheats.cs`
  - `BuildRubyScript` 中：`built = RgssFontFix.BuildRubyScript(g is not null ? RgssFontFix.DiagnosticLogPath(g) : null) + "\n" + built;`
  - 原先内嵌 fallback 不带日志路径；现在传入 `GameEntry` 时，真实运行会写 `data\logs\rgss-font-fix-<gameId>.log`。写日志失败被内层 `rescue Exception` 吞掉，不影响游戏。
- `src/GTBox.App/SelfTest.RgssFontFix.cs`
  - 新增断言“G7/G3 RGSS作弊脚本内置字体fallback附带诊断日志路径”：检查作弊脚本含 `File.open("<DiagnosticLogPath>")`、`font_default_name=` 与 `GTBoxCheats`。

## 2. Debug 构建与 selftest
- 构建：`dotnet build src\GTBox.Cli\GTBox.Cli.csproj -c Debug` exit 0；`dotnet build src\GTBox.App\GTBox.App.csproj -c Debug` exit 0。
- selftest：**1765/1765 PASS**（exit 0），日志 `r230-rgss-cheat-runtime\selftest-debug\logs\selftest-20261228-235933.log`。
- 相关通过断言：
  - `G7/G3 RGSS作弊脚本内置Font.default_name fallback；RgssFontFix识别无需单独安装`
  - `G7/G3 RGSS作弊脚本内置字体fallback附带诊断日志路径` — `H:/File/DeepSeek/gtbox-audit-20261224/r230-rgss-cheat-runtime/selftest-debug/logs/rgss-font-fix-test-rgssfont.log`
  - 原有 RGSS 字体修复/加密包断言继续通过。

## 3. 真实 VX Ace `sayoko` 运行时验证（Debug CLI）
- CLI：`H:\File\DeepSeek\GTBox\src\GTBox.Cli\bin\Debug\net10.0\gtbox-cli.exe`
- 游戏：`E:\Other\Game\F95Zon\玩一半\sayoko`
- 隔离：`GTBOX_DATA_DIR=r230-rgss-cheat-runtime\sayoko-data`、`APPDATA=...\sayoko-appdata`、`LOCALAPPDATA=...\sayoko-localappdata`
- 安装前：
  - `Game.ini` SHA-256 `952EAADB7CC3BB787DD42C941F91A7AFE8E30D91419DFA7D04B95DCE7817FA3C`
  - `Data\Scripts.rvdata2` SHA-256 `4DD08CC02BAD4893F348D35729B5D2B90823CF5D73C2ADB60FDEF51C1798741C`
  - 4086 文件；`Data\Scripts.gtbox.rvdata2` 不存在。
- `cheat --game <sayoko> --apply --god`：exit 0，`已安装 RGSS 作弊脚本：GTBoxCheats（F8 呼出面板）`。
- `cheat --game <sayoko> --check`：exit 0，`当前：已安装 RGSS 作弊脚本（F8 面板）`。
- 安装后：`Game.ini` 含 `Scripts=Data\Scripts.gtbox.rvdata2`；`Scripts.gtbox.rvdata2` 存在（255,895B）；原 `Scripts.rvdata2` SHA-256 不变。`Scripts.gtbox.rvdata2` 是压缩 RVData2，原始字节不出现明文 `Font.default_name`；内置性由 selftest 解压断言与真实运行时日志证明。
- 启动：Python `subprocess.Popen([Game.exe])`，PID 3124；20s 内探测到可见窗口 `Sayoko ~ The Summer we Wished Upon the Stars ~`（550×445）。**本次未安装任何独立 `RgssFontFix`**，只安装了 `RgssCheats`。
- 诊断日志（87B，位于隔离 data 目录）：`rgss-font-fix-5a40c9f25950cfa0fbe0c312696b343d.log`
  ```
  font_default_name=VL Gothic,Microsoft YaHei,Noto Sans SC,SimHei,SimSun,Segoe UI Emoji
  ```
  → 证明作弊脚本内置 fallback 在真实 RGSS 运行时执行，并把 CJK/Emoji fallback 追加到实际默认字体（`VL Gothic` 保留在前）。
- 关闭：`ctypes.windll.user32.PostMessageW(hwnd, 0x0010, 0, 0)` 发送 WM_CLOSE，游戏 **exit 0**（无需强杀）。
- 卸载：`cheat --game <sayoko> --remove`：exit 0，`Game.ini 已从备份还原`。
- 卸载后：
  - `Game.ini` SHA-256 == 安装前（`952EAADB…`）
  - `Scripts.rvdata2` SHA-256 == 安装前（`4DD08CC0…`）
  - `Scripts.gtbox.rvdata2` 不存在；`Data` 仅 `Scripts.rvdata2`
  - 文件数 4086；文件列表（相对路径|大小）一致
  - 隔离 `sayoko-data\cheats` 下无 `<gameId>` 标记残留（备份/标记随卸载删除）
  - 隔离 APPDATA 0 文件；无 sayoko/GTBox 进程
  - `Game.ini` 仅 mtime 变化（备份还原保留原内容字节）

## 4. 说明/边界
- 上一轮 `RgssFontFix` 真实运行时验证用的是独立字体修复；本次验证的是**作弊脚本内置 fallback** 的运行时路径，且是首次在真实游戏上读取 `/tmp` 诊断日志证明内置 fallback 执行。
- `RgssCheats` 的备份/标记位于 GTBox 数据目录（`cheats\<gameId>`），不在游戏目录；卸载成功后删除。本次在隔离 `GTBOX_DATA_DIR` 中验证，无游戏目录备份文件。
- 未做字体像素/OCR 对比；未验证 F8 面板交互；未验证真实加密包；系统字体依赖；不打包字体；仅单机离线自有游戏。
- 从干净 HEAD e2dd6185 重建 publish+setup 成功；H 安装 `1.88.57+e2dd6185af76d7f0d77b31cf3e77b04ffdddc611`（GTBox/CLI 一致）；H release selftest **1764/1764 PASS**（`r230-rgss-cheat-runtime\\h-selftest\\logs\\selftest-20261229-001335.log`，含新增“作弊脚本内置fallback附带诊断日志路径”断言）。
- 安装版 H CLI 真实 `sayoko` 复验：`cheat --apply --god` exit0（`Scripts=Data\\Scripts.gtbox.rvdata2`，`Scripts.gtbox.rvdata2` 255,897B，原 `Scripts.rvdata2` 哈希不变）→ Popen PID 41084、窗口 `Sayoko ~ The Summer we Wished Upon the Stars ~`（550×445）→ 未单独安装字体修复时日志87B（`h-sayoko-data\\logs\\rgss-font-fix-5a40c9f25950cfa0fbe0c312696b343d.log`）：`font_default_name=VL Gothic,Microsoft YaHei,Noto Sans SC,SimHei,SimSun,Segoe UI Emoji` → `PostMessageW WM_CLOSE` exit0 → `cheat --remove` exit0（`Game.ini 已从备份还原`）→ `iniSame=True scriptsSame=True outExists=False files=4086 fileListSame=True`、隔离 `cheats` 无 `<gameId>` 子目录残留、隔离 APPDATA 0 文件。
- 本地镜像/dist 同步 1.88.57；GitHub 保持 `6a68b715`（新提交未 push）；未 Release/签名。
