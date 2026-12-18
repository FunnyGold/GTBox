GTBox 1.84.87

本版修复新前端注入运行后 MV 标题菜单首屏不刷新译文。

修复
1. RuntimeInjection.refreshScene 补充刷新标题命令窗/选择窗
   - 新前端注入发生在标题已绘制后，原 refreshScene 只刷消息窗/金币窗。
   - 增加对 sc._commandWindow / sc._choiceWindow 的 refresh()，标题首屏立即显示测试译文。
   - 真实新前端→注入运行→真实MV宿主标题首屏显示【GTBOX译文】开始新故事/继续冒险；967 selftest通过。

包含
- 1.84.86 的剪贴板依赖修复（System.Drawing.Common 10.0.0）与967 selftest。