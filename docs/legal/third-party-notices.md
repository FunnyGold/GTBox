# GTBox 第三方组件与许可证声明

> 适用版本：GTBox 1.87.79；核对基线：仓库 `main` 分支提交 `654d65ce0a1279513b8f175d01af8c118ef544d3`；核对日期：2026-12-25。
>
> 本文是工程侧的许可证与来源核对结果，不构成法律意见。各组件权利义务以其上游许可证原文为准。详细证据、哈希与限制见[审计记录](third-party-audit-2026-12-25.md)。

## 1. GTBox 项目自身

GTBox 源代码以 **MIT + NO CLAUDE License (MITNC-1.0)** 发布，Copyright (c) 2026 FunnyGold，许可证全文见仓库根目录 [`LICENSE`](../../LICENSE)。

该许可仅覆盖 GTBox 项目自身代码，不覆盖被翻译游戏的文本、图片、音频、商标或其它内容（其权利归原作者/发行方），也不覆盖下述第三方组件、用户自备字体或翻译服务。

## 2. Unity 运行时汉化组件（不随 GTBox 二进制/安装包分发）

GTBox 的 Unity 运行时汉化路线由两个上游组件配合：**BepInEx**（插件/注入框架）与 **XUnity.AutoTranslator**（运行时文本替换插件）。GTBox 只负责在用户主动选择时下载/复制并写入配置（`CustomTranslate` 指向 GTBox 本机 `xunity-serve` 后端）；GTBox 的 exe、安装包、绿色版发布目录中**不包含也不内置**这些组件的 ZIP/DLL。

