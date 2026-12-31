# Round327 证据：T5-D Phase2 D 长文本上限只读分析/设计（>127B；未实施，无代码改动）

日期：2026-12-31；轮次：Round327；产品/H **1.89.13**（源码 `17b4a2a4…`，本轮无代码/版本改动）；T5-D Phase2 D 只读分析（**未启动游戏/未注入/未做作弊 UI 验收**）；审计 `r428-t5d-phase2d-longtext-analysis`。

## 1. 结论先行
- 现有 wire 上限：from≤127B、to≤255B、64 槽；`GtMapping` 400B×64 位于 32KiB header；`GtSlot.text[512]`；1MiB shm 余 425,984B。
- H1.89.13 `godotnative --map` 默认 OFF 复算：from_too_long Justan **11**、Mobhent **476**、GoingFlat **160**（与 r417 一致）。
- 历史真实 capture（Justan r295+r412、Mobhent r293+r413、GoingFlat r294）中，有译文且 raw-exact 匹配的 **>127B 文本命中均为 0**；项目全量有译文 >127B 为 54/497/160 条，但绝大多数是当前捕获未出现的编辑器/长消息。
- 决策：本轮不扩 wire（D1 from≤255/to≤511 + SHM version4 + header 65,536 需要跨 DLL/injector/C# 升级和四桶重验证）；维持 D3（127/255 + `from_too_long`/`skipped_samples` 可见性），设置重评触发门槛。详见 `docs/计划-T5-D-Phase2D-长文本上限设计-2026-12-31.md`。

## 2. 数据（r428）
- 表：Justan segments975/map14/eligible636/from_too_long11；Mobhent 8849/1/6890/476；GoingFlat 23451/7/20103/160。`skipped_samples.from_too_long` 样例 128/203/185B、636/145/197B、213/194/267B。
- capture 扫描（排除 CR/LF）：唯一文本 103/35/8；有译文 raw-exact 匹配 17/2/7；>127B=**0/0/0**、>255B=0、>511B=0。
- 项目全量有译文：>127B 54/497/160；>255B 10/43/6；>511B 1/12/0。
- 物理估算：D1 `GtMapping=784B`、64槽=50,176B、header 65,536B、slots 65,536 起；总 655,360B ≤1MiB（余 393,216B）。`GtSlot.text[512]` 仍限制 >511B 不可覆盖。映射代码影响：bridge.cpp/injector.cpp/shm_ring.h/C# limits/StartupMapFileProblem/project_to_map.py/selftests/四桶回归；旧 DLL version3→4 fail-closed。

## 3. 决策与下一步
- 不实施 D1/D2；保持当前上限与透明统计；重评门槛（真实捕获连续两轮≥3条或单轮≥1条且用户要求 / 用户要求全量长文本覆盖）与 D1 验收清单写入设计文档 §5。
- 原项目/capture 只读未改；未启动/未注入/APPDATA未碰；无残留；r428 manifest（off stats/map + summary）；未 push（领先约4，Round335 节点）。
