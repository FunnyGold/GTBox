# GTBox 1.87.82 更新说明（Round114；ponytail；Electron完整化：M1接入常规提取/翻译占位保护 + M2通用Canvas2D hook）

Electron 完整化目标 `goal-d022eb30-7a1e-42fd-90f0-7ed7114f91bc` 第二增量。**本地构建安装验证；未 push / 未 Release。**

## M1：动态模板接入 ElectronAdapter 常规提取与翻译保护
- `ElectronAdapter.ScanJsUi`：在既有静态扫描后调用 `JsTemplateExtractor.Extract`，只收 `Kind="dynamic-template"`（static-folded 不重复），生成 `Kind="runtime-template"`、`Original=⟦n⟧模板`、`Translated=""` 段；稳定 Id=`el-js-tpl-dyn-<SHA256(rel)前12hex>-Start-Length`、Locator=`js-tpl-dynamic:Start:Length`；共享 seen 去重；新增保守过滤（自然空白、诊断上下文/文本/内部形状排除）。
- 真实只读 Sunmeadow `ElectronAdapter.Extract` 探针：**runtimeTemplates=196，targetMatched=196/196，missing=0，extra=0**（RanchSystem193 + Combat3），dupIds=0/dupLocators=0/非法占位=0；旧静态扫描代码路径未改（探针 static15957 vs 历史工程16485 的 -528 为存量/选项差异，不宣称静态delta0）。
- 重提取合并：现有 `MainViewModel.ExtractAsync` 按 `Original` 保留旧译文，196模板 Original 与工程一致→重提取不丢既有模板译文；旧工程无模板照常新增待译。
- 占位符翻译安全：OpenAI兼容 SystemPrompt 强化（含⟦数字⟧模板保留同编号集合、每个恰好一次）；新增 `TemplatePlaceholderGuard`；`TranslationService` 在术语恢复/控制码/清洗后只对 `runtime-template` 校验占位集合/次数/无残留括号，非法结果不写译文/不写缓存，标 `Failed=true` + 明确 Error 可重试；普通段不经过。
- 临时C#测试15/15 PASS（10 RuntimeDictionary/注入 + 5 guard 乱序允许/重复/缺失/多余/无marker拒绝）；Node旧17回归保持，Core/App编译0错。
- 未做：绕过 TranslationService 的手工编辑/导入/GamePatch/PortableText 路径未统一 guard；非OpenAI provider 靠下游校验；未加 App 级 selftest 专用模板断言；这些如实列后续。

## M2：通用 Canvas2D fillText/strokeText/measureText hook
- `RuntimeInjection.BuildScript` 在 `translateText` 完成后安装通用 Canvas2D hook；仅 **`enginePatch===false`（Electron/Twine等）** 启用；`enginePatch===true`（MV/MZ）完全不装，保留 Window_Base/Bitmap/Window_Message 补丁。
- 捕获 `CanvasRenderingContext2D.prototype` 与 `OffscreenCanvasRenderingContext2D.prototype` 的 `fillText/strokeText/measureText` 原始函数；包装内只调用捕获原函数，未命中/禁用零分配直通；命中仅替换首参文本，保留 `this`、x/y/maxWidth/其余参数、返回值、字体/颜色/对齐/基线/阴影等上下文状态；measureText 按译文测量（与 fillText 实际绘制一致）；纯数字/空串/非字符串不进翻译链；复用现有整句/模板/装饰/HUD片段链。
- 禁用后新调用直通（已绘制像素不能撤回）；重开恢复且不叠层；dispose/重注入恢复安装前原型（含已有第三方 wrapper）；半状态可清；C# `RuntimeInjectionStats`/回执新增 `canvasHookInstalled/canvasCalls/canvasHits/canvasMisses/canvasFillHits/canvasStrokeHits/canvasMeasureHits` 等（只增不改）。
- Node vm **24/24 PASS**（旧17 + M2 7项：enginePatch边界、三方法词典/参数/状态、模板与装饰前缀、禁用/重开、dispose/重注入/旧wrapper、MV/MZ边界、Offscreen/高频过滤）。
- **真实 Sunmeadow 边界**：R113 探针已证明序章/HUD `fillText=0/strokeText=0`、文字全DOM；Canvas hook对Sunmeadow可见文字无产出，真实安装版需核 `canvasHits=0/canvasCalls/canvasMeasureHits` 与 measureText 可能参与DOM/CSS布局的副作用（下一节真机验证）。WebGL位图字体/纹理文字仍不覆盖；不宣称全Electron Canvas全译。
- 报告 `docs/evidence/sunmeadow-canvas-hook-m2-r114-2026-12-25.md` + `tools/compat-electron-sunmeadow/evidence/r114-canvas-hook/`；M1集成报告 `sunmeadow-template-integration-r114-2026-12-25.md`+`r114-template-integration/`。

## 门禁
- 本地1.87.82：Node24/24、App/Core编译0错；H selftest/UIA/真实H结果见归档；未签名未推送（需新授权发布）。


## 最终安装版验收补记（H1.87.82+eea5941c93858e0acfd1745b1374c49a8c0a93ce；本地构建安装，未push/Release）
- Node vm **24/24 PASS**（旧17+M2 Canvas 7）；Core/App编译0错；H selftest **1594/1594 PASS**（`r114-build-1.87.82\selftest\logs\selftest-20261225-232026.log`）；全页UIA **97/97、6/6 PASS**（`r114-uia-smoke-H1882`）。
- 真实安装版 H1.87.82 + 隔离world启动Sunmeadow（port60952）CDP到HUD：DOM HUD全中文（`周一 · 春季 1`/`饲料 6/0 背包 0/10`/`水量 0/12 I：背包 · B：日志`/`▶ 进屋去见克莱尔。`）；`__gtboxStats()`：`installed=true enabled=true hits=171 decoratedHits=3 fragmentHits=24 templateHits=2 templateMisses=1713 looked=1711`；`canvasHookInstalled=true canvasCalls=356 canvasHits=0 canvasFillHits=0 canvasStrokeHits=0 canvasMisses=88 canvasMeasureHits=159`。
- 解读：Sunmeadow没有Canvas2D fill/stroke绘制文本（canvasHits0），但 measureText 被调用356次；hook把可译文本的测量改为译文宽度（canvasMeasureHits159），DOM HUD显示仍正确、无异常；真实Canvas2D绘制翻译由Node vm 24/24合成验证，不代表Sunmeadow Canvas实测翻译。measureText参与DOM/CSS布局的观感未做像素级前后对比，保留风险监测；若后续发现布局偏差可考虑只翻译fill/stroke或按ctx标记策略。
- M1集成：真实ElectronAdapter探针runtimeTemplates196=目标196/196；TemplatePlaceholderGuard经临时15/15测试；绕过TranslationService的手工编辑/导入未统一guard、其它Provider依赖下游校验仍是已知缺口。
- Setup96,242,305B / zip105,717,738B；H安装1.87.82；H dist仅1.87.82；镜像78–82五版；未签名未推送（需新授权发布）。
