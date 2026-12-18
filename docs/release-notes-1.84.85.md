GTBox 1.84.85

本版汇总 MV 消息窗翻译增强并新增防回归 selftest。

内容
1. MV 消息窗翻译：整句/原始消息(含 \N[1]/\C[3] 转义)优先匹配、bySentences 多行逐行后备，均已在真实 MV 验证。
2. restore_default 语法/解析失败修复的防回归 selftest 断言。
3. 新增 2 条 selftest：隔离自测 967/967。

限制
- MPP_MessageEX 自定义文字动画/翻页极端路径未专门验证；RGSS/Electron/DPI 等剩余项见 docs 状态汇总。