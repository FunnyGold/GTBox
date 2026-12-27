# G2.3/G0 `pck --list --filter/--all` + Going Flat 自带 CJK 字体资源发现（2026-12-27，Round166）

- 起点H1.88.10/09833090；本地版本1.88.11（未push/Release/签名；未测魔女；未改原件/真实H/APPDATA；无新游戏副本）。
- 问题：`gtbox-cli pck --file <exe> --list`固定只显示前200条，无过滤/全量选项；GoingFlat PCK有11663条，普通列表只到`.godot/imported`音频条目，无法查字体/主题资源。
- 修复`PckCommand.cs`：`--list`新增`--filter <子串>`（路径不区分大小写Contains）和`--all`；过滤后仍默认最多200条，但会打印`过滤「x」共 m / total 条；显示 n 条`；若超过200且未--all提示`还有k个（加--all显示全部，或更具体--filter）`；`--filter`不存在/空则不筛选。只读列表，不改PCK。
- 实测（Debug gtbox-cli `pck --file GoingFlat.exe --list --filter <x> --all`，PCK v2/Godot4.4.1/11663条）：font命中23条、theme7条、.ttf18条、.otf0条。关键发现：
  - `.godot/imported/NotoSansSC.ttf-347af6c5234bb6473dcce145b245a210.fontdata`13,290,728B
  - `.godot/imported/NotoColorEmoji.ttf-93aadfa93a01f2d86879e863e8e64592.fontdata`10,342,168B
  - NotoSansJP.ttf6,916,454B、NotoSans.ttf1,357,925B、NotoSansArabic、BarlowCondensed/InstrumentSerif/InterVariable/PlayfairDisplay .fontdata
  - 原字体导入/许可文件：`fonts/NotoSansSC/NotoSansSC.ttf.import`、`fonts/NotoSansSC/OFL.txt`、`fonts/NotoSans/OFL.txt`、`fonts/NotoSansJP/...`、`fonts/NotoColorEmoji.ttf.import`、`fonts/manifest.json`、`ui_theme/../ui_alt/fonts/*.import`
  - 主题资源：`ui/theme/going_flat.tres.remap`、`ui/theme/palette.gdc`、`ui_alt/alt_theme.gdc`等。
- 意义：**Going Flat出厂包已带 Noto Sans SC + Noto Color Emoji 的已导入 `.fontdata`资源及OFL许可**；之前“A1需要游戏PCK内已有CJK资源，Going Flat未必具备”的担心被排除。A1 `override.cfg [gui] theme/custom_font="res://...NotoSansSC..."` 具备真实候选（资源路径/remap/是否被项目主题/控件显式字体覆盖仍需实机验证）；不是所有控件自动修复，A2/native仍需。
- 门禁：Debug CLICH 构建0错误，过滤命令实测exit0；产品逻辑未新增自测（纯CLI选项）；Debug/H selftest见release notes。仅只读；未改GoingFlat原件；未提交audit文件。
