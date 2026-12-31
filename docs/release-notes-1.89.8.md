# GTBox 1.89.8 发布说明（Round311，本地，未推送/未 Release/未签名）

日期：2026-12-31
性质：**T5-D 2.2 Godot 4.7.x RichTextLabel 钩子扩展**——为 Justan 4.7.0 / Mobhent 4.7.2 新增 `RichTextLabel::add_text/append_text/set_text` 三个精确入口钩子（Round310 静态候选）；native 桥扩槽 10→16，产物重编。诚实口径：静态候选+`.pdata` 校验+四桶 `verify_bucket` 通过；动态真机结果待本轮后续填写，若样本流程未调用 RichTextLabel 则只能证明钩子安装/不崩/计数。

## 变更（1.89.8）
- native `experimental/godot_bridge/src/bridge.cpp`：
  - 新增 `kRT47AddPrologue`（19B `...81ecd8000000`）、`kRT47AppendPrologue`（19B `...81ecf8020000`）、`kRT47SetPrologue`（16B `4883ec384989d1488b124989c84885d2`）；
  - `kHookCount` 10→16；新增 slots 10–12（Justan add/set/append）与 13–15（Mobhent add/set/append）及 6 个专用 detour（`HookJustanRT*`/`HookMobhentRT*`）；
  - Mobhent/Justan 安装分支各自安装 Label+3个 RichTextLabel 钩子，任一失败回滚所有已安装项并 `hooks_skipped`；`hooks_installed` 附带 `rich_add/set/append_rva`；
  - `hook_stats` 新增 6 个 RT47 计数（`justan_rt_add/set/append_calls`、`mobhent_rt_add/set/append_calls`）。
- `experimental/godot_bridge/src/injector.cpp`：`hook_names[10]`→`[16]`（追加 Justan/Mobhent RT47 名称），flags 上限 10→16。
- `GodotNativeBuckets.cs`：Mobhent/Justan 各增加 3 个 RichTextLabel hooks（RVA/stolen/ExpectedHex 同 Round310 候选）；自测 expectedHooks `(4,1,4,1)`→`(4,4,4,4)` 并新增 4.7.x 钩子精确断言。
- `verify_bucket.py`：Mobhent/Justan hooks 更新为 4 条（Label+3 RT47）。
- 重编 native：`gtbox_inject64.exe` 421,888B SHA `BE15C426AE58D767DBAD792A39C73B17F80490445C12AC103C4B654DC1C838B8`；`gtbox_godot_bridge.dll` 30,720B SHA `B7C37CA4186DB8877013BA2CD76F828B82E274EB8F5C6D34B0D507A0A8CE046A`；`host_stub.exe` 未变 `E8900DB4…535E`。
- 版本六文件升 **1.89.8**；README 发布说明链接更新。

## 验证（源码提交前）
- `verify_bucket.py` 四桶 exit0：pone/GoingFlat 旧钩子不变；Mobhent/Justan 新增 RT47 三入口 `matches_bucket=True`。
- Debug 构建 0 错误；Debug 自测 **1805/1805**（`(4,4,4,4)` + 4.7.x RT 断言 PASS）。
- 发布/H、真机动态验证结果待本轮后续填写。
