# R107 Sunmeadow 注入后译文显示不全：根因、修复与真机证据（2026-12-25）

## 根因（两类，均实证）
1. **动态DOM节点/属性旧译文覆盖**（代码缺陷）：`RuntimeInjection.applyNode` 对已缓存节点 `orig.has(n)` 时不比较当前值，直接用旧原文重新翻译并写回；游戏复用同一文本节点写新原文时会被旧译文覆盖或卡旧；属性 `applyAttr` 无归属跟踪且 MutationObserver 未观察 attributes。修复：`translatedOwned`/`attrOwned` + observe `attributes/attributeFilter` + 首次未命中→新值更新缓存。Node vm 11/11（含动态文本/属性复用、Unlisted→Options、关闭/重开）。
2. **Sunmeadow叙事模板漏提取**（数据缺口）：真实 H1.87.74 注入后序章第一处可见英文 `...The farm looks just like I remember.` 在 `.gtbproj` 中0命中（旧字典4142）；根因 ElectronAdapter 纯文本模板分支要求同文件含HTML、首字母大写、长度≤120、无数字等；修复后只读重提取新增488 runtime候选（含该句），DeepSeek补译475条、13噪声保持未加入；真实工程更新为16,170/16,170全译（`message 12957/runtime 3213`），SHA256 `89ec0cafaff73d13cc40d8d752f529f96b79bf49262079008e428ce12ae132e1`（9,552,247B）。
3. Canvas边界：Sunmeadow 是 three.js Canvas 渲染场景+DOM对白；本轮序章文字实际在DOM `.lu-dialog__text`（逐字span）由GTBox typewriter overlay/`__gtbox_type_overlay`显示；纯canvas绘制文字（若有）仍不覆盖，未逐一遍历全部界面。

## Lead 真实CDP复验（新H1.87.75+e7494c84ede50b0fd19c84…实际为 e7494c84ede50b0fd19b0a073cbe2d95cb48d710；audit隔离数据/APPDATA）
- UIA状态：`自动读取：Sunmeadow Ranch-win32-x64.zh-CN.gtbproj · 16170/16170`；title `installed=true enabled=true hits=150/.. dictKeys=4617 title=暖阳草甸牧场`；title屏全中文（准备就绪/你的农场/早晨/感谢游玩!/继续…）。
- 真实点击继续→序章，逐句读取 `#__gtbox_type_overlay` shadow box（display block）与 `.lu-dialog__text` 原文，全部显示中文：
  - For five years, Ethan worked in the city — far from home, far from Claire, his wife. → 五年来，伊森一直在城里工作——远离家乡，远离妻子克莱尔。
  - They married just before he left... → 他们在他离家前不久结了婚。从那以后，他们的婚姻就活在手机屏幕里，和每月一次的探望中。
  - Claire stayed behind and ran Sunmeadow Ranch... → 克莱尔留了下来，独自经营晨光牧场——那是他已故父亲留给他们的一个小农场。
  - Then yesterday, the company Ethan worked for announced layoffs... → 然而昨天，伊森所在的公司宣布裁员。他的名字在名单上。
  - With one bag and his severance pay, Ethan rode the night bus home... → 伊森提着一个包，带着遣散费，坐夜班车回了家。现在天亮了。他还没告诉克莱尔。
  - **...The farm looks just like I remember. → ……农场看起来和我记忆中一模一样。**（此前未译）
  - Maybe losing that job isn't the end. Maybe it's the way home. → 也许失去那份工作并不是终点。也许，那正是回家的路。
- 通过序章后HUD DOM已全部中文（你的农场/早晨/操作/移动/奔跑/交谈/检查/进入/选择答案/旋转视角/缩放/世界地图/时段/天气/拍照模式/音乐/调试面板/隐藏操作提示等）；此前R104补的Run/Talk/Talk Examine/Bag/Save Load等均已生效。
- 截图保存 audit `r107-sunmeadow-inject-bug/lead-narrative-overlay-zh.png`（1,848,998B）；library同H1.87.75复测OCR另证中文开场与HUD（其CDP后段连接Aborted，未捕获目标overlay；由lead直接CDP捕获）。
- 证据审计目录、报告及library-r107轻证据；无真实H data/APPDATA改动；真实游戏目录仅 `.gtbproj` 从15695扩到16170（原`.gtboxpatch`保留）。
