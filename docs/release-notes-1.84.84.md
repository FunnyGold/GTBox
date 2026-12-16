GTBox 1.84.84

本版增强 MV 消息窗多行/多句台词的逐行翻译后备匹配。

改进
1. MV 消息窗 bySentences 后备
   - Window_Message.startMessage 的 raw/已转换文本匹配在整段 trEngine 未命中时，追加 bySentences 逐行/逐句查词典。
   - 只替换命中行/句，保留其他原文与分隔符；用于一条消息窗合并多条 401 续行的常见 MV 写法。

验证
- 真实 MV 普通开场消息与 \N[1] 确认消息仍显示测试译文；隔离 selftest 965/965 通过。
- 限制：多行/带 \C[n] 颜色码消息的 bySentences 命中尚无真机截图确认。