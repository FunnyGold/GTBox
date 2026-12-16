GTBox 1.84.82

本版修复真实 MV 消息窗逐字绘制时运行时翻译不生效的问题。

新增/修复
1. P1-5 MV 消息窗翻译注入
   - RuntimeInjection 新增 Window_Message.prototype.startMessage 包装：原版初始化后，将 _textState.text 整段交给运行时词典翻译。
   - 后续逐字符绘制/文字动画仍由原版 processNormalCharacter/Bitmap 路径处理，消息窗能显示整句译文。
   - 新增 messageWrapped/messageHits 观测，disable 时恢复原 startMessage。
   - 真实 MV A Nursery Tale Story 验证：标题菜单测试译文与开场消息【GTBOX译文】请告诉主角的名字。均真实显示。

验证
- 真实 MV 自动宿主：fetch 词典 4 条，注入 ok；标题/开场消息测试译文截图通过。
- 隔离空数据 selftest 965/965 通过；新前端 5 页 BIND=0 通过。

限制
- 精确匹配 startMessage 后整段文本；含转义控制序列的消息尚未适配；MPP_MessageEX 特殊文字动画路径未专门验证。