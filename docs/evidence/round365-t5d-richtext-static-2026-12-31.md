# Round270 证据：T5-D 2.2 RichTextLabel 4.7.2/Justan 静态覆盖评估（只读）

日期：2026-12-31 07:0x；轮次：Round270；产品/H：**1.88.99**（`ffc942eece8b7a7a38f9059801d101472daf9d3f`，无代码改动）；非作弊 UI 验收；审计 `r365-t5d-richtext-static`（只读 `godotnative --list` + 历史 capture 统计；未启动游戏/未注入/未触碰 APPDATA）。

## 1. 桶钩子表（H 1.88.99 `gtbox-cli godotnative --list`，exit0；`list.out.txt`）
| 桶 | 样本 | 钩子 |
|---|---|---|
| `godot_4_6_0_x64` | pone.exe（4.6.0） | RichTextLabel::add_text（rva0x17c1070，19B）、RichTextLabel::append_text（0x17d88d0，19B）、RichTextLabel::set_text（0x17e1ed0，14B）、Label::set_text（0x170be30，19B） |
| `godot_4_7_2_mobhent_x64` | Mobhent.exe（4.7.2） | **仅 Label::set_text（rva0x18911d0，14B）** |
| `godot_4_4_1_goingflat_x64` | GoingFlat.exe（4.4.1） | RichTextLabel::add_text（0x16b6a60，19B）、append_text（0x16c53d0，19B）、set_text（0x16cd600，19B）、Label::set_text（0x1621f90，17B） |
| `godot_4_7_0_justan_x64` | JustanNPC_0.2.exe（4.7.0，early） | **仅 Label::set_text（rva0x188d1c0，14B）** |

## 2. 历史 capture 的 hook 类型统计（只读）
- Justan r354 live：text_captured 100 条，全部 `Label::set_text`；text_applied 14。
- pone r345：text_captured 182 条，全部 `Label::set_text`（尽管桶表有 RichTextLabel 3 钩子，本观察窗口未触发）。
- Mobhent r346：text_captured 63 条，全部 `Label::set_text`；text_applied 1。
- GoingFlat r347：text_captured 32 条，全部 `Label::set_text`；text_applied 7。
- 结论：历史窗口内四桶捕获均来自 Label 槽；pone/GoingFlat 的 RichTextLabel 槽已安装但窗口内未产生事件；**4.7.2 Mobhent 与 4.7.0 Justan 没有任何 RichTextLabel 钩子，RichTextLabel 文本不会被捕获/回填**。

## 3. 结论与下一步（T5-D 2.2）
- 现状满足 T5-D 2.2 的“评估”输入：4.7.2/Justan RichTextLabel 未覆盖（非实现缺陷隐瞒，已在 T5 计划 §2.1/§5 声明边界；本轮以工具输出+捕获统计复核）。
- 若要补齐 4.7.2 RichTextLabel：需静态反汇编/符号分析 Justan 4.7.0 与 Mobhent 4.7.2 的 RichTextLabel `add_text/append_text/set_text`（或新 helper/闭包入口），确认 ABI/参数槽与可搬迁长度；不得猜测 RVA 或直接复用旧版本入口字节。
- 新增钩子后必须：更新 `GodotNativeBuckets.Hooks`（rva/入口字节/stolen长度）+ `verify_bucket.py` 4/4 一致性 + selftest 桶表断言；固定时间戳重编；更新许可声明二进制/源码哈希；真机隔离副本验证 RichTextLabel 捕获/applied 与安全卸载；数据保护同 §1。
- 本轮未做反汇编/新钩子/重编；仅确认边界与后续 RE 任务。

## 4. 边界
- 未启动游戏/未注入/未触碰 APPDATA；无代码改动；未升版；未 push（下一节点 Round275，记录提交领先6）。
