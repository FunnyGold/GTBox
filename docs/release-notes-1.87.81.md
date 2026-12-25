# GTBox 1.87.81 更新说明（Round113；ponytail；Electron 动态模板 M1：提取原型 + 运行时模板匹配回填 + Sunmeadow 196模板补译）

Electron 完整化目标 `goal-d022eb30-7a1e-42fd-90f0-7ed7114f91bc` 第一阶段。**本地构建安装验证；未 push / 未 Release。**

## 1. 动态 JS 模板提取原型（无外部依赖）
- 新增 `src/GTBox.Core/Engines/JsTemplateExtractor.cs`：轻量词法 + 括号感知模板扫描，跳过注释/字符串/regex，可靠处理嵌套 `${...}`、对象/三元/字符串，嵌套反引号模板先排除；同文件**唯一一次简单赋值**常量折叠（Q=Ethan→具体句不再产模板）；动态表达式用稳定 `⟦0⟧…⟦n⟧` 占位符；过滤 HTML/CSS/GLSL/路径/代码/诊断上下文等噪声。
- 新增 `tools/electron-template-extractor` console runner（只引用 Core；`--self-test 9/9 PASS`）。
- 真实 Sunmeadow 68 个 game JS 只读扫描：模板字面量44,305；**动态模板268候选、静态折叠16**；目标样本 `You need an axe to ⟦0⟧…`、`Cut down the ⟦0⟧…`、`No ⟦0⟧ seeds!…`、`The judges confer... ⟦0⟧! A prize of ⟦1⟧ G!`、`Feed ⟦0⟧ Bag ⟦1⟧/10⟦2⟧` 等；已知仍有少量非RanchSystem内部候选需人工复审；嵌套反引号模板274整体跳过；未改 ElectronAdapter旧静态提取（避免回归）。
- 候选/证据：`tools/compat-electron-sunmeadow/evidence/r113-template-extractor/`；报告 `docs/evidence/sunmeadow-template-extractor-r113-2026-12-25.md`。

## 2. 运行时模板匹配/回填（M1）
- `RuntimeDictionary.cs`：新增 `RuntimeTemplateRule`；`Kind="runtime-template"` 不入普通整句词典/rawMap；校验 Original/Translated 的非空、长度≤1200、占位≤8、编号集合一致/无重复/无残余⟦⟧；失败跳过计数 RejectedTemplates；`ToJsonTemplates()` 输出规则。
- `RuntimeInjection.cs`：`BuildScript(dict,...)`传模板JSON，保留旧3参默认空模板兼容；JS锚定正则（literal Escape、空白`\s+`、占位`(.{0,120}?)`允许空捕获，最长literal优先/占位少优先/原长优先；300次尝试上限+500缓存；普通整句→装饰递归→模板→逐句/中文子串/片段兜底）；译文按编号回填捕获值；捕获词仅安全查普通词典一次（如Ethan→伊森），不递归模板；未知长句/缺后半句不误吞；非法模板译文拒绝；stats.templateHits/templateMisses；禁用/重开/重注入保持R107 ownership。
- Node vm 回归 **17/17 PASS**（旧13 + 新4：axe句+Feed三占位空捕获+Ethan伊森；▶前缀/旧整句优先/未知长句不匹配；非法占位拒绝/模板不进片段兜底；禁用恢复/重开/重注入移除模板）；Core/App编译0错。报告 `docs/evidence/sunmeadow-template-runtime-m113-2026-12-25.md` + `tools/compat-electron-sunmeadow/evidence/r113-template-runtime/`。
- 说明：Twine/运行时窗口字符串3参调用保持旧行为（不传模板）；ElectronRuntimeSession/MV/自检等已传模板。

