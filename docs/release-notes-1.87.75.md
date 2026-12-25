# GTBox 1.87.75 更新说明（Round107；ponytail；修复 Sunmeadow 注入后译文显示不全）

用户试玩反馈：Sunmeadow Ranch 注入后无法完全显示译文。真实安装 H1.87.74 + 真实游戏 `.gtbproj` 复现并定位两类确定缺陷，已修复并真机验证：

## 1. 运行时 DOM 动态节点/属性旧译文缓存 bug
- `RuntimeInjection.cs` 新增 `translatedOwned`/`attrOwned` 归属追踪：只有节点/属性当前值仍等于我们上次写入的译文时才归 GTBox 所有；游戏复用同一文本节点或属性写入新原文/未知英文时，先释放旧 `orig`/缓存，再按当前内容翻译，不再被旧译文覆盖/卡死。
- MutationObserver 新增 `attributes:true, attributeFilter:['title','aria-label','placeholder','alt']` 并处理 attributes 变更；修复首次未收录属性改成可译新值仍拿旧未命中缓存的问题；关闭只还原仍归属我们的节点/属性。
- 新增 Node vm 回归（`tools/runtime-injection-p0-tests/run-injection-js-tests.mjs`）：动态文本节点 Start→Options→Unlisted→Hello、动态 title 属性 Options→Start Game→Unlisted attr→Options→关闭/重开；全部 **11/11 PASS**。

## 2. Electron JS 纯叙事模板漏提取 → 项目未收录整句
- 真实复现最早漏译：`...The farm looks just like I remember.` 在 DOM 可见、`#__gtbox_type_overlay` 无译文；原 `.gtbproj` 精确搜索 **0 命中**（已提取字典4142不含），不是已有译文未替换。
- 根因 `ElectronAdapter.ExtractTemplateUiTexts` 纯文本模板分支：依赖同文件含 HTML、拒绝前导省略号/小写开头/长于120/含数字，导致大量 `_say` 叙事模板漏提取。
- 修复：纯文本模板不再依赖 HTML 存在；去前导标点（`.`/`…`/引号等）后按 `LooksProse`/标题标签判断，允许长句与数字；要求首字母大写、排除 CSS 选择器/驼峰标识符和日文/中文内置变体，减少噪声。真实只读重提取 runtime 候选 +488（含 `...The farm looks just like I remember.`）。
- 用 3 个 DeepSeek 子代理补译 488 候选：**475 条有效新译文**（13 条字体/CSS/和弦噪声保持原样未加入）合并到真实 `Sunmeadow Ranch-win32-x64.zh-CN.gtbproj`：**15,695 → 16,170 段全译**（runtime 3,213），Revision→2，SHA-256 `89ec0cafaff73d13cc40d8d752f529f96b79bf49262079008e428ce12ae132e1`（9,552,247B）；原 `.gtboxpatch` 保留不动。
- 修复后真实 H1.87.75 注入：`dictKeys=4617`（旧4142+475）；实际推进序章，`#__gtbox_type_overlay` 覆盖层逐句显示中文：
  - `五年来，伊森一直在城里工作——远离家乡，远离妻子克莱尔。`
  - `他们在他离家前不久结了婚。从那以后，他们的婚姻就活在手机屏幕里，和每月一次的探望中。`
  - `克莱尔留了下来，独自经营晨光牧场——那是他已故父亲留给他们的一个小农场。`
  - `然而昨天，伊森所在的公司宣布裁员。他的名字在名单上。`
  - `伊森提着一个包，带着遣散费，坐夜班车回了家。现在天亮了。他还没告诉克莱尔。`
  - `……农场看起来和我记忆中一模一样。`（原 `...The farm looks just like I remember.`）
  - `也许失去那份工作并不是终点。也许，那正是回家的路。`
  - 进入 HUD 后 DOM/OCR 中文：`暖阳草甸牧场 / 你的农场 / 早晨 / 操作 / 移动 / 奔跑 / 交谈 / 检查 / 进入 / 选择答案 / 旋转视角 / 缩放 / 世界地图 / 保存/读取 / 日历 / 狩猎图鉴 / 拍照模式 / 音乐 / 调试面板 / 隐藏操作提示` 等。
- 证据：本文件+`sunmeadow-inject-r107-fix-2026-12-25.md`；library报告`sunmeadow-inject-incomplete-r107-2026-12-25.md`；audit `r107-sunmeadow-inject-bug`（lead narrative screenshot `lead-narrative-overlay-zh.png`, `lead-cdp-now.png`）；轻证据`tools/compat-electron-sunmeadow/evidence/library-r107`、test harness。

## 构建/门禁
- 代码 `e7494c84ede50b0fd19b0a073cbe2d95cb48d710`；H1.87.75 `prod 1.87.75+e7494c84…`；H selftest **1593/1593 PASS**（`r107-build-1.87.75b\selftest\logs\selftest-20261225-122358.log`）；H UIA **97/97、6/6 PASS**（`r107-uia-smoke-H18775`）；聚焦 **46/46 PASS**（`r107-focused-H18775`）；Node注入回归 **11/11**；Setup **96,162,133B**/zip **105,597,193B**；H dist同步清理旧版本，镜像保留 **71–75五版**。未push/Release/签名。

## 已知边界（如实）
- 直接 canvas/WebGL 绘制文字仍不受 Electron DOM 注入覆盖；Sunmeadow 序章对白/标题/HUD 的文字在DOM/overlay层（本轮实测可见），未逐一遍历所有菜单/场景。
- 模板含动态 `${...}` 的极少数句子可能因静态提取无法还原具体变量而仍不命中（本轮序章可见句均有译文；未全量验证所有20个动态模板）。
- 字体/CSS/日志等候选提取噪声需后续进一步收紧；不影响本轮已显示译文。
- 游戏运行时间过长偶发 Electron 网络/GPU进程崩溃（库测试遇到）与修复无关，未归因/未修复。
