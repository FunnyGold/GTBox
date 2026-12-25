# R108 相似问题审计：提取不完全 / 注入后翻译不完全（2026-12-25）

## 已证实并修复
1. **动态 DOM 节点/属性复用旧缓存**（R107已修；R108复核）：text node 归属翻译、属性归属、MutationObserver attributes/attributeFilter；Node vm 11/11。
2. **Electron 纯叙事模板漏提取**：
   - 第一轮（R107）：省略号开头/长句/数字/含撇号等；+488 runtime候选→补译475条→工程16170全译。
   - 第二轮（R108）：带 `*`/括号/引号旁白、`\'`/`\"`转义、正文中 `/`与`:`（如 URL）；再+322 runtime候选→补译307条→工程 **16477/16477**全译（runtime3520，Revision3，SHA256 b845640b78d88995a3a8ea5b04e9a45a92cc8e7fc3107e336f8f3b2d9ae7c95d）。
   - 真实游戏验证：R107 H1.87.75 CDP序章逐句（含`...The farm looks just like I remember.`→`……农场看起来和我记忆中一模一样。`）与HUD中文；R108工程保留该句并追加引号/动作旁白译文。
3. **附加运行不启动**：改为已有实例优先附加，无实例回退GTBox正常启动注入；真实Debug H自动拉起Sunmeadow并显示[GT]工具栏。
4. **悬浮按钮置顶**：外部topmost不设Owner + SetWindowPos HWND_TOPMOST + 周期重断言；真机exStyle 0x80008、owner=0、切前台后仍TOPMOST。

## 残余（未声称已解决）
- 静态提取无法解析含 `${...}` 动态表达式/链式字符串拼接后的运行时最终句子：Sunmeadow `_say` 仍有约20个动态模板、少量带变量/嵌套引号的片段；本轮序章可玩画面未再遇到这些句子的实际英文残留，但未全流程通关穷尽。
- Canvas/WebGL 自绘文字不在DOM注入范围（Sunmeadow序章/HUD文字在DOM层；纯canvas未全量覆盖）。
- 提取结果仍有字体/CSS/编辑器内部说明、和弦名等噪声候选（本轮多轮过滤后仍保留少量；DeepSeek将明显噪声原样保留，未加入工程）。
- 真实已有带端口Electron实例PID不变的adopt路径本轮未重跑（代码未改，沿用既有验证）；无端口但已有普通Sunmeadow实例时回退GTBox启动受Electron单实例限制未真机；RunInJapanese由GTBox启动Electron未真机；内嵌WpfHost/overlay真实回归本轮未重跑（selftest通过，代码路径保留）。
- 其它引擎（Godot 4.5二进制、纯Canvas等）既有能力边界未新增突破；本轮未对全部已存游戏逐一一通关验收。
