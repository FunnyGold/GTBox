# Round280 证据：H 1.89.0 Mobhent 4.7.2 产品 launch 真机 + 已有 override 哨兵拒绝（非注入脚本分支）

日期：2026-12-31 09:0x；轮次：Round280；产品/H：**1.89.0**（源码 `c03f0199eaa58449cb28db57c9a04e1ca54af30d`）；G7 非注入脚本/配置分支（不计入注入验收）；审计 `r375-t5e-mobhent-launch-1.89.0`。

## 1. 隔离与样本
- 仅复制 `Mobhent.exe`（477,538,104B，SHA-256 `6908C8C776D92CED51075ACAE33E6D1DB57FF1FD1C7E850F47EC4BAA46E58CE5`，与原样本一致）到隔离 work；子进程 APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 重定向到审计目录，真实 `%APPDATA%\Godot` 未触碰（最新写入仍 2026/12/30 17:55）。未注入/未改 PCK/EXE。
- 使用 H 安装版 `H:\Game\Other\GTBox\gtbox-cli.exe`（1.89.0+c03f0199…）。

## 2. 已有非 GTBox override.cfg 拒绝覆盖（哨兵）
- 在隔离副本 exe 旁写哨兵 `override.cfg`：`[application]\nconfig/name="GTBoxUserOwn"`；记录 SHA-256。
- 运行 `godotscript --game work\game\Mobhent.exe --launch --no-overlay --fallback-all`：
  - **exit1**；输出含“游戏目录已有非 GTBox 的 override.cfg，为避免覆盖未写入；请先备份/移除后重试：<路径>”；
  - 哨兵文件仍存在且 SHA-256 前后相同（**未被覆盖/改写**）；未启动 Mobhent；见 `sentinel.cli.txt`。
- 之后删除我方哨兵文件，再进行正常启动。

## 3. H 1.89.0 Mobhent 4.7.2 真机 launch（overlay + fallback-all）
- 命令：`H gtbox-cli.exe godotscript --game work\game\Mobhent.exe --launch --overlay-text "GTBox 1.89.0 Mobhent 4.7.2 中文𠮷😀" --fallback-all`（APPDATA 重定向）。
- 结果：**exit0**；输出“已用外部 override.cfg [autoload] 启动 Godot 4.6.x/4.7.x 游戏…PID=26076；脚本绝对路径已生效（marker 已出现），临时 override.cfg 已删除”；CLI 返回后 override.cfg 不存在。
- 窗口：标题 `Mobhent`，可见；截图 `mobhent-4.7.2-h.png`，OCR `mobhent-4.7.2-h.ocr.json` 读到：
  - 叠加层 `GTBox1.89.0Mobhent4.7.2中文吉@`（OCR 丢空格、`𠮷`→“吉”、emoji→“@”，仍可见中文叠加层）；
  - 游戏既有英文 18+ 门槛文本（`This game contains sexual content… / I am 18 or older / Exit` 等，本轮未用 text-map，故门槛仍英文）。
- runtime 日志 `launch-mobhent.runtime.log`：
  - `initialize`；`font built fallbacks=2`；`overlay_added text_len=31`；**`font_fallback_patched=12`**；`frames=90 current_scene=Phone:<Control#…>`。
- CLI stderr 0 字节、CLI stdout 无错误；按 PID 26076 清理后 Mobhent 残留 none；原样本 SHA 未变。work/appdata/data 已删除，保留 `manifest-sha256.txt`。

## 4. 结论与边界
- **H 1.89.0 产品 `--launch` 在 Mobhent 4.7.2 真机通过**：临时 override autoload 生效、marker 后自动删除；overlay 字体 fallback 链构建成功并对 12 个白名单控件字体追加 fallback；显示中文叠加层；非 GTBox 既有 override 拒绝覆盖且文件不变。
- 边界：仅叠加层诊断文本 + fallback-all，未做 Mobhent 文本映射/译文验收；OCR 对 𠮷/emoji 识别有误，像素字形外观未人工确认；4.7.2 正文/长稳/其他补丁版本未测；不属注入分支。
- 未 push（记录提交后本地领先7，下一节点 Round285）。