| 组件 | GTBox 实际使用的版本与上游包 | 用途 | 许可证与版权声明（已核实） | 获取方式与可选性 |
|---|---|---|---|---|
| **BepInEx**（Mono） | **5.4.23.2**；`BepInEx_win_x64_5.4.23.2.zip` | Unity Mono 游戏的预加载/插件加载与注入框架（经 Doorstop 加载） | **MIT License**；Copyright (c) 2018 Bepis。官方 tag `v5.4.23.2` 的 [`LICENSE`](https://github.com/BepInEx/BepInEx/blob/v5.4.23.2/LICENSE) | 可选。仅当用户主动执行 Unity 汉化安装且判定为 Mono 时，由 GTBox 从[官方 Release](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.2) 下载到用户游戏目录；或通过 `--from` 复制用户本地已有目录。 |
| **BepInEx**（IL2CPP） | **6.0.0-be.793**（nightly BE 793，构建提交 `dbc82f0`）；`BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793%2Bdbc82f0.zip` | IL2CPP 游戏的 BepInEx 6 预加载/插件框架，随包提供 Cpp2IL、Il2CppInterop 等 IL2CPP 生成与互操作能力（用于 Unity 6 元数据 v31 等） | **LGPL-2.1-or-later**（GNU LGPL v2.1 或任意更新版本）；Copyright (C) 2020 BepInEx Team。官方提交 `dbc82f0` 的 [`LICENSE`](https://github.com/BepInEx/BepInEx/blob/dbc82f0/LICENSE) 原文写明 “either version 2.1 of the License, or (at your option) any later version”，并注明可协商豁免/替代许可 | 可选，且**自动安装默认关闭**。仅在用户显式打开“允许自动安装 IL2CPP 修改器（BepInEx 6）”（`AllowIl2CppAutoInstall=true`）或命令行传 `--il2cpp-auto` 后，由 GTBox 从[官方 nightly 构建](https://builds.bepinex.dev/projects/bepinex_be/793) 下载到用户游戏目录；未开启时拒绝自动安装（退出码 3，不写游戏文件）并打印手动步骤。用户也可手动安装或用 `--from`。 |
| **XUnity.AutoTranslator** | **5.6.1**；Mono 包 `XUnity.AutoTranslator-BepInEx-5.6.1.zip`；IL2CPP 包 `XUnity.AutoTranslator-BepInEx-IL2CPP-5.6.1.zip` | Unity 运行时文本替换/翻译插件（含 AutoTranslator 与 ResourceRedirector 等）；GTBox 将其翻译端点配置为 `CustomTranslate` 并用 `xunity-serve` 对接 | **MIT License**；Copyright (c) 2018 Bepis。官方 tag `v5.6.1` 的 [`LICENSE`](https://github.com/bbepis/XUnity.AutoTranslator/blob/v5.6.1/LICENSE) | 可选，随 BepInEx 的同一安装流程安装：Mono 下载[官方 BepInEx 包](https://github.com/bbepis/XUnity.AutoTranslator/releases/download/v5.6.1/XUnity.AutoTranslator-BepInEx-5.6.1.zip)；IL2CPP 在允许自动安装时下载[官方 IL2CPP 包](https://github.com/bbepis/XUnity.AutoTranslator/releases/download/v5.6.1/XUnity.AutoTranslator-BepInEx-IL2CPP-5.6.1.zip)；或从 `--from` 指向的本地已有 BepInEx 目录复制（其中可包含 XUnity）。 |

### 2.1 许可证核对要点（重要）

- **BepInEx 5 与 BepInEx 6 的许可证不同**：安装器固定的 **5.4.23.2 是 MIT**（Copyright (c) 2018 Bepis）；**6.0.0-be.793 才是 LGPL-2.1-or-later**（Copyright (C) 2020 BepInEx Team）。`src/GTBox.Core/CommandLine/XUnityInstallCommand.cs` 的注释（16–17 行）以及部分历史文档把 BepInEx 笼统写作“LGPL-2.1”，对 5.x 不准确，对 6.x 也漏了 `or-later` 含义。About、更新说明、README 对外展示时请以本声明为准；这也是本次审计需要更正的唯一核心许可证事实。
- **XUnity.AutoTranslator 5.6.1** 的 Mono 与 IL2CPP 两个 BepInEx 包均对应仓库 tag `v5.6.1` 的 **MIT** 许可（两包同一许可证）。
- 本次检查的四个官方 ZIP 内均未发现独立的 `LICENSE`/`COPYING`/`NOTICE` 文件：BepInEx 5 包内含 `changelog.txt`，XUnity 包内含 `BepInEx/plugins/README (AutoTranslator).md`。因此上述许可证与版权声明取自官方仓库对应 tag/commit 的 `LICENSE` 原文；如上游后续在这些包中补充许可证文件，应一并保留。
- BepInEx 6 官方 LICENSE 末尾含 “Exemptions / alternate licenses are available for negotiation.”；再分发者应自行按上游原文履行相应许可证义务。GTBox 本身不随发布物提供这些第三方二进制；若第三方或整合包把上游包/安装后的游戏目录再次分发，请自行核对并遵守对应上游许可证。

### 2.2 安装行为摘要（供 README/更新说明准确表述）

- **不随 GTBox 分发**：GTBox 不启动 Unity 汉化安装时，不会下载或安装 BepInEx/XUnity；发布包中也没有这些 DLL。
- **Mono 路径**：`xunity --install --game <游戏目录>`（或 GUI 中确认“Unity 汉化包”安装）选择 BepInEx 5.4.23.2 + XUnity.AutoTranslator 5.6.1；从官方 GitHub Release 下载 ZIP，解压/复制到**用户选中的游戏根目录**（写入 `winhttp.dll`、`doorstop_config.ini`、`.doorstop_version`、`BepInEx/` 等），并新建或更新 `BepInEx/config/AutoTranslatorConfig.ini`。
- **IL2CPP 路径**：默认不自动安装（设置 `AllowIl2CppAutoInstall` 默认 `false`）；用户显式开启开关或 `--il2cpp-auto` 后，才下载 BepInEx 6 BE 793（约 32.7 MiB / 34,339,235 字节）和 XUnity IL2CPP 5.6.1 包到用户游戏目录。未开启时安装器返回退出码 3，仅给出下载并手动解压到游戏根目录的步骤；用户手动装好后也可用 `--force` 仅补配置。
- **离线 `--from` 路径**：指向用户本地已有的 BepInEx 目录时，GTBox 只复制本地文件（`winhttp.dll`、`doorstop_config.ini`、`.doorstop_version` 及 `BepInEx/`；其中若已有 `BepInEx/plugins/XUnity.AutoTranslator` 会一起复制），不访问上游下载地址。`--from` 是用户自备包，其来源与许可证合规由用户自行确认。
- **可选字体**：`--font`/`--tmp-font` 使用用户本机系统字体族名或用户自备 TMP asset bundle；GTBox 不内置、不下载商业字体，用户自备字体的许可由用户自行确认。
- **升级提醒**：GTBox 仅在用户安装时固定到上述 URL/版本；并不自动跟随上游最新版，也没有对这些 ZIP 做哈希/签名固定校验。若后续修改版本或 URL，应先重新核对对应 tag/commit 的许可证并更新本声明与审计记录。

### 2.3 上游发布包内随附的其它组件（仅摘要，待逐项核实）

以下组件**不是 GTBox 直接下载/管理的对象**，但会随上游官方包一起被解压到用户游戏目录。此处仅据官方 ZIP 清单列出主要项，提醒再分发者查看上游包；**它们的许可证/版权声明未在本次逐项核实，以各自上游发布包/源码仓库为准（待核实）**，不应把上表的 MIT/LGPL 结论自动套用到这些随附组件。

| 上游包 | 包内可见的主要随附组件（据 ZIP 清单） |
|---|---|
| BepInEx 5.4.23.2（Mono） | Doorstop（包内 `winhttp.dll`、`doorstop_config.ini`、`.doorstop_version`；`changelog.txt` 写明升级至 Doorstop 4.3.0）；`0Harmony.dll`、`0Harmony20.dll`、`HarmonyXInterop.dll`；`MonoMod.RuntimeDetour.dll`、`MonoMod.Utils.dll`；`Mono.Cecil.dll` 及 Mdb/Pdb/Rocks 变体；BepInEx 自身 core/preloader 程序集。 |
| BepInEx 6.0.0-be.793（IL2CPP） | Doorstop（`winhttp.dll`、`doorstop_config.ini`、`.doorstop_version`）；BepInEx.Core / Unity.* / Preloader.*；`0Harmony.dll`、`Il2CppInterop.HarmonySupport.dll`；MonoMod 系列；Mono.Cecil 系列；`Cpp2IL.Core.dll`、`LibCpp2IL.dll`；Il2CppInterop.*；AsmResolver.*；AssetRipper.*；`Iced.dll`、`Gee.External.Capstone.dll`、`Disarm.dll`、`dobby.dll` 等；`dotnet/` 目录中的一个 .NET 运行时文件集。 |
| XUnity.AutoTranslator 5.6.1（Mono 与 IL2CPP 包） | `XUnity.Common.dll`；`XUnity.AutoTranslator.Plugin.BepInEx.dll`（Mono）或 `XUnity.AutoTranslator.Plugin.BepInEx-IL2CPP.dll`（IL2CPP）、`XUnity.AutoTranslator.Plugin.Core.dll`、`Plugin.ExtProtocol.dll`；`XUnity.ResourceRedirector.*`（含对应 BepInEx/IL2CPP 适配文件）；`ExIni.dll`；`Translators/*.dll` 与 `Translators/FullNET/*` 辅助程序集/可执行文件；`Newtonsoft.Json.dll`。 |

XUnity 官方包内 README 提示插件会访问互联网；GTBox 默认配置为 `CustomTranslate` 指向本机后端，但包内附带的在线翻译器及其服务条款不在本声明范围。

补充：审计期间 lead 并行核实 HarmonyX 上游仓库 `master/LICENSE` 为 **MIT**（Copyright (c) 2020 BepInEx），本次未逐字复读；该结论仅指 HarmonyX 仓库，BepInEx 包内 `0Harmony` 对应版本及其余随附组件的具体许可仍待逐项核实。

## 3. GTBox 发布物中已声明的其它组件（对齐 About 现有内容）

以下与 `src/GTBox.App/Views/ConstructivistShellWindow.xaml` 中 “OPEN SOURCE · 开源组件” 卡片的既有声明一致，并补上代码/构建线索。这里只作简列，不替代对应组件的许可证全文。

| 组件 | 版本 | 许可证 | 用途与纳入方式 |
|---|---|---|---|
| [.NET Runtime](https://github.com/dotnet/runtime) / [WPF](https://github.com/dotnet/wpf) | .NET 10 | MIT | GTBox 运行时与桌面 UI；自包含发布包含相应运行时/WPF 文件。 |
| [System.Drawing.Common](https://github.com/dotnet/winforms) | 10.0.0 | MIT | 图标/图像处理；`GTBox.App.csproj` 的 NuGet 引用，Release 输出含 `System.Drawing.Common.dll`。 |
| [ZstdSharp.Port](https://github.com/oleg-st/ZstdSharp) | 0.9.1 | MIT | Zstandard 解压（Godot 等资源）；`GTBox.Core.csproj` 的 NuGet 引用，Release 输出含 `ZstdSharp.dll`。 |
| [LLVM libunwind](https://github.com/llvm/llvm-project/tree/main/libunwind) | About 未标版本（LLVM-MinGW 工具链） | Apache-2.0 WITH LLVM-exception | GTBox 自研 own-locale 原生组件的栈回溯/异常展开支持；在构建期从 LLVM-MinGW 工具链静态链接 `libunwind.a` 进 `own-locale/x64` 与 `own-locale/x86` 下的 `gtbox_locale_hook.dll`，不附带独立 `libunwind.dll`。 |
| Microsoft Edge WebView2 SDK/Runtime | SDK 引用来自 `microsoft.web.webview2` 1.0.4314.35（About 未标版本） | **微软专有组件，按 Microsoft 许可使用，不是开源组件** | GTBox 的内嵌浏览器宿主（MV/MZ/Twine 内嵌运行等）；`third_party/webview2/` 含 `Microsoft.Web.WebView2.Core.dll`、`Microsoft.Web.WebView2.Wpf.dll`、`WebView2Loader.dll`，About 链接到 [Microsoft WebView2 文档](https://learn.microsoft.com/microsoft-edge/webview2/)。 |

> 本轮对上述组件核对了 About 声明、项目引用、构建脚本和发布产物中的对应文件，未重新从官方仓库逐字下载这些组件的许可证全文；正式对外分发前建议保留各 NuGet/运行时/工具链随附的 LICENSE、NOTICE 或 ThirdPartyNotices 文件。详见 §4。

## 4. 待核实清单与边界

- [ ] **上游随附第三方组件**：§2.3 列出的 Doorstop、包内 `0Harmony`（HarmonyX 仓库本身已由 lead 并行核实为 MIT，但包内版本/其它文件待核对）、MonoMod、Mono.Cecil、Cpp2IL、Il2CppInterop、AsmResolver、AssetRipper、ExIni、Newtonsoft.Json、各翻译器适配 DLL/FullNET 可执行文件等的具体许可证、版权与 NOTICE 尚未逐项核实；以各自上游发布包/源码仓库为准。
- [ ] **其它已声明组件的许可证全文**：.NET/WPF、System.Drawing.Common、ZstdSharp.Port、LLVM libunwind、Microsoft Edge WebView2 本轮只核对既有 About 声明/项目引用/构建线索，未重新核对官方许可证全文及随包第三方声明；正式发布建议补齐对应文本。
- [ ] **版本/URL 漂移风险**：BepInEx 6 nightly（BE）更新快、上游 URL 可能变化。安装器当前固定 BE 793 与 5.6.1；若升级版本或更换来源，应重新审计许可证/版权并更新本声明与审计记录。
- [ ] **完整性校验**：安装器只通过 HTTPS 从上述官方地址下载 ZIP 并解压，未做固定 SHA-256/签名验证；这属于供应链风险提示，不改变许可证结论。详见审计记录中的 ZIP 哈希。
- [ ] **用户自备内容**：`--font`、`--tmp-font`、`--from` 涉及的系统字体、TMP asset bundle、本地第三方包均由用户提供，GTBox 不内置也不分发；其许可/来源由用户自行确认。
- [ ] **非法律意见**：本文是工程核对摘要，不构成对再分发、修改、静态/动态链接义务的法律结论；有正式商业分发或合规争议时请咨询法律专业人士并以上游许可证原文为准。

## 5. 可直接复用的简版表述

**About 卡片建议（一行）**：

> Unity 运行时汉化：BepInEx（Mono 5.4.23.2：MIT；IL2CPP 6.0.0-be.793：LGPL-2.1-or-later）与 XUnity.AutoTranslator 5.6.1（MIT）。不随 GTBox 分发；仅在用户主动安装时从官方地址下载到游戏目录，或复制用户本地已有包。

**README / 更新说明建议**：

> GTBox 自身以 MITNC-1.0（MIT + NO CLAUDE，source-available，非 OSI 开源）许可发布。Unity 运行时汉化会在用户主动确认安装时，按 Mono/IL2CPP 从上游官方地址下载 BepInEx（Mono 5.4.23.2 为 MIT；IL2CPP 6.0.0-be.793 为 LGPL-2.1-or-later）和 XUnity.AutoTranslator 5.6.1（MIT）到用户游戏目录，或通过 `--from` 复制用户本地已有包；这些第三方组件不随 GTBox 发布包分发，其随附的其它组件适用各自上游许可证。IL2CPP 自动安装默认关闭。