## 3. 真实 Sunmeadow 模板补译与工程更新
- 从268候选精选 **196条玩家可见动态模板**（RanchSystem193 + Combat休息3；其余内部/CSS/路径/调试候选未入库）交3个DeepSeek子代理翻译；校验196条全覆盖、0空值、每个⟦n⟧恰好一次/编号集合与输入一致；人工把Feed HUD译文改为`饲料 ⟦0⟧ 背包 ⟦1⟧/10⟦2⟧`。
- 先备份旧工程到audit；以 `Kind="runtime-template"` 原子合并196段到真实 `Sunmeadow Ranch-win32-x64.zh-CN.gtbproj`：**16,681 条全译**（message12957/runtime3528/runtime-template196），Revision6，9,894,981B，SHA-256 `33318cc72025b03ab938907d954238bf7b041a8d5b3598b97de101612436eb82`；原 `.gtboxpatch`保留。
- 真实验证计划：CLI info 16681/16681；H安装版实际注入 title/序章/HUD；模板匹配应优先于HUD片段兜底（Feed行由模板出中文）；如真实H未触发某模板则用Node/C#回执+字典规则计数佐证，不夸大。

## 4. M2前置探针（已归档）
- 真实Sunmeadow direct launch：序章/HUD的 `fillText=0/strokeText=0`，可见文本全在DOM，2D canvas只画像素/UI图形；measureText只量DOM文字。→对Sunmeadow Canvas2D hook无用，主缺口动态模板/DOM；Canvas2D通用hook留给其它Electron游戏。报告 `docs/evidence/sunmeadow-canvas-probe-r113-2026-12-25.md`。
- 目标设计：`docs/设计-Electron完整提取注入-目标2026-12-25.md`。

## 门禁/边界
- 静态提取原型/运行时模板已实现，但**尚未把新 JsTemplateExtractor 接入 ElectronAdapter常规提取流程/翻译UI**（当前通过原型runner+手工校验+合并工程验证技术路线）；Template规则仅Electron/MV路径传参；嵌套反引号模板仍跳过；捕获多词（如chop down the old oak）仅当精确词典有译名才翻译，否则保留原文；ReDoS/长文本性能仅基本限制未完整分析。
- 本地上限UIA/selftest/真实H结果见归档；未签名；未push/Release。


## 最终安装版验收补记（H1.87.81+c8c3e8dba0936d52f15409575f80db5fbdfc4675；本地构建安装，未push/Release）
- Node vm **17/17 PASS**；Core/App编译0错；H selftest **1594/1594 PASS**（`r113-build-1.87.81\selftest\logs\selftest-20261225-221430.log`）；全页UIA **97/97、6/6 PASS**（`r113-uia-smoke-H1881`）；CLI info真实工程 **16681条全译16681，待译0**。
- 真实安装版 H1.87.81 + 隔离audit world启动Sunmeadow（RunMode→启动游戏后附加，port51682）CDP真实点击继续+Enter到HUD：DOM HUD全中文 `周一 · 春季 1`、`饲料 6/0 背包 0/10`、`水量 0/12 I：背包 · B：日志`、`▶ 进屋去见克莱尔。`；`__gtboxStats()`：`installed=true enabled=true hits=172 decoratedHits=1 fragmentHits=21 templateHits=1 templateMisses=1626 looked=1705` → Feed 动态模板真实命中（模板译文人工优化后输出饲料/背包），其余HUD由装饰/片段/整句路径；工程16681/16681（runtime-template196）。
- 真实工程最终备份/版本：旧工程备份audit `r113-template-extractor\project-before-templates.gtbproj`（Rev4 SHA62d2a24…2981）；新工程16,681段全译，runtime-template196，Revision6，9,894,981B，SHA256 `33318cc72025b03ab938907d954238bf7b041a8d5b3598b97de101612436eb82`；原`.gtboxpatch`保留。
- 已知未闭环：JsTemplateExtractor尚未接入ElectronAdapter常规提取/翻译UI管线（当前原型runner+人工校验+合并）；268候选含非RanchSystem内部噪声，仅选196入库；嵌套反引号274跳过；捕获多词未精确词典则保留原文；模板统计templateMisses对每次未命中累加较大仅诊断；M2通用Canvas2D hook/M3漏译诊断仍待做。
- Setup 96,234,605B / zip 105,704,558B；H安装1.87.81；H dist仅1.87.81；镜像77–81五版；未签名未推送（需新授权发布）。
