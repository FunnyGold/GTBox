# Round311 证据：Godot 4.7.x RichTextLabel 三入口钩子实现（Justan 4.7.0 / Mobhent 4.7.2）+ H 1.89.8

日期：2026-12-31；轮次：Round311；产品/H **1.89.8**（源码 `6a6e3286d2598e486c258b846cd77e9f088d280a`）；T5-D 2.2 原生桥文本覆盖（非作弊 UI 验收）；审计 `r410-t5d-richtext-hooks-4.7x`、`r411-t5d-richtext-hooks-runtime-1.89.8`。

## 1. 实现（源码提交 `6a6e3286`）
- native `experimental/godot_bridge/src/bridge.cpp`：
  - 新增 4.7.x prologue：`kRT47AddPrologue` 19B `41..81ECD8000000`、`kRT47AppendPrologue` 19B `41..81ECF8020000`、`kRT47SetPrologue` 16B `4883ec384989d1488b124989c84885d2`；
  - `kHookCount` 10→16；slots 10–12 Justan add/set/append、13–15 Mobhent add/set/append（RVA 同 Round310：Justan 0x1965880/0x1970470/0x19664d0；Mobhent 0x1969900/0x1974550/0x196a550）；
  - 新增 6 个专用 detour（HookJustanRTAddText/RTSetText/RTAppendText、HookMobhentRTAddText/RTSetText/RTAppendText）；
  - Mobhent/Justan 安装分支各自安装 `Label::set_text`+3 个 RichTextLabel 钩子；任一失败回滚并 `hooks_skipped`；成功 `hooks_installed` 事件附带 `rich_add_rva/rich_set_rva/rich_append_rva`；
  - `hook_stats` 新增 `justan_rt_add/set/append_calls` 与 `mobhent_rt_add/set/append_calls` 计数。
- `experimental/godot_bridge/src/injector.cpp`：`hook_names[10]`→`[16]`（追加两桶 RT47 名称），flags 上限 10→16。
- `GodotNativeBuckets.cs`：Mobhent/Justan Hooks 各增加 3 条 RichTextLabel（add/append/set，RVA/stolen/ExpectedHex 同 Round310）；自测 expectedHooks `(4,1,4,1)`→`(4,4,4,4)`，新增 4.7.x 入口字节精确断言。
- `verify_bucket.py`：Mobhent/Justan hooks 更新为 4 条；`experimental/godot_bridge/README.md` 同步。

## 2. native 重编与四桶静态验证（`r410`）
- `build.ps1` exit0；新旧产物：`gtbox_inject64.exe` 421,888B **`BE15C426AE58D767DBAD792A39C73B17F80490445C12AC103C4B654DC1C838B8`**（旧 `E98D542A…99AD`）；`gtbox_godot_bridge.dll` 30,720B **`B7C37CA4186DB8877013BA2CD76F828B82E274EB8F5C6D34B0D507A0A8CE046A`**（旧 27,648B `8BBDF214…954D`）；`host_stub.exe` 9,216B 未变 `E8900DB4…535E`。
- `verify_bucket.py` 四桶全部 exit0：pone4.6/GoingFlat4.4.1 旧钩子不变 `matches_bucket=True`；Mobhent4.7.2 新增 add `0x1969900`/append `0x196a550`/set `0x1974550` 全 true；Justan4.7.0 新增 add `0x1965880`/append `0x19664d0`/set `0x1970470` 全 true（详见 `verify-*.txt`）。
- Debug 自测 **1805/1805**、H 自测 **1804/1804**；桶表 `(4,4,4,4)` 与 4.7.x 钩子精确断言 PASS（`selftest-debug-1805.log`/`selftest-h-1804.log`）。

## 3. 发布/H
- `publish.ps1 -Version 1.89.8` exit0，commit `6a6e3286d2598e486c258b846cd77e9f088d280a`（sourceTreeClean=True）；zip `dist\GTBox-1.89.8-win-x64.zip` **112,932,694B** SHA `127C040DA3E8048EF0E82A4DC7829E5E5E86555FD34A07966706CC9685665C33`；`build_setup.ps1` exit0，`dist\GTBox-1.89.8-Setup.exe` **100,632,050B** SHA `8D54A06534C468131A2E8A5D7A358BDBE736DA5370420BABB19FCA0F1575DED6`。
- H 静默安装 exit0：**`1.89.8+6a6e3286d2598e486c258b846cd77e9f088d280a`**；H `GTBox.exe` 74,702,543B SHA `2F9B0D7FAC8FF8EF77F5B2DB70C332B5211AEE3E2193CABACD9EB7626C02C5AE`，`gtbox-cli.exe` 76,556,194B SHA `8F1258C001F47D91AF7E3A1750A230F9614F34E6430F331C117100A7600661C7`；H-build-info sourceTreeClean=true。

## 4. 动态注入验证（`r411`，H1.89.8 CLI + 新 native，隔离副本/APPDATA 重定向，30s）
### 4.1 Justan 4.7.0（early-inject）
- exit0、elapsed 37.7s；injector PID34780、目标 PID**8356**、`module_base=0x7FFBA9720000`；`hooks_installed` bucket `godot_4_7_0_justan_x64`，含 `label_set_rva=0x188d1c0`、`rich_add_rva=0x1965880`、`rich_set_rva=0x1970470`、`rich_append_rva=0x19664d0`、image_size=110964736；`hooks_skipped=[]`。
- `hook_stats`：`justan_label_set_text_calls=100`；`justan_rt_add/set/append_calls` 均 **0**。
- report：module_loaded=true、captured 100/100、applied 14/14、dropped_full=0、unload_requested=true、unload_worker_clean=true、module_unloaded=true、alive_after_unload=true；无残留。

### 4.2 Mobhent 4.7.2（suspended-inject）
- exit0、elapsed 40.6s；injector PID12816、目标 PID**36248**、`module_base=0x7FFBA9720000`；`hooks_installed` bucket `godot_4_7_2_mobhent_x64`，含 `label_set_rva=0x18911d0`、`rich_add_rva=0x1969900`、`rich_set_rva=0x1974550`、`rich_append_rva=0x196a550`、image_size=110854144；`hooks_skipped=[]`。
- `hook_stats`：`mobhent_label_set_text_calls=117`；`mobhent_rt_add/set/append_calls` 均 **0**。
- report：module_loaded=true、captured 117/117、applied 1/1、dropped_full=0、unload_requested=true、unload_worker_clean=true、module_unloaded=true、alive_after_unload=true；无残留。

### 4.3 诚实边界
- 两桶 30s 基线内 **RichTextLabel 三钩子调用均为 0**，只证明：新入口字节通过安装校验、DLL 加载/钩子安装未崩、原 Label 捕获/回填未受影响、安全卸载正常。
- **未取得 RichTextLabel 捕获/回填（applied）命中证据**；4.7.x `set_text` 新 ABI（stolen16/r8/r9/test）未被运行时触发验证；需后续找到实际调用 RichTextLabel 的 Justan/Mobhent 场景（或受控合成样本）再验证 ABI 与 applied。
- 本轮非作弊 UI 验收；未触碰 APPDATA；r410 selftest data/h-data 与 r411 work/appdata 已清理；procs=none。未push（领先10，下一节点Round315）。
