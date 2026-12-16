GTBox 1.84.83

本版增强 MV 消息窗翻译：支持原始消息（含 \C[n]、\N[1] 等转义序列）优先匹配。

改进
1. MV 消息窗原生转义文本匹配
   - Window_Message.startMessage 包装改为：原版调用前读取 $gameMessage.allText() 原始文本做词典匹配；命中后经原版 convertEscapeCharacters + newPage 重算分页。
   - 未命中时保留已转换文本整句匹配后备。
   - 普通整句开场消息（rawHit 路径）已在真实 MV 验证显示测试译文；965 selftest 通过。

限制
- 带 \C/\N 等控制码的消息仅代码层补齐，尚无真机截图确认；MPP_MessageEX 特殊动画路径未专门验证。