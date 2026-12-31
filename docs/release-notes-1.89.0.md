# GTBox 1.89.0 发布说明（Round279，本地，未推送/未 Release/未签名）

日期：2026-12-31
性质：G7/中文缺字（**非注入脚本/配置分支**，不计入注入验收）：把已在 Justan 4.7.0 与 Mobhent 4.7.2 真机探针验证的 Godot 4.7.x 外部 `override.cfg [autoload]` 机制正式接入 `godotscript`；4.6.x/4.7.x 均走 autoload，4.4.x 继续 `--script`，其它版本默认拒绝（`--force` 仍仅按 `--script` 尝试）。

## 变更（1.89.0）
- `src/GTBox.Core/Engines/GodotScriptBridge.cs`：`IsAutoloadSupported` 由仅 4.6.x 扩为 `major==4 && (minor==6 || minor==7)`；同步生成/启动/注释文案（4.6.x/4.7.x）。
- `src/GTBox.Core/CommandLine/GodotScriptCommand.cs`：`--check` 支持状态、拒绝/帮助/启动提示更新为 4.6.x/4.7.x；`--launch` 对 4.7.x 使用既有临时 `override.cfg [autoload]` → 等 marker → 删除 override 流程；非 GTBox override 仍拒绝覆盖。
- `src/GTBox.App/SelfTest.GodotScriptBridge.cs`：版本门断言新增 4.7 支持/autoload 模式与 4.8 拒绝（仍保留 3.5/4.5/未知拒绝、`--force`→script）。
- 版本六文件 1.89.0：三个 csproj（Version/FileVersion）、`publish.ps1`、`dist/setup_pkg/GTBox.iss`、README release notes 链接。

## 验证（源码提交前 Debug）
- Debug 构建 App/Cli 0 错误；Debug 自测（隔离 `GTBOX_DATA_DIR`）：**1799/1799 全部通过**；版本门断言 PASS：`4.4 script / 4.6-4.7 autoload / others refuse unless force`，autoload/override 安全断言 PASS；日志 `gtbox-audit-20261224/r374-t5e-autoload-1.89.0/data-debug/logs/selftest-20261231-083700.log`。
- Debug CLI `godotscript --check`：Justan 4.7.0 与 Mobhent 4.7.2 均 exit0，显示“已实测支持（4.6.x/4.7.x：外部 override.cfg [autoload]…）”，启动方式 4.6.x/4.7.x。
- Debug CLI 真机（Justan 4.7.0 隔离副本；APPDATA/LOCALAPPDATA 重定向；未注入/未改 PCK/EXE）：`--launch --no-overlay --text-map (5条) --fallback-all` → **exit0**，marker 出现、临时 `override.cfg` 自动删除；PID 14604；`gtbox_runtime.log`：`initialize`、`font built fallbacks=2`、`text_map_replaced=7`、`font_fallback_patched=2`、`frames=90 current_scene=TitleScreen`；截图 OCR：`开始游戏 / 读取存档 / 画廊吉(𠮷) / 选项设置 / 退出游戏`；无残留进程。
- 发布构建：源码提交 `c03f0199eaa58449cb28db57c9a04e1ca54af30d`；`publish.ps1 -Version 1.89.0` exit0，`dist\GTBox-1.89.0-win-x64.zip` 112,845,132B SHA-256 `28F147FBDC0E05CFFC61C7E9316C1D7CFEE3C0997260C809489F90DE09BFF1EE`；`build_setup.ps1` exit0，`dist\GTBox-1.89.0-Setup.exe` 100,600,628B SHA-256 `7F4AC2CA34FEB839232277146BCAD110F1D19D8CB9D73A9EBE2A10F3EC58D5B6`。
- H 静默安装 exit0：H `GTBox.exe`/`gtbox-cli.exe` 均 `1.89.0+c03f0199eaa58449cb28db57c9a04e1ca54af30d`，build-info version 1.89.0/sourceCommit `c03f0199…`/sourceTreeClean true；H 自测 **1798/1798 全部通过**（`selftest-h-1798.log`）。
- H 1.89.0 真机（Justan 4.7.0 隔离副本，APPDATA 重定向）：`gtbox-cli godotscript --launch --no-overlay --text-map (5条) --fallback-all` → **exit0**，marker 出现、override 自动删除，PID 17440；`gtbox_runtime.log`：`initialize`/`font built fallbacks=2`/`text_map_replaced=7`/`font_fallback_patched=2`/`frames=90 current_scene=TitleScreen`；OCR `开始游戏/读取存档/画廊吉(𠮷)/选项设置/退出游戏`；无残留。H `--check` Mobhent 4.7.2 exit0（4.6.x/4.7.x 支持）。详见 `docs/evidence/round374-t5e-autoload-1.89.0.md`。

- H 1.89.0 追加（Round280，Mobhent 4.7.2 隔离副本，APPDATA 重定向）：`godotscript --launch --overlay-text "GTBox 1.89.0 Mobhent 4.7.2 中文𠮷😀" --fallback-all` → **exit0**、marker 成功、override 自动删除、PID 26076、标题 `Mobhent`；runtime `initialize`/`font built fallbacks=2`/`overlay_added text_len=31`/`font_fallback_patched=12`/`frames=90 current_scene=Phone`；OCR 读到叠加层 `GTBox1.89.0Mobhent4.7.2中文吉@`（空格/𠮷/emoji 为 OCR 变体）与既有 18+ 门槛文本；无残留。已有非 GTBox `override.cfg` 哨兵测试：CLI **exit1** 拒绝覆盖、哨兵 SHA-256 不变、提示“游戏目录已有非 GTBox 的 override.cfg，为避免覆盖未写入”。详见 `docs/evidence/round375-t5e-mobhent-launch-1.89.0-2026-12-31.md`。

- H 1.89.0 追加（Round282，Mobhent 4.7.2 text-map）：`--dump-labels` 抓到 28 个精确 key（含 `I am 18 or older — continue`、`Exit` 与三段 18+ 声明）；`--launch --no-overlay --text-map(5条) --fallback-all` → **exit0**、PID 28000、override 自动删除；runtime `labels_dumped=28` / `text_map_replaced=5` / `font_fallback_patched=12` / `frames=90 current_scene=Phone`；OCR 读到完整中文声明、“我已年满18周岁—继续”“退出游戏”（`𠮷`/emoji 被 OCR 识别为“吉/巴”变体）。详见 `docs/evidence/round377-t5e-mobhent-textmap-1.89.0-2026-12-31.md`。

## 边界
- 属脚本/配置分支（`override.cfg [autoload]` + 外部 GDScript），**不是原生注入/字体 hook**，不计入注入验收；4.7.0/4.7.2 的产品 `--launch` 真机均已通过（Justan 4.7.0 `--text-map --fallback-all`；Mobhent 4.7.2 `--overlay-text --fallback-all`，见 Round280 证据）；未测试所有 4.7.x 补丁版本（只支持 4.x minor 7，未知补丁不保证）。
- 字体 fallback 仍依赖系统中文字体（msyh/SimHei/Noto CJK 等）+ seguiemj/simsunb，不打包 Windows 商业字体；A2 严格 A/B 仅证明追加 fallback 修复缺字，增补平面/emoji 最终像素未裁剪人工确认。
- 本地构建/安装/验证；1.89.0/1.89.1 已随 Round285 推送至 GitHub main（`5413afb999ea98efbb84782438ae9724307b65fa`）；未 Release、未 tag、未签名。
