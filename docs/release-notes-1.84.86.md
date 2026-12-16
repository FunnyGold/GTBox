GTBox 1.84.86

本版修复 WPF 剪贴板依赖版本冲突（新前端搜索框粘贴崩溃）。

修复
1. System.Drawing.Common 11.0.1 → 10.0.0
   - 原 11.0.1 带入 System.Private.Windows.Core/GdiPlus 11.x，与 .NET 10 WPF PresentationCore 10.x 剪贴板接口冲突，Ctrl+V 报 System.Reflection.Metadata 缺依赖/TypeLoad。
   - 降为 10.0.0 后构建 0 错，Debug 新前端 Ctrl+V 不再崩溃，输入 Nursery 可过滤到 A Nursery Tale Story（3,402 条·已译0.2%·可运行）。
2. 含之前 1.84.85 的 MV 消息窗翻译增强与 967 selftest。

验证
- 隔离 selftest 967/967 通过；Debug 真机搜索过滤截图通过。