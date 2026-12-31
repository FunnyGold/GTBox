# Round318 证据：T5-D 2.1 受控规范化/原始键保留设计（只读，无产品改动）

日期：2026-12-31；轮次：Round318；产品/H **1.89.9**（本轮无代码/版本改动）；T5-D 2.1 设计（未启动游戏/未注入/未做作弊 UI 验收）；依据 `r417` 真实项目数据 + `r409/r412/r413` RichTextLabel 结论。

## 1. 产出
- 设计文档：`docs/计划-T5-D-受控规范化匹配设计-2026-12-31.md`。
- 数据依据（r417 H1.89.9 `godotnative --map` 三真实项目）：normalization_not_wire_exact = Justan 188 / Mobhent 180 / GoingFlat 19；from_too_long = 11/476/160；to_edge_ascii_whitespace = 36/543/1522；样例显示 Unicode 省略号 `…`（NFKC→`...`）与多行是主要 non-wire-exact 来源（GoingFlat `Skipping…`、`Incoming call…`、`Waiting for a message…` 等）。
- 方案：A（推荐 Stage1）`--preserve-raw-keys` 默认 OFF，按 raw original 分组输出（native 仍 raw-exact；`…`不自动配`...`），需 raw 冲突/线缆/≤64/控制符断言与真机回归；B native 侧规范化捕获文本（不推荐短期）；C 多行/CRLF 转义（Phase2）；D >127B 拆分/扩上限（独立设计）。
- 验收：默认 OFF 与1.89.9逐字节/统计一致；ON 时省略号 raw 可入 map且冲突/限制断言通过；真机隔离副本命中回填；无残留/APPDATA未碰。诚实口径：A不是 native 规范化，只是 raw 原样进入 map；多行/超长仍未覆盖。

## 2. 边界/状态
- 仅设计，未改 `GodotNativeMap`/CLI/native/自检；未启动游戏、未注入、未触碰 APPDATA；无产品/版本/镜像 dist 改动。
- 未push（领先5，下一节点Round325）。
