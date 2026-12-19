# GTBox 1.85.39 更新说明

本版接回术语表页被新主界面丢掉的候选区与质量工具。

## 术语候选区（“扫描名词…”结果）
- “扫描名词…”后不再只显示状态栏数字：术语表出现候选面板，显示 `候选：N 个`、每个候选的术语/类型/出现次数/原因、**可编辑译文**与“加入”按钮。
- 支持“全部加入”（会确认）、“清空”、逐条加入；“只列常见词（次数≥2）”可切换阈值。
- 已填译文的候选启用，未填译文先停用；加入后按当前页签归入“本游戏术语”或“通用术语”，并保存。
- 真实隔离库验证：扫描得到 **40 个候选**、40 个可编辑译文输入框/加入按钮；点击第一条“加入”后“本游戏术语（1）”、状态“已加入”，`glossary.json` 新增该候选（`Origin=候选`，无译文时 `Enabled=false`）。

## 术语质量工具入口恢复
术语表“术语工具”行新增/可见：
- **强制覆盖：开/关**（`ToggleGlossaryEnforceCommand`，现有 `GlossaryEnforceText`）
- **术语表体检**（`AuditGlossaryCommand`）
- **按术语重译…**（`RetranslateByGlossaryCommand`）
- **重译未落实…**（`RetranslateUnfulfilledCommand`）
- **合并清理**（`CleanupGlossaryCommand`）
- **撤销清理**（`UndoCleanupGlossaryCommand`）
- 保留翻译术语/保存/导入导出/冲突检查/替换旧译法/撤销替换等原有按钮。

## 验证
- Debug 构建 0 错误；完整 selftest **1371 / 1371 PASS**。
- 真实 Debug UI（隔离 H 数据副本，术语表页）：工具按钮全部可见且位于窗口内；“重译未落实…/撤销清理”在无对应上下文时正确禁用；候选面板显示 40 条候选，实际点击加入生效。
- 截图：`docs/evidence/glossary-tools-wired.png`、`docs/evidence/glossary-candidates-wired.png`。

## 说明
- 只接线已有 VM 命令/属性与候选显示，不改翻译/术语持久化/翻译服务实现；不推送 GitHub、不发 Release。
