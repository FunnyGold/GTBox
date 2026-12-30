# GTBox 1.88.91 发布说明（Round140，本地，未推送/未 Release/未签名）

日期：2026-12-30
性质：**GUI 日志乱码修复（Round140 真机发现）**：GUI 的 XUnity 安装/一键准备使用 `GTBox.exe --cli xunity …` 子进程并按 UTF-8 读取 stdout；但 `GTBox.exe --cli` 未设置控制台输出编码，重定向时输出系统 ANSI/OEM 代码页（中文 GBK），导致设置页安装日志尾部中文乱码（`�� Ϸ ��…`）。修复：`GTBox.App/Program.cs` 在 `--cli` 分支入口执行 `try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }`，与独立 `gtbox-cli.exe`（本就 UTF-8）保持一致。
产品提交：`e7a88273c4e7d272522b1a0c8fbce2b8bfb07ba7`（1.88.91）；H 安装 `1.88.91+e7a88273c4e7d272522b1a0c8fbce2b8bfb07ba7`。

## 变更（1.88.91）
- `src/GTBox.App/Program.cs`：`--cli` 分支首行设置 `Console.OutputEncoding = new UTF8Encoding(false)`（无 BOM）；不影响 `--selftest`/GUI 正常路径。
- 版本六文件 1.88.91；Debug **1789/1789**、H **1788/1788**。
- 验证：①原始字节对比：修复前 `GTBox.exe --cli xunity --health` stdout 以 `bd a1 ...`（GBK）开头，按 utf-8 解码失败、按 gbk 正常；修复后以 `e5 81 a5 ...`（UTF-8）开头，按 utf-8 解码为 `Unity 健康检查：…` 正常（与 `gtbox-cli.exe` 一致）。②GUI 真机复测（`r284-t4c-gui-prepare`，H 1.88.91）：UIA 抓取 `XUnityInstallLogTail` 文本含 `[gtbox] 开始一键准备：Bastion`、`== ① 安装/配置（事务化，失败自动回滚） ==` 等中文正常（`garbled? False`）；备份 `xunity-20261230-143406-277`、GTBox.txt `b46013f8…`→`753f9453…`、TMP 插件 `9eef8cf8…` + Noto `font-path.txt`。
- 边界：仅修复 `GTBox.exe --cli` 编码；独立 `gtbox-cli.exe` 原本正确未改；其它非 UTF-8 子进程输出（如第三方工具）不在此修复范围。
