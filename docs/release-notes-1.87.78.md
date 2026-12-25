# GTBox 1.87.78 更新说明（Round110；ponytail；HUD/装饰前缀注入补全 + 运行方式弹窗可读性 + 去冗余入口）

用户试玩反馈：Sunmeadow仍有部分英文；运行方式弹窗字看不清；选中游戏后已有开始翻译却还有打开翻译中心。**本地构建安装验证；未 push/未 Release。**

## 1. Sunmeadow真实玩法残留英文定位与修复
真实安装 H1.87.77 + 真实 `.gtbproj` 16477 + 真实 app.asar，从标题页进入序章再到 HUD 实测：序章7句覆盖层全中文，但 HUD DOM 可见英文：
- `Mon · Spring 1`
- `Feed 6/0   Bag 0/10`
- `Water 0/12   I: bag · B: journal`
- `▶ Go inside the house and meet Claire.`

根因与修复：
- **动态拼接 HUD/短词组合**：星期/季节/饲料/背包/水量/快捷键等不是一条静态原文，游戏运行时拼接；整句词典查不到、英文源又无片段兜底。`RuntimeInjection.cs` 新增保守片段兜底 `translateFragments`（仅在整句/弱匹配/逐句/中文包含都未命中后；只替换≥2字母拉丁 token；HUD结构文本至少75%有效词命中才采用；非结构普通句必须全部有效token命中且≤4，否则保持原文防乱译），内置 HUD 小表（Mon..Sun→周一..周日、季节、饲料/水量/背包/日志/镐/储藏等），键帽 `I: bag · B: journal`→`I：背包 · B：日志`；新统计 `fragmentHits/fragmentWords`，不改变原hits语义。
- **前导装饰符号阻断整句匹配**：`LEAD_DECOR` 剥离并保留 `▶▸•●○◆◇✓✔…` 等前缀后递归同一词典；`▶ Go inside the house and meet Claire.`→`▶ 进屋去见克莱尔。`；新统计 `decoratedHits`。
- 真实工程补8条HUD词条（Mon–Sun→周一–周日、Feed→饲料）并保留既有语义（Water整句仍水域、Pick整句仍选择、Stash既有储物箱；仅HUD片段兜底上下文映射水量/镐/储藏），原子合并后 `.gtbproj`：**16,485/16,485全译**（runtime 3,528，Revision 4，9,773,125B，SHA-256 `62d2a24fb3273111d92b76dfa25c89c7c861f8755c1d2716f58c5d4403742981`）；原 `.gtboxpatch`保留。
- Node vm 注入回归新增装饰前缀/HUD组合两测试，**13/13 PASS**（`tools/compat-electron-sunmeadow/evidence/r110-audit/node-vm-r110.txt`）；实际读生产 `RuntimeInjection.cs`。

## 2. 提取/注入完整性量化（如实）
- 静态业务路径此前已补：`.gtbproj`从15695→16485，runtime 2738→3528。
- 仍需正视的缺口：真实 app.asar 68个 game JS 中 **约606个散文样动态模板（589唯一）**含 `${...}` 表达式/嵌套三元/`.repeat`等，目前提取器只折同文件纯 `${ident}` 常量；复杂运行时拼接句尚不能全量进入工程/匹配。这是下一阶段要做的“占位符模板模式”全链路（括号感知解析→保留占位翻译→RuntimeDictionary锚定正则捕获→注入回填），本轮未硬改，不宣称彻底解决。
- 其它边界：Canvas/WebGL自绘文字不在DOM注入；短UI模板(<4字符)/内部key噪声需白名单；逐字span仅 `.lu-dialog__text` 覆盖层有专门处理。报告：`docs/evidence/sunmeadow-residual-extract-inject-r110-2026-12-25.md`、`sunmeadow-english-audit-r110-2026-12-25.md`。

## 3. 运行方式弹窗可读性
- `RunModeDialog.cs`：明确 Microsoft YaHei 字体；窗口/控件 `TextFormattingMode=Display`、`TextRenderingMode=ClearType`、UseLayoutRounding/SnapsToDevicePixels；840×730（Min700×520）+ScrollViewer；标题26粗LineHeight36、说明14深色#3A3428 LH22、选项标题16粗#17140F、描述13.5深色#453E32 LH21、禁用原因13.5粗#A51F16；次级入口/按钮全部清晰高对比；选项行#FFF9EC纸底+粗边框Padding12,9,12,10；按钮40px/14.5粗；移除11px小字；RunMode* IDs/默认选中/禁用/Esc/确认保留。
- 报告 `docs/evidence/ui-readability-library-r110-2026-12-25.md` + `tools/compat-ui/evidence/chona-r110/`（前后截图/UIA）。

## 4. 去掉选中游戏态冗余“打开翻译中心”
- `LibrarySelectedBanner` 删除 `LibrarySelectedOpenTranslationButton`「打开翻译中心 →」和第4列，仅保留当前选中/游戏名/引擎/状态文案；卡片「开始翻译」仍是唯一进入翻译中心的主入口（UIA实测点开始翻译进入 TRANSLATION 翻译/当前游戏/进度）。旧私有事件保留未用不影响行为。

## 验证/产物
- Debug selftest（UI可读性+去按钮）：**1591/1591 PASS**（chona 17:33:50）；Node vm **13/13 PASS**。
- 最终H1.87.78安装版 selftest/UIA/聚焦、真实游戏HUD中文核验以最终归档结果为准；未签名；**未 push/未 Release**。


## 最终安装版验收补记（H1.87.78+61b747a418c823d8a9718d2b017077e0da83ba16；本地构建安装，未push/Release）
- H selftest **1594/1594 PASS**（`r110-build-1.87.78\selftest\logs\selftest-20261225-181350.log`）；CLI info读取真实Sunmeadow工程 **16485条，已译16485，待译0**；全页UIA **97/97、6/6 PASS**（`r110-uia-smoke-H18778`）；聚焦UIA **46/46 PASS**（`r110-focused-H18778`）；Node vm **13/13 PASS**；Debug1591。
- 最终安装版真实Sunmeadow注入（audit `r110-sunmeadow-english`，H1.87.78真实启动端口62847，CDP点击继续+Enter推进到HUD）实测HUD DOM 原四句英文均已中文：
  - `Mon · Spring 1` → **`周一 · 春季 1`**
  - `Feed 6/0   Bag 0/10` → **`饲料 6/0 背包 0/10`**
  - `Water 0/12   I: bag · B: journal` → **`水量 0/12 I：背包 · B：日志`**
  - `▶ Go inside the house and meet Claire.` → **`▶ 进屋去见克莱尔。`**
  - HUD可见英文仅余键位名 `WASD / Shift（轻按） / Space / Tab` 与专名；`__gtboxStats` installed=true enabled=true hits=171 attrHits=54 looked=1711。说明新片段/前缀兜底真实生效。
- 运行方式弹窗新可读性：UIA真读标题/说明/三选项/禁用原因/按钮全部完整（真实点击启动后附加运行成功）；截图 `tools/compat-ui/evidence/chona-r110/`；选中banner无“打开翻译中心”元素、卡片“开始翻译”可进入翻译中心。
- 未闭环（不粉饰）：约606散文样动态`${}`模板（589唯一）的占位符模式全链路仍未实现；复杂运行时拼接句未来仍可能漏译；Canvas/WebGL自绘文本边界仍在；Twine/嵌入等其它引擎本轮未回归；未签名未推送。
