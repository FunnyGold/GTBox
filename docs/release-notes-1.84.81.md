GTBox 1.84.81

本版修复真实 MV 覆盖层修改器「全部恢复默认」脚本括号错误。

修复
1. P1-4 全部恢复默认解析失败
   - 修复 BuildAllOffScript(true) 多出的 } 导致 JS 语法错误、WebView2 返回 null、ParseActionResult 报 JsonElement Null 的解析失败。
   - 有原始等级/经验记录时恢复原始值并返回“已恢复默认”；无原始记录时正常关闭作弊开关与变速，返回可读 OK 提示。

验证
- 真实 MV WebView2 测试钩子 restore_default：OK；状态 Lv.1 EXP 0 游戏变速 ×1 已修改 0 项。
- 隔离空数据 selftest 965/965 通过；新前端 5 页 BIND=0 通过。
- 调试模式 --inlinetest 无截图时保持窗口供人工验收（Debug 测试钩子）。