# Round314 证据：Justan 4.7.0 RichTextLabel `set_text`/`append_text` 回填链式验证（两级映射链）

日期：2026-12-31；轮次：Round314；产品/H **1.89.8**（源码 `6a6e3286…`，本轮无产品改动）；T5-D 2.2 原生桥（非作弊 UI 验收）；审计 `r412-rt47-live-trigger/run5`（沿用 r412 目录）。

## 1. 目的与 map
- Round312 已用 `(So cold!)=>【中】好冷！` 验证 `RichTextLabel::add_text` 直接回填（run4）。本轮验证 `set_text`/`append_text` 回填：由于捕获链为 set_text→append_text→add_text、三者原文不同（set/append 为 BBCode `[color=#382f83](So cold!)`，add 为去标签 `(So cold!)`），使用两级映射链：
  - map_index15：`[color=#382f83](So cold!)=>GTB_RT_TRIGGER`
  - map_index16：`GTB_RT_TRIGGER=>【中】好冷！`
- Justan 4.7.0 隔离副本、APPDATA/LOCALAPPDATA/GTBOX_DATA_DIR 重定向；H1.89.8 + 新 native；同 run4 的 OCR 点击 Start + Enter/Space 推进序章；observe 52s。

## 2. 结果（run5）
- target PID **37700**、module_base `0x7FFBA46B0000`；exit0、elapsed 56.1s；无残留。
- capture 630：Label::set_text 354；RichTextLabel::set_text 153、append_text 69、add_text 54（RT 276）。
- **text_applied（RT）2 条**：
  1. `RichTextLabel::set_text`：`seq=307, map_index=15, applied=true, length=14, text="GTB_RT_TRIGGER"`（set_text 的原始 BBCode 命中 map15，被替换为触发词）
  2. `RichTextLabel::append_text`：`seq=309, map_index=16, applied=true, length=18, text="【中】好冷！"`（内层 append_text 收到触发词后命中 map16，替换为中文）
- 另有 Label::set_text applied 14；report **captured 630/630、applied 16/16（Label14 + RT set1 + RT append1）**、dropped_full=0、alive_after_observe=true、unload_requested=true、unload_worker_clean=true、module_unloaded=true、alive_after_unload=true。
- 结论：Justan 4.7.0 RT `set_text` 与 `append_text` 钩子的替换回填路径均实际执行成功；结合 run4 的 `add_text=>【中】好冷！`，**三钩子在 Justan 4.7.0 上均有真实 text_applied 证据**（add 直接、set/append 链式）。游戏未崩、正常安全卸载。

## 3. 边界
- set/append 是链式验证：set_text 回填的是触发词（非最终中文），最终中文由 append_text 回填；这证明两级替换均走通，但视觉最终中文并非由 set_text 直接提供。若需 set_text 直接输出中文，可另配单级 `[color=#382f83](So cold!)=>【中】好冷！`（未单独跑）。
- 仅 Justan 4.7.0；Mobhent 4.7.2 样本不使用 RichTextLabel（Round313 判定）；未触碰 APPDATA；r412 manifest 更新 100 文件；无产品改动；未push（领先13，下一节点Round315）。
