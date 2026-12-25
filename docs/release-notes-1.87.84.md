# GTBox 1.87.84 更新说明（Round116；ponytail；Electron完整化：直接写入路径占位guard + M3导出真机闭环 + 真实Chromium Canvas2D验证）

Electron 完整化目标 `goal-d022eb30-7a1e-42fd-90f0-7ed7114f91bc` 收尾验证增量。**本地构建安装验证；未 push / 未 Release。**

## M1 占位 guard：剩余直接写入路径即时拒绝
- **FindReplace 批量替换**：实测正常 Preview 已把⟦n⟧当受保护控制码（改/删/插入都会CanApply=false）；仍加集中防线：`FindReplaceEngine.Apply`写内存前校验targets，任一 runtime-template After非法→整批不应用（所有旧值/普通段不动、不产batch），`FindReplaceApplyResult.RejectedTemplates`计数，Error“查找替换被拒绝：N条…”，VM失败分支`Ui.Error(msg)`明确弹出；普通段无⟦⟧照常。
- **GamePatch**：`ApplyToProject`写任何 segment 前守卫 plan.Changes，任一 runtime-template NewTranslated非法→整批不应用/不保存，新增`RejectedTemplates`，Saved=false，Summary明确“补丁导入被拒绝：N条…已保留全部原译文、未改动项目”+Log；普通照旧。
- **AssetPack**：只读确认导入仅 Glossary/TM，不写 project.Segments Translated→无需改；最终 Store 防线兜底。
- **CLI import**：仍走 PortableText（R115拒绝非法）；本轮若 `res.Rejected>0`，打印Summary后stderr明确错误并返回 **exit 2**（原0）；普通/合法不变。
- `SelfTest.TemplateGuard` 新增3条R116（正常Preview保护CanApply=0；强制非法Apply整批拒绝Rejected=1/两段旧值保留；普通Apply成功）。**Debug全新隔离 selftest 1614/1614 PASS**（App编译0错）。报告 `template-guard-paths-r116-2026-12-26.md` + 证据`r116-direct-paths/`。

## M3 真机闭环：Overlay「导出漏译诊断」真实点击落盘
- 真实安装版 H1.87.83（含R115 M3代码；R116未改M3）→隔离Sunmeadow→真实运行方式附加→HUD→打开[GT]覆盖层→点“状态”页：
  - 实际UIA发现状态页文本高1216，把实现动tile推到窗口可视区下方（rect=1330,1576，窗口底735）；真实向下滚轮20步后才露出 tile（rect=1330,666），真实点击后628ms生成文件；**不是全0/假JSON**。
  - 落盘 `r116-export-diag/work/data/diagnostics/b07ed42e5377222ebb25b98a418a035c-miss-20261226-020138-881.json`，2415B，SHA256 `BC4FC636C9F6F5BFD1D6F4DBE8EA328E2BA3BD548702E1368526644A16673CCE`。
  - JSON：version1, statsAvailable=true, statsCapturedAt=02:01:38.880, time=02:01:38.881, dictEntries4975, templateRules260, rejectedTemplates[], **missTotal95**, **topMisses8条**（counts合计95：WASD17/Space17/Tab17/Esc16/Shift13/17:12 Golden Hour11/Hold2/to skip2），note317字边界说明；点击时实时stats hits163/nodes961/looked1771（早先title时0/44）→确证导出前重读真实页面stats不是旧缓存。
  - 真实Toast+状态页日志显示同一路径；应用落盘日志无导出行（overlay会话日志）；真实r110 settings/library/hash与真实.gtbproj/.gtboxpatch前后一致未改；audit进程清零。
  - **实际发现的小UI问题（未在R116改，记录下轮）**：状态页内容过高，导出tile在默认窗口下方需用户滚动才能看到；可考虑把导出按钮放入更显眼位置/调整状态页布局，但滚动可达且功能通过。
  - 报告 `export-miss-diagnostics-verify-r116-2026-12-26.md` + 轻证据 `r116-export-diag/`。

## M2 真实 Chromium/Edge Canvas2D 像素验证
- 真实 Microsoft Edge **159.0.4402.78** `--headless=new` + CDP：`Page.addScriptToEvaluateOnNewDocument`加载原生prelude+真实 `RuntimeInjection.BuildScript`（从HEAD的RuntimeInjection.cs/RuntimeDictionary.cs链接编译生成，53,598B UTF-8，SHA256 `a5e76860…a3566`；5词条+2模板，rejected0）再 `Page.navigate` 到本地test.html；页面首脚本即 installed/canvasHookInstalled/protoPatched三方法wrapper；**18/18 checks true**，console/exception/log均0。
- 真实Canvas2D rAF多帧：
  - 初始29帧 fill=145/stroke=29/measure=29/canvasHits=174/calls=232/misses29（唯一未知Zyx42）；禁用前hits270/calls360；禁用后到64帧hits仍270/calls512/enabled=false；重开→93帧fill315/stroke63/measure63/hits378/calls744，wrapper未叠层。
  - measureText探针：hook('Options')=56.0 == 原生中文“选项”=56.0 ≠ 原生英文96.49609375。
