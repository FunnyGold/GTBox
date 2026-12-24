# Round95 Godot 4.5.1 Hadal 二进制文本注入缺口只读技术审计（未改产品/未patch真实游戏）

## 现状（已实测）
- 真实样本 Project Hadal（Godot 4.5.1，`Project Hadal V0.3141.exe` 262,593,976B，内嵌PCK）；H项目ad1b90…436段合成译436/436（audit独立data）。
- H1.87.69 `gtbox-cli --cli godotoverlay --game "<Hadal exe>" --build`（audit独立GTBOX_DATA_DIR）：识别项目436条全已译→安全gate原文：
  `这是 Godot 4.5.1：.gdc/.scn/.res 的格式与 4.4 不同，覆盖包重新压缩后 Godot 会报 p_buffer[0] != 'G'（实测 4.5.1）。建议改用常规回写，或只翻译不含这些二进制的条目。` rc=1耗时~1.5s，未生成gtbox_overlay.pck，原exe未改。
- Hadal H项目文件分布（只读统计）：436段来源大多数是`pck|.godot/exported/.../*.res`、`Scenes/UI/.../*.gdc`、`Globals/*.gdc`等二进制资源；另有`Save Data/Save0.json`25段、`Save1.json`14段等纯文本段。UI/菜单/对话主要文本位于`.gdc/.res`二进制，纯文本白名单补丁无法覆盖这些主界面文本。
- `GodotOverlay.CheckBuildable`对`GodotMajor>=4 && GodotMinor>=5 && PatchesBinary(project)`直接拒绝；`GodotRunCopy`明确只写白名单纯文本（.json/.csv/.txt/.tsv/.po/.pot、i18n表），不改`.gdc/.scn/.res`；因此Hadal此类4.5+导出二进制文本无安全可用的现有路径。
- 代码只读：`GodotPck.Set`重置`existing.Flags=0`；4.5 `.gdc`压缩/头格式变化导致重打包后Godot解析 p_buffer[0]!='G'；仅改Flags/重建PCK不是可保证的解决方案，需理解4.5压缩/二进制格式或原生运行时桥，不能盲改真实exe。

## 结论
- Godot 4.5+（Hadal 4.5.1）二进制文本注入是真实未解兼容性缺口；当前安全gate阻止崩溃是正确的诚实保护，不应直接放开。
- 用户已授权直接改真实游戏目录/无需备份，但**在没有可验证的二进制格式方案前不应盲patch真实exe/资源**；本轮未改Hadal任何文件、未生成overlay、未改产品。
- 可能后续路线：①研究Godot4.5 `.gdc`/`.res`压缩格式，只对纯文本资源做安全白名单补丁（当前无方案）；②接入实验原生运行时桥（M系列仅4.7/4.6/4.4.1精确桶，不覆盖Hadal4.5.1，需新适配）；③未来用户明确接受时只做可验证限范围试验；当前保持H诚实提示。
- 证据：R84 `godot-translation-repro-r84-2026-12-24.md`、H项目ad1b90…只读、当前H1.87.69 CLI gate输出；无新增文件改动/未push。日期2026-12-24。
