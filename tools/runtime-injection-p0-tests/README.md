# P0-3 运行时注入回归（合成环境）

本目录只做离线回归，不启动真实游戏、不读写 H 盘游戏/存档，也不构建 App 工程。

- `run-injection-js-tests.mjs`
  - 直接从 `src/GTBox.Core/Runtime/RuntimeInjection.cs` 的 `BuildScript` 模板截取生产 JS（替换词典占位符），在 Node `vm` 中执行。
  - mock `window` / `document` / `Window_Base` / `Bitmap` / `Window_Message` / `SceneManager` / 定时器与 `MutationObserver`。
  - 断言：审计 High 的“关闭→开启后 Bitmap/Window_Base/Window_Message 重新挂载并恢复译文”、连续 3 轮关→开不叠加包装、关闭后 DOM 还原、重新注入换新词典（拆除旧观察器/定时器、DOM 与新引擎绘制都用新词典）、旧版半状态清理、enginePatch=false 不挂引擎钩子、引擎晚加载时重试挂载。
- `RuntimeInjectionP0.Tests.csproj` / `Program.cs` / `Stubs.cs`
  - 独立控制台工程，**链接**生产 `RuntimeInjection.cs`、`RuntimeDictionary.cs` 与 `src/GTBox.App/SelfTest.RuntimeInjectionP0.cs`，只提供 `Segment` 与 `SelfTest.Check` 的薄桩（不复制生产实现）。
  - 覆盖 `RuntimeInjectionReceipt`：`ok/reinstalled/already/timeout/error` 分类、WebView2 双层 JSON 字符串解包、`__gtboxStats()` 回执字段解析、`installed=false`/空/损坏回执拒绝、脚本结构（`__gtboxDispose`、`ensureEnginePatch`、`installed`）。
- `host-compile-check/`
  - 仅做类型/语法编译检查：链接改动后的 `RuntimeHostWindow.xaml.cs`、`RuntimeInjection.cs`、`RuntimeDictionary.cs` 与 `obj/.../RuntimeHostWindow.g.cs`，引用上一份成功构建的 `GTBox.dll` 提供其它 App 类型。**不构建 App 工程**，产物不可运行、不是安装包。

## 运行

```powershell
cd E:\Downloads\DeepSeek\GTBox
# Node 路径按本机实际情况传；不传时脚本会尝试 PATH 与该机器默认 DSH Node
powershell -NoProfile -File tools\runtime-injection-p0-tests\run-tests.ps1 -Node 'C:\Users\Administrator\.dsh\dsh-runtimes\dsh-primary-runtime\dependencies\node\bin\node.exe' -WithHostCompileCheck
```

## 覆盖边界

- Node 是 mock 环境：验证注入脚本的状态机、原型包装/还原、词典切换与 DOM 还原；**不等于** WebView2 中真实 MV/MZ 画面、真实 RPG Maker 插件组合的验收。
- host-compile-check 只证明改动后的 C# 能通过编译；RuntimeHostWindow 的 WebView2 超时/already/回执分支没有真实页面驱动回归（需要主代理集成后做宿主自测）。
- 真实游戏、H 盘档案、截图对比均未触碰。
