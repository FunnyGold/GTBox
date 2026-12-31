# Round312 证据：Justan 4.7.0 RichTextLabel 钩子真机动态闭环——276 次捕获 + add_text 回填 `【中】好冷！`

日期：2026-12-31；轮次：Round312；产品/H **1.89.8**（源码 `6a6e3286d2598e486c258b846cd77e9f088d280a`，本轮无产品改动）；T5-D 2.2 原生桥 RichTextLabel（非作弊 UI 验收）；审计 `r412-rt47-live-trigger`。

## 1. 方法
- 使用 H1.89.8 `gtbox-cli.exe godotnative --run` + 新 native（injector `BE15C426…38B8` / DLL `B7C37CA4…046A`），Justan 4.7.0 隔离副本，APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 重定向，map 旧14条（run4 追加 `(So cold!)=>【中】好冷！` 为第15条）。
- 用 Win32 `EnumWindows(pid)` 定位目标游戏窗口（class `Engine`），`SetForegroundWindow` 后核验 `GetForegroundWindow()==hwnd`，窗口截图+OCR 定位 `Start` 并真实点击，再按 Enter/Space 推进序章约 28 步；`observe-ms` run3=75000、run4=52000。

## 2. 尝试与踩坑（保留失败记录）
- run1：未置前/直接屏幕坐标点击，OCR 采到桌面其他窗口文本（非游戏 UI），未触发 RT；游戏仍正常 exit0/captured100/applied14（Label only）。已归档 `state-artifacts-run1`。
- run2（`run2-failedcoord`）：置前后 OCR 标题正确（`JustanNPC ... Start Load Gallery Options Exit ver 0.2`），但点击误用窗口内相对坐标（未加窗口 left/top），点到游戏窗口外，未触发 RT；exit0/captured100/applied14。教训：OCR 框为截图内相对坐标，必须加窗口屏幕原点。
- run3：修正坐标后成功进入游戏：`click Start at (1258.5,372)`（窗口 rect 440,221..1480,836）、点击后仍为游戏前台；OCR 出现 `Do you want to skip the prologue? (not recommended)`、序章对白/浴室场景；RT47 三钩子大量触发。

## 3. run3 结果（旧14条map，纯捕获）
- target PID **31992**、module_base `0x7FFBA9720000`；exit0、elapsed 79.2s。
- capture 事件 630：Label::set_text **354**；**RichTextLabel::set_text 153**、**append_text 69**、**add_text 54**（RT 合计 **276**）；RT 非空 **149** 条、唯一非空 **44** 个。
- 非空样例：`Do you want to skip the prologue? (not recommended)`（set/append/add 各1）、`A bright white light falls across…`（174B）、`[color=#382f83](So cold!)`（set/append）与 `(So cold!)`（add_text 去BBCode原文）、`Bzzz. Bzzz.`、`Noah! Hey, Noah!` 等。
- text_applied：仅 Label::set_text 14；RT applied **0**（map 不含 RT 原文）。
- hook_stats：`justan_label_set_text_calls=354`、`justan_rt_set_calls=153`、`justan_rt_append_calls=69`、`justan_rt_add_calls=54`。
- report：captured 630/630、applied 14/14（Label）、dropped_full=0、alive_after_observe=true、unload_requested=true、unload_worker_clean=true、module_unloaded=true、alive_after_unload=true；无残留。

## 4. run4 结果（map 第15条 `(So cold!)=>【中】好冷！`，捕获+回填）
- target PID **35872**、module_base `0x7FFB9EAE0000`；exit0、elapsed 56.2s。
- capture 与 run3 一致：Label 354、RT set_text 153/append_text 69/add_text 54；RT 非空 149 唯一44。
- **text_applied：`RichTextLabel::add_text` 1 条**：`seq=309, map_index=14, applied=true, length=18, text="【中】好冷！"`（源 `(So cold!)` 10B；set_text 原文带 BBCode `[color=#382f83](So cold!)` 未命中，add_text 原始文本命中并回填）。
- report：captured 630/630、**applied 15/15（Label 14 + RichTextLabel 1）**、dropped_full=0、三卸载 true、无残留。
- 结论：Justan 4.7.0 的 `RichTextLabel::set_text/add_text/append_text` 三个 4.7.x 候选入口在真实游戏序章流程中全部被调用，非空文本读取正常、游戏未崩、add_text 真实回填成功并安全卸载——**ABI/跳板/捕获/回填闭环成立**。

## 5. 数据/边界
- `r412` 保留 run1/run2-failedcoord/run3/run4 的输出、截图、脚本与 `state-artifacts*`；`live-result-summary.json` 汇总 run3/run4；`work/appdata/localappdata/gtbox-data/LocalLow` 已清理；真实 APPDATA 最新写入仍 2026-12-30 17:55；无残留；manifest 79 文件。
- **Mobhent 4.7.2 仍未触发**：H1.89.8 动态基线（Round311 r411）30s 内 RT47 三方法计数 0；本轮仅完成 Justan。下轮可对 Mobhent 做同类 OCR/点击触发（或证明样本流程不调用 RichTextLabel）。
- run4 仅验证了 add_text 回填（set_text/append_text 因 BBCode 前缀未命中同一 map）；RT 的 set_text/append_text 回填仍需对应原文 map 验证。
- 本轮无产品/版本改动；未push（领先11，下一节点 Round315）。
