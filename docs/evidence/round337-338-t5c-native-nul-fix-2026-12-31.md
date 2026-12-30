# Round242 证据：native injector 修复热更新 NUL 截断缺口并重编；H 1.88.99 + 新实验二进制热更新复测（合法成功，NUL/TAB 拒绝）

日期：2026-12-31 05:2x–05:4x；轮次：Round242；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，产品 C# 未改）；实验二进制更新（G 镜像同步）；非作弊 UI 验收；审计 `r337-t5c-native-nul-fix`（重编）、`r338-t5c-native-retest`（复测）。

## 1. 源码修复（`experimental/godot_bridge/src/injector.cpp`）
- `load_map_file`：在 `\n` 分行后仅对真正 CRLF 行尾剥离一个 `\r`（`nl != npos` 时），随后对原始行字节检查：任何 `c < 0x20 || c == 0x7f`（含 NUL/TAB/孤立 CR）→ `映射文件第 N 行包含控制字符`、返回 false；之后才 `trim_ascii`/解析 `=>`。NUL 在 UTF-8/宽字符转换前即被拒绝，不再进入 `c_str()` 截断。
- `encode_maps_utf8`：在 `narrow_utf8(kv.*.c_str())` 前增加 `kv.first/kv.second` 含内嵌 `L'\0'` 即返回 false 的防御检查；启动注入与热更新均调用该函数。
- 由 llvm-mingw 默认工具链（clang 23.1.8）经 `experimental/godot_bridge/build.ps1` 重编三产物（PowerShell 7.7.1，exit0）：
  - `gtbox_godot_bridge.dll` 27,648B SHA-256 `E9E3B4724A281448C933D29D18C78AB750EAF147D5655D0991D914469130CD0F`
  - `gtbox_inject64.exe` 421,888B SHA-256 `F1FC82C172D756D96FEFDF90FFA42EA23D760DEBF229BFBEEF50073EA8799C2E`
  - `host_stub.exe` 9,216B SHA-256 `AB087FC3CD8476DE2FD132FB34B46BAD0E790104B753ED2598ECC196FAC17479`
  - `injector.cpp` 38,089B SHA-256 `A275BAB55E775B6B034CDD077E73112FD47C540E4A9420141030F46314E907E5`；其他源码未改。
- 更新 `docs/T5-Godot原生桥-许可与第三方声明-2026-12-30.md` 当前二进制/构建输入哈希与 Round242 说明、`docs/计划-T5-Godot原生桥-2026-12-30.md` §2 二进制哈希；旧哈希仅历史记录。实验二进制仍仅实验目录 git 跟踪、不入产品/默认构建/发布；产品/H 1.88.99 不嵌入因此无需重装。

## 2. H 1.88.99 + 新实验二进制热更新复测（`r338-t5c-native-retest`）
- 设置：Justan 隔离副本（原样本 exe `5ad34bcf…0d723`、pck `37247eb0…9c1c3`）；初始合法 14 条 map；`%APPDATA%\Godot` 完整快照（121 文件/11,631,859B，快照同哈希）；`--run --observe-ms 12000`，第 6 秒原子替换 live map；每例后整体还原校验 APPDATA；`state-artifacts/` 保留各报告。
- 结果：
  - `success`（14→15 条加 `Start`）：CLI exit0；目标 PID16592、module_base `0x7FFBA46B0000`；attempts1 / success1 / errors0 / generation2；configured **15 条**（含 `Start=>【中】汉化测试文本：开始（热更新新增）`）；captured100/100、applied **15/15**；三卸载字段 true。
  - `hot_nul`（`A<NUL>B=>C`）：CLI exit0；目标 PID25084；**attempts1 / success0 / errors1 / generation0**；configured 仍 **14 条旧表**；captured100/100、applied14/14；三卸载字段 true；不再出现 `A=>C` 截断映射。
  - `hot_tab`（`A<TAB>B=>C`）：CLI exit0；目标 PID25536；attempts1 / success0 / errors1 / generation0；configured 仍 **14 条旧表**；captured100/100、applied14/14；三卸载字段 true。
- 结论：Round241 发现的热更新 NUL 被截断为 `A=>C` 的缺口已修复（现 reload_errors=1、旧表保留）；TAB 热更新同样拒绝；合法新表热更新仍成功（success1、generation2、maps15、applied15）。

## 3. 数据保护
- 三例每例后均从 `appdata-snapshot` 整体还原 APPDATA，逐文件 size+SHA-256 与基线比较 **3/3 `userRestoredSame=true`**（121 文件/11,631,859B；`appdata-restored.json`、`result.json`）。
- 原样本 exe/pck 哈希未变；`procs=none`；仅在确认后清理 `work`/`appdata-snapshot`（均不存在）；审计保留 `initial.map`、`variant-success/hot_nul/hot_tab.map`、`run-*.out.txt`、`state-artifacts/`、`result.json`、`appdata-before/restored.json`。

## 4. 边界
- 本轮修复并复测热更新 NUL/TAB 与合法新表；其他热更新坏表（重复 key、空表已在 Round234；孤立 CR/嵌套`=>`/超限等）未全部复跑；`hooks_skipped` 未测；强杀 A/B/C 已在 Round238–240 覆盖。
- 未重跑四桶正常路径/`--run-project`；产品 C# 未改、未升版；实验二进制未嵌入/未打包；未 push（下一节点 Round245，记录提交领先8）。
