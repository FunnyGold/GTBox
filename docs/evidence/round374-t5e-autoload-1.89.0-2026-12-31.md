# Round279 证据：GTBox 1.89.0——godotscript 正式支持 Godot 4.7.x 外部 autoload（Debug/H 构建安装、自测与真机回归）

日期：2026-12-31 08:5x；轮次：Round279；产品 **1.89.0**（源码提交 `c03f0199eaa58449cb28db57c9a04e1ca54af30d`）；H 安装 `1.89.0+c03f0199eaa58449cb28db57c9a04e1ca54af30d`；本质为 G7/中文缺字的**非注入脚本/配置分支**（不计入注入验收）。

## 1. 产品改动（1.89.0）
- `src/GTBox.Core/Engines/GodotScriptBridge.cs`：`IsAutoloadSupported` 扩为 `major==4 && (minor==6 || minor==7)`；注释/生成/启动消息更新为 4.6.x/4.7.x。4.4.x 仍 `--script`；未知版本默认拒绝，`--force` 仍仅 `--script` 尝试。
- `src/GTBox.Core/CommandLine/GodotScriptCommand.cs`：`--check` 支持状态/启动方式、拒绝提示、`--main-scene` 提示、`--launch`/帮助更新为 4.6.x/4.7.x；保留临时 override 写入、marker 后删除、已有非 GTBox override 拒绝覆盖、失败清理等既有逻辑。
- `src/GTBox.App/SelfTest.GodotScriptBridge.cs`：版本门断言新增 `IsSupportedVersion(4,7)`、`ShouldRefuseVersion(4,7,false)==false`、`GetLaunchMode(4,7,false)=="autoload"`、4.8 不支持/拒绝，保留 3.5/4.5/未知与 `--force` 断言；测试文案更新 4.6/4.7。
- 版本六文件 1.89.0：三个 csproj、`publish.ps1`、`dist/setup_pkg/GTBox.iss`、README release notes 链接；新增 `docs/release-notes-1.89.0.md`。

## 2. 源码提交前 Debug 验证（提交 `c03f0199` 前工作树）
- Debug 构建 App/Cli 均 0 错误。
- Debug 自测（隔离 `GTBOX_DATA_DIR`）：**1799/1799 全部通过**；`selftest-debug-1799.log`；版本门断言 PASS `4.4 script / 4.6-4.7 autoload / others refuse unless force`；autoload/override 安全断言 PASS。
- Debug CLI `godotscript --check`：Justan 4.7.0 exit0、Mobhent 4.7.2 exit0；均显示“已实测支持（4.6.x/4.7.x：外部 override.cfg [autoload] 指向脚本绝对路径；4.6.3 验证，4.7.0/4.7.2 autoload 探针验证）”；见 `check-justan.txt`/`check-mobhent.txt`。
- Debug CLI 真机（Justan 4.7.0 隔离副本；APPDATA/LOCALAPPDATA 重定向；未注入/未改 PCK/EXE）：`godotscript --game work\game\JustanNPC_0.2.exe --launch --no-overlay --text-map text-map.json --fallback-all` → **exit0**；输出 PID=14604，marker 已出现、临时 override.cfg 已删除；runtime 日志 `initialize`/`font built fallbacks=2`/`text_map_replaced=7`/`font_fallback_patched=2`/`frames=90 current_scene=TitleScreen`；截图 OCR `开始游戏/读取存档/画廊吉(𠮷)/选项设置/退出游戏`；清理后无 Justan 残留。见 `launch-justan.cli.txt`、`launch-justan.runtime.log`、`justan-4.7-album.*`。

## 3. 发布/安装/门禁
- `publish.ps1 -Version 1.89.0`（干净 HEAD `c03f0199`）→ **exit0**；`dist\GTBox-1.89.0-win-x64`（78MB 级目录；GTBox.exe/gtbox-cli.exe ProductVersion 均 `1.89.0+c03f0199…`）；zip `dist\GTBox-1.89.0-win-x64.zip` **112,845,132B** SHA-256 `28F147FBDC0E05CFFC61C7E9316C1D7CFEE3C0997260C809489F90DE09BFF1EE`。
- `dist\setup_pkg\build_setup.ps1` → **exit0**；`dist\GTBox-1.89.0-Setup.exe` **100,600,628B** SHA-256 `7F4AC2CA34FEB839232277146BCAD110F1D19D8CB9D73A9EBE2A10F3EC58D5B6`。
- H 静默安装（`/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS /FORCECLOSEAPPLICATIONS /DIR=H:\Game\Other\GTBox`）exit0；H `GTBox.exe`/`gtbox-cli.exe` 均 `1.89.0+c03f0199eaa58449cb28db57c9a04e1ca54af30d`；build-info version 1.89.0/sourceCommit `c03f0199…`/sourceTreeClean true；G1/own-locale DLL 存在。
- H 自测（隔离 `GTBOX_DATA_DIR`）：**1798/1798 全部通过**；`selftest-h-1798.log`；版本门断言 PASS。
- H 1.89.0 真机（Justan 4.7.0 隔离副本；APPDATA/LOCALAPPDATA 重定向）：`gtbox-cli godotscript --launch --no-overlay --text-map text-map.json --fallback-all` → **exit0**，marker 已出现、override 自动删除，PID=17440；runtime 日志计数同 Debug（fallbacks2/text_map_replaced7/font_fallback_patched2/frames90/TitleScreen）；OCR `Just an NPC / 开始游戏 / 读取存档 / 画廊吉 / 选项设置 / 退出游戏 / yer: 0.2`；无残留。见 `launch-justan-h.*`、`justan-h-1.89.0.*`。
- H `godotscript --check` Mobhent 4.7.2 → **exit0**（4.6.x/4.7.x 支持状态）；未做 H 的 Mobhent `--launch` 真机（仅 Round277 探针 + CLI check）。

## 4. E 镜像 dist 与数据保护
- E dist 同步 `GTBox-1.89.0-win-x64`、zip、Setup；按 5 版策略移除 E 最旧 `1.88.95` 目录/zip/Setup；E dist 现为 **1.88.96–1.89.0**（5 版）；Setup/zip SHA-256 G/E 一致。
- 真机使用隔离 Justan 副本（exe 109,387,776B SHA `5AD34BCF…0D723` + pck 89,233,092B SHA `37247EB0…9C1C3`）；APPDATA/LOCALAPPDATA 重定向；真实 `%APPDATA%\Godot` 未触碰（最新写入仍 2026/12/30 17:55）；未注入/未改原样本；清理 work/重定向数据后无残留进程；原样本哈希未变。
- 未 push、未 Release、未 tag、未签名；下一推送节点 Round285。

## 5. 边界
- 属非注入脚本/配置分支，不计入注入验收；不提供原生字体 hook；A2 字体 fallback 仍依赖系统字体（msyh/SimHei/Noto CJK + seguiemj/simsunb），不打包 Windows 商业字体；增补平面/emoji 最终像素形象待人工确认。
- 4.7.x 按 minor 7 支持；未逐一测试所有 4.7 补丁/构建；4.7.2 产品 `--launch` 真机未做（只做 autoload 探针+check），4.7.0 真机通过；未知版本仍 fail-closed（--force 仅 script 尝试）。
