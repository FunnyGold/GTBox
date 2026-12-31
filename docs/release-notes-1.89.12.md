# GTBox 1.89.12 发布说明（Round323，本地，未推送/未 Release/未签名）

日期：2026-12-31
性质：**T5-D 2.1 修复 `--preserve-raw-keys` 的尾/首空格 raw 键在 map 传输解析中被 trim 吞掉/误判重复的问题**——C# 生成器在需要时输出 `# gtbox-map-exact=1`，新 injector 与 C# 预检识别标记并保留 key/to 的 ASCII 边缘空格；无标记文件保持原宽松解析。

## 变更（1.89.12）
- `GodotNativeMap`：
  - 选中 key 首尾含 ASCII 空格/tab 时，map 首行输出 `# gtbox-map-exact=1`（仅此时输出；无边缘空白键的 map 与 1.89.11 逐字节一致）；stats 新增 `exact_whitespace_marker`。
  - `Start` 与 `Start ` 可同时选中并分别输出（raw 精确匹配）；既有冲突/线缆规则与 `raw_preserved` 标记保持。
- `GodotNativeSession.StartupMapFileProblem`：首行标记时对后续行/from/to 不做 trim（`Start`/`Start ` 不再误判 duplicate）；无标记保持原宽松解析与所有拒绝规则。
- `experimental/godot_bridge/src/injector.cpp`：`load_map_file` 识别首行标记后，对同文件条目不做 key/to 两侧 ASCII 空白 trim；无标记文件仍原有 trim。重建 `out/gtbox_inject64.exe`：422,912B SHA `CF3AB8E8FEA1D9F562A047F6CBFCCB0A0A9E858781AE7233F94C7653104A937F`；DLL 仍 `B7C37CA4…046A`（30,720B）、host_stub 仍 `E8900DB4…535E`（9,216B），未改。
- 自测：`exact_whitespace_marker=True`/ON map 6 行（首行标记）+ 5 条条目；`StartupMapFileProblem` 精确标记允许 `Start`/`Start ` 共存、无标记仍 `duplicate map key`。
- 版本六文件升 **1.89.12**；README 发布说明链接更新；experimental README 增加 marker 说明。

## 验证
- Debug **1808/1808**（两条相关新断言 PASS）。
- H 1.89.12 安装 exit0；H 自测 **1807/1807**（两条新断言 PASS）；H 真机 PID42856：exact map 3条（`Start`/`Start `/`Ok` 独立）加载成功，capture100、applied1（Start→开始）dropped0、三卸载 true；Debug CLI 同 map 真机 PID41296 同样通过。
- 发布物：zip 112,983,177B SHA `B26AD78948FBD322A8EAB5D0C3164BF541695EFB60596E8D17E2F61657C92D53`；setup 100,661,289B SHA `DF63876ABCDC7D585EAA7FA08454A0DF125922DAA6F1A80A85EC89433D93B448`；H `1.89.12+beb9e4829478600dfbebe48653f8e3c870c400a5`；新 injector 422,912B SHA `CF3AB8E8…937F`（DLL/host_stub 未变）。
- 边界：仅 ASCII 边缘空格；多行/CRLF 与 >127B 仍未支持；旧 injector 不识别标记（会对带标记且含 `Start`/`Start ` 的 map 报重复/裁剪，需配套新 injector）。未推送/未 Release/未签名。


## 真实尾空格 raw 键真机命中（Round324，r425；H1.89.12，不改代码）
- 受控项目副本（原 Justan 975段+1条 `WorldDestroyer5000 Lvl: ` 尾空格原文与测试译文）+ r412 真实 capture：H1.89.12 `--run-project --preserve-raw-keys` live.map 18条（首行 `# gtbox-map-exact=1`，目标键 index3）vs OFF 17条。
- ON PID36468：`status=ok`、`live_clean=True`、capture630、applied37（Label37）；目标命中 **2 次**（seq126/249，map_index3，Label::set_text，回填 `【中】世界毁灭者5000 等级：` length38），dropped0、三卸载true。
- OFF 对照 PID40048：applied35、目标0，dropped0、三卸载true；两者无残留。
- 边界：受控项目副本仅审计夹具；baseline 复用 capture；未推送/未 Release/未签名。
- 已随 Round325 从 E 镜像推送 GitHub main（`7a2e23d0..027a4a2b`，14提交；远端 main `027a4a2b…`）；1.89.12 首次上 GitHub；未 Release/tag/签名。
