# Round326 证据：1.89.13 T5-D Phase2 C `--escape-line-breaks`（多行/CRLF 转义，`# gtbox-map-exact=2`）+ GoingFlat 真机命中

日期：2026-12-31；轮次：Round326；产品/H **1.89.13**（源码 `17b4a2a41448aa0f78b32c3a103412be42b56e59`）；T5-D 2.1 Phase2 C（真实 GoingFlat 4.4.1 隔离副本注入真机；非作弊 UI 验收/未改游戏状态）；审计 `r427-t5d-multiline-escape-18913`。

## 1. 实现（提交 `17b4a2a4`）
- `GodotNativeMap.Generate/Write(..., preserveRawKeys, escapeLineBreaks=false)`：
  - `WireProblem(..., allowLineBreaks)` 开启时允许 key/translated 中的 `\n`/`\r`（其他控制符仍拒），长度仍按未转义 UTF-8 字节；`=>`/`#`开头/译文边缘 ASCII 空白规则保留。
  - 选中条目含 CR/LF 时 map 首行输出 **`# gtbox-map-exact=2`**（同时启用精确空白解析），并对同文件全部字段转义 `\\`→`\`、LF→`\n`、CR→`\r`；无 CR/LF 选中时不输出新 marker/不转义，map 与1.89.12逐字节一致。
  - stats 新增 `escape_line_breaks`、`multiline_selected_keys`；保留 `exact_whitespace_marker`/raw_preserved 等。
- `GodotNativeSession.StartupMapFileProblem`：支持 exact=2，先解码字段再做空值/长度/重复校验；非法转义（`\q`/末尾单反斜杠）报 `map line has invalid escape`。
- `GodotNativeCommand`：`--map`/`--run-project` 新增 `[--escape-line-breaks]` 及帮助；`GodotNativeRunProjectOptions.EscapeLineBreaks` 透传；`run-summary` map 增加 `preserve_raw_keys`/`escape_line_breaks`。
- `injector.cpp`：识别 `# gtbox-map-exact=2`，解码 `\n`/`\r`/`\\`；`encode_maps_utf8` 允许 CR/LF、仍拒绝其他控制符/`=>`/重复/超长。重建 **`gtbox_inject64.exe` 423,424B SHA `4D7D79A9646E826D25C0B0A7FE12BDF84EFD71085A3ED82ECE98012334EDAE0D`**；DLL 仍 `B7C37CA4…046A`（30,720B）、host_stub 仍 `E8900DB4…535E`（9,216B）。
- 自测：`--escape-line-breaks` fixture（OFF/仅 preserve raw 仍拒换行；双开 ON map=4条、marker2、2条多行、反斜杠转义）与 exact=2 预检（合法通过/非法转义拒绝）。
- 版本六文件升 **1.89.13**；README/experimental README 更新；`docs/release-notes-1.89.13.md`。

## 2. 离线（r427，H1.89.13 CLI `godotnative --map`，不启动游戏）
- GoingFlat 受控项目副本：原项目仅将真实段 `GOING
FLAT` 由 Excluded/空译文改为 `Translated='【中】平放
测试'`、Excluded=false（其余不变；原项目未改）；r294 真实 capture。
- **OFF**（默认）：map 7 条、eligible 20103、无 marker、`multiline_selected_keys=0`、无目标键。
- **ON**（`--preserve-raw-keys --escape-line-breaks`）：map **8 条**、eligible 20123、首行 **`# gtbox-map-exact=2`**、`exact_whitespace_marker=true`、`multiline_selected_keys=1`、`raw_preserved_selected_keys=1`；目标行 **`GOING\\r\\nFLAT=>【中】平放\\n测试`**（转义形式）。
- 回归：对无多行的 r421 fixture 使用 `--preserve-raw-keys --escape-line-breaks`，map 与1.89.12逐字节一致（`exact_whitespace_marker=false`、multiline=0）。
- 自测：Debug **1810/1810**、H **1809/1809**（两条新断言 PASS：`escaped=ok badEscape=map line has invalid escape`、`on=4 onLines=5 marker2=True`）。

## 3. 真机（GoingFlat 4.4.1 隔离副本；APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 重定向；`--run-project --baseline-capture r294 --observe-ms 18000`）
| 运行 | CLI / 参数 | map | 目标进程/模块 | capture | applied | 目标命中 | report |
|---|---|---:|---|---:|---:|---|---|
| Debug ON | Debug CLI，`--preserve-raw-keys --escape-line-breaks`，新 injector | 8 | PID **41764**、module_base `0x7FFBA9720000`、suspended-inject、bucket `godot_4_4_1_goingflat_x64` | 32（Label::set_text 32） | **8/8（Label 8）** | **seq22、Label::set_text、map_index0、length22、text `【中】平放\n测试`** | dropped0、三卸载 true |
| H ON | H1.89.13 CLI，同参数，新 injector | 8 | PID **39956**、module_base `0x7FFBA9720000`、bucket 同 | 32 | **8/8** | **seq22、map_index0、length22、`【中】平放\n测试`** | dropped0、三卸载 true |
| H OFF | H1.89.13 CLI，无两 flag | 7 | PID **39376**、module_base `0x7FFBA9720000` | 32 | **7/7** | **0**（map 无目标键） | dropped0、三卸载 true |
- 三次 `run-summary.status=ok`、`baseline_mode=reused`、`live_clean=True`、exit0、无残留；ON 的 `translation_maps_configured` 明确含 `{from:"GOING\r\nFLAT", to:"【中】平放\n测试"}`（解码后的真实 CRLF/LF）。
- 结论：Phase2 C 的 exact=2 转义使多行/CRLF raw 键（`GOING\r\nFLAT`）与含 LF 译文在 GoingFlat 4.4.1 真机被 native raw-exact 命中并回填；H1.89.13 发布版与 Debug CLI 均通过；OFF 默认不命中。

## 4. 发布/H/边界
- `publish 1.89.13` exit0 commit `17b4a2a4…` sourceTreeClean=true；zip **112,997,309B** SHA `E9BCE28E71D37ABAD4504928A2776296EF7BDF2E3E80DE1FD4339D9B1C4C9565`；setup **100,672,626B** SHA `8B22B8820B55D38B494D531E714DFA5EB1DFB7DE9B9900A143FE5CF3FA4F7049`。
- H 安装 exit0：`1.89.13+17b4a2a4…`（GTBox.exe 74,706,427B SHA `A1A962CD…DC79`、CLI 76,561,321B SHA `0C1FD3B6…5C32`）。
- 边界：GoingFlat 项目副本仅审计夹具（原真实段为 Excluded/空译）；baseline 复用 r294 capture；未做作弊 UI 验收；仅 CR/LF 转义，其他控制符仍拒；>127B 仍未支持；旧 injector 不识别 exact=2（需新 injector）；原项目/capture/原 exe 只读；APPDATA 最新写入仍 2026-12-30 17:55；无残留；r427 manifest 58；未 push（领先约3，下一节点 Round335）。
