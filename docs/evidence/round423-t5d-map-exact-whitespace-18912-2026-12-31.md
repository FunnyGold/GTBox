# Round323 证据：1.89.12 修复 `--preserve-raw-keys` 首尾空格 raw 键被 map trim/误判重复（`# gtbox-map-exact=1`）

日期：2026-12-31；轮次：Round323；产品/H **1.89.12**（源码 `beb9e4829478600dfbebe48653f8e3c870c400a5`）；T5-D 2.1 Stage1 正确性修复（真实 Justan 4.7.0 隔离副本注入真机；非作弊 UI 验收/未改游戏状态）；审计 `r424-t5d-map-exact-raw-spaces-18912`。

## 1. 问题与根因（Round319 遗留）
- `--preserve-raw-keys` 允许 raw 键首尾含 ASCII 空格（如 `Start `），但：
  1. `experimental/godot_bridge/src/injector.cpp` 的 `load_map_file` 对整行及 from/to 两侧 `trim_ascii`：`Start ` 被裁成 `Start`，与既有 `Start` 形成重复 key，启动 `setup_shm` 失败（exit65，尚未启动游戏）；若只有尾空格键则静默匹配到无空格文本，raw-exact 语义错误。
  2. `GodotNativeSession.StartupMapFileProblem` 同样 `.Trim(' ')`，会在启动前以 `duplicate map key` 拒绝（H1.89.11 实测 `live-new` 第一次 `cli_exit=2 映射文件不可用：duplicate map key`）。
- 复现：r424 `repro-old/dup-after-trim.map` = `Start=>开始` + `Start =>开始空格`；旧 injector 直接运行 **exit65、无进程**；对带标记 map 也 exit65（旧 injector 忽略标记）；H1.89.11 CLI 对带标记 map 仍在预检拒绝（duplicate）。

## 2. 修复（提交 `beb9e482`）
- `GodotNativeMap`：选中 key 首尾含 ASCII 空格/tab 时 map 首行输出 **`# gtbox-map-exact=1`**（仅此时；无边缘空白键的 map 与 1.89.11 逐字节一致）；stats 新增 `exact_whitespace_marker`。`Start` 与 `Start ` 分别选中/输出。
- `GodotNativeSession.StartupMapFileProblem`：首行标记时对后续行与 from/to **不 trim**；无标记保持旧宽松解析与全部拒绝规则。
- `injector.cpp`：`load_map_file` 识别首行标记后，对同文件条目 **不做 key/to 两侧 ASCII 空白 trim**；无标记文件仍原来 trim。重建 `out/gtbox_inject64.exe` **422,912B SHA `CF3AB8E8FEA1D9F562A047F6CBFCCB0A0A9E858781AE7233F94C7653104A937F`**；`gtbox_godot_bridge.dll` 仍 30,720B SHA `B7C37CA4…046A`、`host_stub.exe` 仍 9,216B SHA `E8900DB4…535E`（build-new 与旧哈希一致，未改）。
- 自测：`exact_whitespace_marker=True`/ON map 6 行（首行标记）+5 条；`StartupMapFileProblem` 标记 map `exact=ok`、无标记仍 `duplicate map key`。
- 版本六文件升 **1.89.12**；`release-notes-1.89.12.md`；experimental README 补 marker 说明。

## 3. 离线回归（r424/offline-check）
- r421 fixture（983段 + r412 capture）ON/OFF map 与 1.89.11 的 fixture-on/off.map **逐字节一致**（`exact_whitespace_marker=false`，ON 25/OFF 17 条）。
- Justan 无 capture ON（64条）：`exact_whitespace_marker=true`，首行 `# gtbox-map-exact=1`，`raw_preserved_selected_keys=1`，map 中 `You can change the order of the event sections here. `（尾空格）原样保留。
- 空格夹具 `space-fixture`（`Start`/`Start `/`Ok`）：ON map 字节 = `# gtbox-map-exact=1\nStart=>开始\nStart =>开始空格\nOk=>好\n`，stats marker=true、selected `Start ` raw_preserved=true。

## 4. 真机（Justan 4.7.0 隔离副本；APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 重定向；新 injector + 未改 DLL）
- **修复后 Debug CLI + 新 injector（`live-new`）**：`--run --map-file space-on.map --observe-ms 9000`；PID **41296**、module_base `0x7FFBB3360000`、bucket `godot_4_7_0_justan_x64`、early-inject；capture 100（Label::set_text 100）；applied **1**：seq2 map_index0 `开始`（length 6）；report `translation_maps_enabled=true`、`translation_maps_configured=[{from:"Start",to:"开始"},{from:"Start ",to:"开始空格"},{from:"Ok",to:"好"}]`（两条空格键独立保留）、dropped0、alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload 均 true。
- **H1.89.12 CLI + 新 injector（`live-h`）**：同 map/参数；PID **42856**、module_base `0x7FFBB32C0000`；capture100/applied1（同 `开始`/map_index0/seq2）、configured 同上、dropped0、三卸载 true、exit0、无残留。
- 结论：修复后端到端接受 `Start`/`Start ` 两条独立键，标题实际 `Start` 命中并回填中文；未改 DLL/游戏文件。
- 边界：游戏标题文本是 `Start`（非尾空格），本轮证明 parser 接受两条独立键且精确键仍命中；未提供实际显示尾空格原文的 UI 命中证据（需另找样本/夹具）。多行/CRLF 与 >127B 仍未支持。

## 5. 发布/自测
- Debug **1808/1808**（两条新断言 PASS：`exact_whitespace_marker` 与 StartupMap 精确空白）；H 自测 **1807/1807**。
- `publish 1.89.12` exit0 commit `beb9e482…` sourceTreeClean=true；zip **112,983,177B** SHA `B26AD78948FBD322A8EAB5D0C3164BF541695EFB60596E8D17E2F61657C92D53`；setup **100,661,289B** SHA `DF63876ABCDC7D585EAA7FA08454A0DF125922DAA6F1A80A85EC89433D93B448`。
- H 安装 exit0：`1.89.12+beb9e482…`（GTBox.exe 74,705,437B SHA `80F7B5FA…8DA1`、CLI 76,559,273B SHA `A223DA25…FD27`）；r424 manifest 44 文件、data/h-data/work/appdata 等清理、无残留、真实 APPDATA 最新写入仍 2026-12-30 17:55。
- 未推送/未 Release/未签名；未做作弊 UI 验收。