- **真实像素**（Pillow外部解码）：启用态CDP截图与原生函数直绘的中文期望画布逐像素 **0 diff / 560,000**（最大通道差0，PNG SHA相同）；相对原生英文基线 **26,775像素不同(4.78125%)**；禁用后截图与原生英文基线 **0 diff**；重开后与中文期望再次 **0 diff** 且与首次启用截图SHA相同。Options/开始游戏描边/模板句/Meet Ethan/Ethan/Rain/宽度条分别有像素改变，未知Zyx42区域0改变。
- **Windows OCR**：启用态真实截图 zh-Hans-CN 读出“选项 / 开始游戏 / 种下了3个萝卜。记得每天浇水！/ 在河边见伊森。伊森 /（今天下雨，会替它们浇水。）/ Zyx42”；en-US同图只读到“zyx42”；禁用态zh OCR读回英文Options/Planted 3 turnip…、en-US读完整英文（描边Start漏s）。像素与OCR双证真实Canvas2D绘制中文，不是仅mock原函数参数。
- 观察（非bug未改产品）：RuntimeDictionary.Normalize对模板译文NFKC把全角“！”规范为ASCII“!”；真实输出及期望/OCR均验证。
- 边界：只证明真实Edge/Chromium Canvas2D主线程页面（1000×560、DPR1、Arial+中文回退、file://、5词条+2模板、93帧）；未跑真实Electron Canvas2D游戏/Out of process OffscreenCanvas/WebGL/高DPI/长期性能；Sunmeadow R113/R114仍证明无fill/stroke（文字在DOM）。报告 `canvas2d-real-browser-verify-r116-2026-12-26.md` + `r116-canvas-browser/` 轻证据（test.html/驱动/run.json/pixel-analysis/截图OCR）。

## 门禁/边界
- R116：Debug全新隔离1614/1614；App编译0错；Node32/32保持；H安装版selftest/UIA/最终构建见补记；未签名未推送（需新授权）。
- 当前仍存：Overlay状态页导出tile位置偏低（滚动可达）；WebGL/纹理/位图字体不覆盖；真实Electron Canvas2D游戏未真机；Sunmeadow measureText布局副作用未像素级对比；嵌套模板138条跳过/1旧模板缺重提；全量其它引擎未回归。


## 最终安装版验收补记（H1.87.84+2a4ad0e7b0f47fced0b2f08924789946f8fee783；本地构建安装，未push/Release）
- 验证：Debug全新隔离 selftest **1614/1614 PASS**（R116新增3项全过）；Node **32/32 PASS**；Core/App编译0错；H1.87.84 selftest **1613/1613 PASS**（`r116-build-1.87.84\selftest\logs\selftest-20261226-021601.log`）；全页UIA **97/97、6/6 PASS**（`r116-uia-smoke-H1884`）；CLI info真实工程 **16788/16788全译，0待译**。
- 真实按钮导出验证基于H1.87.83（RuntimeInjection/M3代码与1.87.84相同；1.87.84只改guard直接路径与测试/版本）：真实点击落盘2415B JSON、missTotal95/topMisses8来源分类、重读实时stats；详见export报告。真实Edge159 Canvas2D验证基于HEAD R115 RuntimeInjection/RuntimeDictionary（R116未改RuntimeInjection）：18/18 checks、真实像素0diff/OCR中文/禁用还原英文；详见canvas报告。R116未重新实点导出/重跑Edge（代码未变），不冒充重复实测。
- 仍未闭环/边界（诚实）：Overlay状态页导出tile默认位于窗口下方需滚动（功能可达，UX可后续优化）；WebGL纹理/位图字体/字形几何不覆盖；真实Electron Canvas2D游戏未真机（真实Edge Chromium Canvas2D已验证）；Sunmeadow measureText布局副作用未像素级对比；嵌套模板138条外层跳过/1条旧模板不再重提但工程保留；GamePatch即时拒绝已加但未单独App selftest（core守卫+编译+报告）；其它引擎未全量回归。
- Setup96,275,046B / zip105,751,009B；H安装1.87.84；H dist仅1.87.84；镜像80–84五版；未签名未推送（需新授权发布）。
