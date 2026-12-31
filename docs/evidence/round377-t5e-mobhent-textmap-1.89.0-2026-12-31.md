# Round282 证据：H 1.89.0 Mobhent 4.7.2 text-map 真机验收（dump-labels 28 key → 5 条中文测试映射）

日期：2026-12-31 09:1x；轮次：Round282；产品/H **1.89.0**（源码 `c03f0199eaa58449cb28db57c9a04e1ca54af30d`）；G7 非注入脚本/配置分支（不计入注入验收、非作弊 UI 验收）；审计 `r377-t5e-mobhent-textmap-1.89.0`。

## 1. 隔离与样本
- 仅复制 `Mobhent.exe`（477,538,104B，SHA-256 `6908C8C776D92CED51075ACAE33E6D1DB57FF1FD1C7E850F47EC4BAA46E58CE5`，与原样本一致）到隔离 work；子进程 APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 重定向到审计目录；真实 `%APPDATA%\Godot` 未触碰（最新写入仍 2026/12/30 17:55）。未注入/未改 PCK/EXE。
- 使用 H 安装版 `H:\Game\Other\GTBox\gtbox-cli.exe`（1.89.0+c03f0199…）。

## 2. dump-labels 抓取
- 命令：`gtbox-cli godotscript --game work\game\Mobhent.exe --launch --no-overlay --dump-labels labels.json`（APPDATA 重定向）→ **exit0**，PID 27892，标题 `Mobhent`，override 自动删除。
- `labels.json`（1,780B）：**28 个 key**，含 `I am 18 or older — continue`、`Exit`、`English`、`Русский`、`18+`、`This game contains sexual content…`、`By continuing, you confirm…`、`All characters are fictional…` 等；runtime `initialize` / `labels_dumped=28` / `frames=90 current_scene=Phone:<Control#…>`；CLI stderr 0，无残留。

## 3. text-map + fallback-all 真机
- 从 `labels.json` 的精确 key 生成 `text-map.json`（5 条测试译文，非正式翻译）：
  1. `I am 18 or older — continue` → `我已年满 18 周岁 — 继续`
  2. `Exit` → `退出游戏`
  3. `This game contains sexual content…` → `本游戏包含性内容、露骨图像与成人主题（含不忠与 NTR），仅限成年人。不忠与 NTR 为可选内容——由你的选择决定是否发生。（字体测试：𠮷😀）`
  4. `By continuing, you confirm…` → `继续即表示你确认已年满 18 周岁（或所在地区法定成年年龄），且观看此类内容对你合法。`
  5. `All characters are fictional…` → `所有角色均为虚构且年满 18 周岁；如与现实人物相似纯属巧合。`
- 命令：`gtbox-cli godotscript --game work\game\Mobhent.exe --launch --no-overlay --text-map text-map.json --fallback-all` → **exit0**，PID 28000，标题 `Mobhent`，marker 成功、override 自动删除；CLI stderr 0。
- runtime `textmap.runtime.log`：`initialize`；`font built fallbacks=2`；**`text_map_replaced=5`**；**`font_fallback_patched=12`**；`frames=90 current_scene=Phone:<Control#…>`。
- 截图/OCR（`mobhent-textmap-h.png` / `.ocr.json`）读到：`Mobhent / English / PycCKui / 18+` 与完整中文声明（含 `NTR`、选项说明、18 岁声明）、`我已年满18周岁一继续`、`退出游戏`；测试后缀 OCR 为 `试：吉巴）`（`𠮷`→“吉”、emoji→“巴”变体）。语言按钮仍英文。
- 按 PID 清理后 Mobhent/GTBox/gtbox-cli 残留 none；work/appdata/data 已删除，保留 13 个证据文件与 `manifest-sha256.txt`。

## 4. 结论与边界
- **H 1.89.0 Mobhent 4.7.2 的 dump-labels → text-map + fallback-all 全链路通过**：5 个真实运行时文本节点被替换为中文，fallback 链对 12 个白名单字体追加；中文正文与两个按钮可读；override 自动删除；无残留。
- 边界：测试译文非正式翻译；仅 18+ 门槛页面；OCR 对 `𠮷`/emoji 识别为“吉/巴”，最终字形像素未人工确认；未做正文/长稳/其他 4.7.x 补丁；非注入脚本分支；未 push（记录提交后本地领先9，下一节点 Round285）。
