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
- 发布：`publish.ps1 -Version 1.89.8` exit0，commit `6a6e3286d2598e486c258b846cd77e9f088d280a`（sourceTreeClean=True）；zip `dist\GTBox-1.89.8-win-x64.zip` **112,932,694B** SHA `127C040DA3E8048EF0E82A4DC7829E5E5E86555FD34A07966706CC9685665C33`；`build_setup.ps1` exit0，`dist\GTBox-1.89.8-Setup.exe` **100,632,050B** SHA `8D54A06534C468131A2E8A5D7A358BDBE736DA5370420BABB19FCA0F1575DED6`。
- H：静默安装 exit0，`1.89.8+6a6e3286d2598e486c258b846cd77e9f088d280a`；H 自测 **1804/1804**；H GTBox.exe 74,702,543B SHA `2F9B0D7F…C5AE`，gtbox-cli.exe 76,556,194B SHA `8F1258C0…61C7`，build-info sourceTreeClean=true。
- 动态 `r411`（H1.89.8 CLI + 新 native，隔离副本/APPDATA 重定向，30s）：Justan 4.7.0 early exit0 elapsed37.7s/target PID8356/module_base0x7FFBA9720000/`hooks_installed` 含 rich_add0x1965880、rich_set0x1970470、rich_append0x19664d0、`hooks_skipped=[]`/Label calls100/captured100 applied14/三卸载true；Mobhent 4.7.2 suspended exit0 elapsed40.6s/target PID36248/rich_add0x1969900、rich_set0x1974550、rich_append0x196a550/`hooks_skipped=[]`/Label calls117/captured117 applied1/三卸载true；无残留。
- **边界**：两桶 30s 基线内 RT47 三方法调用计数均为 0——只证明新入口字节通过安装校验、DLL/钩子安装未崩、原 Label 捕获回填链路正常、安全卸载正常；**未取得 RichTextLabel 捕获/回填（applied）命中证据，4.7.x set_text 新 ABI（stolen16/r8/r9/test）未被运行时触发验证**；需后续实际 RichTextLabel 场景或受控合成样本验证。完整证据见 `docs/evidence/round410-t5d-richtext-hooks-4.7x-1.89.8-2026-12-31.md`。

## 后续真机补充（Round312，2026-12-31）
- Justan 4.7.0 通过真实 UI 点击 Start + 序章推进触发 RichTextLabel 三钩子：`set_text`153/`append_text`69/`add_text`54（RT合计276、非空149/唯一44）；追加 map `(So cold!)=>【中】好冷！` 后 `text_applied RichTextLabel::add_text` 1条（map_index14、length18、【中】好冷！），report captured630/applied15、drop0、三卸载true。Mobhent 4.7.2 仍未触发（基线RT0）。详见 `docs/evidence/round412-t5d-richtext-live-justan-2026-12-31.md`。

## 后续真机补充（Round313，2026-12-31）
- Mobhent 4.7.2 经 7 轮真实 UI 尝试（年龄门/锁屏/教程Skip/手机CHAT/Notes）RT47 调用仍为 0；静态扫描其 exe 中 RichTextLabel 94 处全为引擎内建（Justan exe 同为 94 处引擎内建，但 Justan PCK 另有 15 处游戏引用）。判定 Mobhent 样本不使用 RichTextLabel，RT 钩子安全休眠；详见 `docs/evidence/round413-t5d-richtext-live-mobhent-2026-12-31.md`。

## 后续真机补充（Round314，2026-12-31）
- Justan 4.7.0 两级映射链验证 RT `set_text`/`append_text` 回填：set_text→`GTB_RT_TRIGGER`（map15）、append_text→`【中】好冷！`（map16）；report captured630/applied16、drop0、三卸载true。结合 run4 的 add_text 直接回填，三钩子均有真实 applied 证据。详见 `docs/evidence/round414-t5d-richtext-set-append-applied-2026-12-31.md`。

## 推送状态（Round315）
- 已随 Round315 从 E 镜像推送 GitHub main（`04ce09e3..7a2e23d0`，13提交；远端 main `7a2e23d0d0052449d187c7d3b2719709fae49ef2`）；1.89.6/1.89.7/1.89.8 首次上 GitHub；未 Release/tag/签名。
