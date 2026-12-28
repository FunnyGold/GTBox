# G7 RGSS 字体修复真实运行时验证（2026-12-28，Round86）

- 起点：H 1.88.56+0776095859d80c72e38dc9f6d16f77a718a20dec；HEAD 6a68b715（已 push 到 GitHub 一次）；本轮无产品代码变更，仅真实运行时验证与文档。
- 目标：确认 `GTBoxFontFix` 在真实 RGSS 游戏（VX Ace `sayoko`）中执行，`Font.default_name` 实际追加 fallback；并验证安装/卸载可恢复原状。

## 1. 基线对照
- 不安装字体修复，Python `Popen([sayoko\Game.exe])`；窗口 `Sayoko ~ The Summer we Wished Upon the Stars ~`（550×445）出现，进程运行正常；随后按精确 PID 终止。
- 结论：环境可启动该游戏；上一轮 PowerShell `Start-Process` 挂起属于启动脚本/方式问题，而非游戏或 `GTBoxFontFix`。

## 2. 安装→启动→日志→关闭→卸载
- 使用安装版 H CLI `H:\Game\Other\GTBox\gtbox-cli.exe`（1.88.56）与隔离 `GTBOX_DATA_DIR=r228-rgss-real-runtime\sayoko-data`；游戏 APPDATA/LOCALAPPDATA 隔离到 audit。
- 安装：exit0；`Game.ini → Scripts=Data\Scripts.gtboxfont.rvdata2`；新脚本存在；原 `Scripts.rvdata2` 哈希不变。
- Python `Popen` 启动：PID 39876；窗口标题 `Sayoko ~ The Summer we Wished Upon the Stars ~`；运行 ≥4s 后读取日志：
  - `rgss-font-fix-5a40c9f25950cfa0fbe0c312696b343d.log`（87B）
  - 内容：`font_default_name=VL Gothic,Microsoft YaHei,Noto Sans SC,SimHei,SimSun,Segoe UI Emoji`
  - 证明 Ruby 脚本在真实 RGSS 运行时执行，且 `Font.default_name` 从原 `VL Gothic` 追加了 CJK/Emoji fallback。
- 关闭：Python 中 `PostMessage` 符号名错误（应为 `PostMessageW`）抛异常；`finally` 中按精确 PID kill 游戏，随后卸载；未遗留进程。
- 卸载：exit0；`Game.ini Scripts 已还原为 Data\Scripts.rvdata2；已删除 Scripts.gtboxfont.rvdata2`。
- 恢复核对：`iniSame=True`（SHA-256 `952EAADB7CC3BB787DD42C941F91A7AFE8E30D91419DFA7D04B95DCE7817FA3C`）、`scriptsSame=True`（`4DD08CC02BAD4893F348D35729B5D2B90823CF5D73C2ADB60FDEF51C1798741C`）、`outExists=False`、文件数 4086、`fileListSame=True`（含 mtime/大小/路径）；`sayoko Game procs=none`、`all GTBox/Game procs=none`；隔离 APPDATA 0 文件。

## 3. 结论与边界
- 已验证真实 RGSS 运行时 `Font.default_name` 追加 fallback；**未做字体像素/OCR 缺字对比**（`sayoko` 原字体 VL Gothic 已支持日文文本，fallback 只是追加；未证明某处原本 ▯ 被修复）。
- 未验证 `RgssCheats` + fallback 的真实运行；未验证加密包真实游戏；真实游戏已恢复原状（`Game.ini`/原 `Scripts.rvdata2`/文件列表均一致）。
- 未新增/修改产品代码，未 bump；H 仍 1.88.56+07760958；本轮文档提交未 push（GitHub main 仍 6a68b715）。
