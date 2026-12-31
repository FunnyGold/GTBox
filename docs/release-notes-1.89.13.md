# GTBox 1.89.13 发布说明（Round326，本地，未推送/未 Release/未签名）

日期：2026-12-31
性质：**T5-D 2.1 Phase2 C：多行/CRLF 受控转义（`--escape-line-breaks`，默认 OFF）**——允许翻译工程中的 CR/LF 原文/译文经转义写入 map；与 `--preserve-raw-keys` 组合可让多行 raw 原文进入 map（native 仍 raw-exact）；`# gtbox-map-exact=2` marker 表示精确空白+转义；无多行条目时 map 行为与1.89.12逐字节一致。

## 变更（1.89.13）
- `GodotNativeMap`：
  - `Generate/Write` 新增 `escapeLineBreaks=false`；`WireProblem(..., allowLineBreaks)` 在开启时允许 key/translated 中的 `\n`/`\r`（其他控制符仍拒），长度仍按未转义 UTF-8 字节计；选中条目含 CR/LF 时 map 首行输出 `# gtbox-map-exact=2`（同时启用精确空白解析），并对同文件全部字段转义 `\\`→`\`、`\n`→LF、`\r`→CR；无 CR/LF 选中时不输出新 marker、不转义，map 与1.89.12一致。
  - stats 新增 `escape_line_breaks`、`multiline_selected_keys`；保留 `exact_whitespace_marker`/`raw_preserved`。
- `GodotNativeSession.StartupMapFileProblem`：支持 exact=2，解码字段后再做空值/长度/重复校验；非法转义（如 `\q`/末尾单反斜杠）拒绝并返回 `map line has invalid escape`。
- `GodotNativeCommand`：`--map`/`--run-project` 新增 `[--escape-line-breaks]` 及帮助；`GodotNativeRunProjectOptions.EscapeLineBreaks` 透传，`run-summary` map 记录 `preserve_raw_keys`/`escape_line_breaks`。
- `experimental/godot_bridge/src/injector.cpp`：识别 `# gtbox-map-exact=2`，解码 `\n`/`\r`/`\\`；`encode_maps_utf8` 允许 CR/LF，仍拒绝其他控制符/`=>`/重复/超长。重建 `gtbox_inject64.exe` **423,424B SHA `4D7D79A9646E826D25C0B0A7FE12BDF84EFD71085A3ED82ECE98012334EDAE0D`**；DLL仍 `B7C37CA4…046A`（30,720B）、host_stub仍 `E8900DB4…535E`（9,216B）。
- 自测：新增 `--escape-line-breaks` 多行/CRLF/反斜杠 fixture（OFF/仅 preserve raw 仍拒换行；双开 ON map=4条、marker2、2条多行）与 exact=2 预检（合法通过/非法转义拒绝）。
- 版本六文件升 **1.89.13**；README 链接、experimental README 更新。

## 验证
- Debug **1810/1810**、H 自测 **1809/1809**（多行转义/预检两条 PASS）。
- 发布物：zip 112,997,309B SHA `E9BCE28E71D37ABAD4504928A2776296EF7BDF2E3E80DE1FD4339D9B1C4C9565`；setup 100,672,626B SHA `8B22B8820B55D38B494D531E714DFA5EB1DFB7DE9B9900A143FE5CF3FA4F7049`；H `1.89.13+17b4a2a4…`；injector 423,424B SHA `4D7D79A9…AE0D`。
- 真机（GoingFlat 4.4.1 隔离副本，r427）：受控项目副本（原 `GOING\r\nFLAT` 段补译文 `【中】平放\n测试`）+ r294 capture；H1.89.13 ON map8（marker2、multiline1、raw_selected1）vs OFF map7；H ON PID39956 capture32/applied8（目标 seq22/map_index0/length22 回填 `【中】平放\n测试`）、OFF PID39376 applied7/目标0；Debug ON PID41764 同目标命中；均 dropped0、三卸载 true、exit0、无残留。
- 边界：未做作弊 UI 验收；仅 CR/LF 转义，其他控制符仍拒；>127B 未支持；需配套新 injector；未推送/未 Release/未签名。
- 边界：仅 CR/LF 转义；其他控制符仍拒；>127B 未支持；多行 raw 键需同时 `--preserve-raw-keys`；需配套新 injector（旧 injector 不识别 exact=2 转义）。未推送/未 Release/未签名。
