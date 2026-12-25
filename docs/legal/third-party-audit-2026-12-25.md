# GTBox Unity 相关开源组件许可证只读审计记录（2026-12-25）

- **审计对象**：`H:\File\DeepSeek\GTBox`，`main` 分支，HEAD `654d65ce0a1279513b8f175d01af8c118ef544d3`，GTBox 版本 `1.87.78`（`GTBox.App.csproj` / `GTBox.Core.csproj` / `GTBox.Cli.csproj`）。
- **审计范围**：GTBox 自身许可、Unity 运行时汉化安装链路（BepInEx / XUnity.AutoTranslator）、About 已声明组件、发布目录与 Release 构建输出、本地审计缓存与上游官方 ZIP/LICENSE 原文。
- **操作约束**：除新增 `docs/legal/third-party-notices.md` 与本审计记录外，未修改任何产品代码、README、已有文档、构建产物或缓存；未访问/修改真实游戏（未触碰“魔女侵袭”）；未 commit、未 push。官方 ZIP 仅下载到系统临时目录 `%TEMP%\gtbox-legal-r111b` 做只读清单/哈希核对，不是仓库交付物。
- **结论口径**：许可证与版权事实以官方仓库对应 tag/commit 的 `LICENSE` 原文为准；对未逐项核实的内容明确标“待核实”，不作推断。

## 一、核心结论

| 项目 | 核实结果 | 主要依据 |
|---|---|---|
| GTBox 自身 | **MIT License**，Copyright (c) 2026 FunnyGold | 仓库根 `LICENSE` 第 1–3 行 |
| BepInEx（Mono 路径，5.4.23.2） | **MIT License**，Copyright (c) 2018 Bepis | 官方 tag `v5.4.23.2` 的 `LICENSE` 原文；与缓存/lead 并行核实一致 |
| BepInEx（IL2CPP 路径，6.0.0-be.793，提交 `dbc82f0`） | **LGPL-2.1-or-later**，Copyright (C) 2020 BepInEx Team | 官方提交 `dbc82f0` 的 `LICENSE` 全文；NOTICE 写明 “either version 2.1 of the License, or (at your option) any later version” |
| XUnity.AutoTranslator 5.6.1（Mono 与 IL2CPP 包） | **MIT License**，Copyright (c) 2018 Bepis | 官方 tag `v5.6.1` 的 `LICENSE` 原文 |
| GTBox 是否随包分发 BepInEx/XUnity | **未发现随 GTBox 发布物分发**；当前源码是用户主动安装时从官方 URL 下载到游戏目录，或 `--from` 复制用户本地包 | `XUnityInstallCommand.cs` 安装逻辑；`dist`、Release、Git 跟踪清单检查（见第三节） |
| 关键更正 | `XUnityInstallCommand.cs` 16–17 行和部分历史文档笼统写 “BepInEx LGPL-2.1” 不准确：**v5 是 MIT，v6 才是 LGPL-2.1-or-later**；对外声明须区分版本 | 综上 |

> 为什么 lead 说“BepInEx master/v6 LICENSE=GNU LGPL v2.1”与本记录写 `or-later` 不矛盾：官方 LICENSE 的正文标题是 GNU LGPL Version 2.1，但文件末尾 NOTICE 明确授权 “either version 2.1 of the License, or (at your option) any later version”。为避免把一个可选择后续版本的许可证误写成仅 2.1，本记录与声明采用更精确的 **LGPL-2.1-or-later**；如对外只需短名，可写 “LGPL-2.1（或更新版本）”。

## 二、安装器与界面代码证据（只读）

| 文件/位置 | 观察到的内容 | 支持结论 |
|---|---|---|
| `src/GTBox.Core/CommandLine/XUnityInstallCommand.cs:16-17` | 注释称第三方 DLL 不在 GTBox 分发、默认从官方 GitHub Release 下载，并用括号标 “BepInEx LGPL-2.1、XUnity MIT” | 不内置原则属实；BepInEx 许可证标注不准确（需拆 v5/v6） |
| `XUnityInstallCommand.cs:21-33` | 四个固定 URL：Mono BE5、XUnity BepInEx 包、BE793 nightly、XUnity IL2CPP 包（完整 URL 见第四节） | 实际使用的版本、包名与来源 |
| `XUnityInstallCommand.cs:45-90` | 安装需 `--game`；检测 `GameAssembly.dll` → IL2CPP，`MonoBleedingEdge` 或 `*_Data/Managed` → Mono；IL2CPP 默认需 `AllowIl2CppAutoInstall` 或 `--il2cpp-auto`，否则退出码 3 并仅打印手动步骤 | 用户主动安装；IL2CPP 自动下载默认关闭 |
| `XUnityInstallCommand.cs:99-146` | BepInEx 与 XUnity 分步检查已装/`--force`；`--from` 本地存在时复制；否则 `InstallZip` 下载对应 URL | 已装默认跳过；可选本地/在线路径 |
| `XUnityInstallCommand.cs:156-180` | 可选字体/TMP bundle；写 `BepInEx/config/AutoTranslatorConfig.ini`；提示卸载删 `winhttp.dll`/`doorstop_config.ini`/`BepInEx` | 写入位置是用户游戏目录 |
| `XUnityInstallCommand.cs:284-300` | `CopyBepInExFrom` 复制 `winhttp.dll`、`doorstop_config.ini`、`.doorstop_version` 与 `BepInEx/` 目录 | 离线复制不走下载 |
| `XUnityInstallCommand.cs:302-362` | `InstallZip` 用 `HttpClient` GET 官方 URL，解压到应用数据目录的临时目录后 `CopyDir` 到游戏根目录；未做哈希/签名校验 | 下载来源与完整性限制 |
| `XUnityInstallCommand.cs:385-466` | 写/更新配置：`Endpoint=CustomTranslate`、`Language=zh`、`FromLanguage=en`、`Url=http://127.0.0.1:<port>/` | XUnity 配置指向 GTBox 本地后端 |
| `src/GTBox.Core/AppEnvironment.cs:207-208` | `AllowIl2CppAutoInstall { get; set; }` 无初始化，bool 默认 `false`；注释“默认关” | IL2CPP 自动安装默认关 |
| `src/GTBox.App/MainViewModel.XUnityInstall.cs:214-245` | GUI 确认框说明会修改游戏目录、写 BepInEx/winhttp.dll/XUnity 与 ini；IL2CPP 开关关闭时命令被拒（退出码 3），不写游戏文件 | 用户确认、非启动时静默安装 |
| `src/GTBox.App/Views/ConstructivistShellWindow.xaml:2112-2165` | About “OPEN SOURCE · 开源组件” 卡片：.NET 10 Runtime/WPF MIT、System.Drawing.Common 10.0.0 MIT、ZstdSharp.Port 0.9.1 MIT、LLVM libunwind Apache-2.0 WITH LLVM-exception、WebView2 微软专有非开源，及各自上游链接 | 声明第 3 节对齐 About 现有内容 |
| `src/GTBox.App/GTBox.App.csproj:10-12,27-41,49-61` | `Version 1.87.78`；WebView2 离线引用 `third_party\webview2`（注释来自 microsoft.web.webview2 1.0.4314.35）；`System.Drawing.Common 10.0.0`；own-locale hook 的 libunwind 已静态链接 | 其它组件版本/引用/静态 libunwind 线索 |
| `src/GTBox.Core/GTBox.Core.csproj:16`；`src/GTBox.Cli/GTBox.Cli.csproj:20-31` | `ZstdSharp.Port 0.9.1`；CLI 同样复制 own-locale Hook DLL | ZstdSharp 引用与 libunwind 静态链接随产物分发 |
| `native/locale/build.ps1:1-4,33-39,63-69` | 注释说明仅消费 LLVM-MinGW 工具链中的静态 `libunwind.a`、不引入 `libunwind.dll`；脚本复制 `libunwind.a` 并以 `-L` 静态链接；检查 Hook 不导入 `libunwind.dll` | LLVM libunwind 的纳入方式 |
| `publish.ps1:41-119` | GUI/CLI `dotnet publish` 自包含单文件；复制 `gtbox-cli.exe`、own-locale hook、README、docs、tests fixtures 后 `Compress-Archive`；无 BepInEx/XUnity 下载或复制步骤 | 发布脚本不打包 Unity 组件 |
| `dist/setup_pkg/build_setup.ps1:46-56`；`GTBox.iss:40-42` | 安装包由 `dist/GTBox-1.87.78-win-x64` 生成干净 `payload`（排除 `data`、`selftest-work`、`*.log`），Inno Setup 打包 `payload\*` 与安装说明 | 安装包输入是绿色版目录，不含 BepInEx/XUnity |

## 三、发布产物与仓库扫描证据

### 3.1 发布目录 `dist/GTBox-1.87.78-win-x64`

- 递归扫描 BepInEx/XUnity 等关键词（`BepInEx|XUnity|AutoTranslator|^winhttp\.dll$|doorstop|Harmony|MonoMod|Cpp2IL|0Harmony|Il2CppInterop`）：**0 个匹配**。
- 目录可见 `GTBox.exe`、`gtbox-cli.exe`、`own-locale\{x64,x86}\gtbox_locale_hook.dll`、`README.md`、`docs\`、`tests\fixtures\`、`build-info.json`、`checksums.txt`；未发现 BepInEx/XUnity 的 DLL、EXE 或 ZIP。

### 3.2 绿色版 ZIP `dist/GTBox-1.87.78-win-x64.zip`

- `tar -tf` 共 **303 条目**；对上述关键词 **0 命中**。
- 顶层分布：`docs/` 267、`tests/` 29、`own-locale/` 2、`build-info.json`、`checksums.txt`、`GTBox.exe`、`gtbox-cli.exe`、`README.md` 各 1。无非 GTBox 自有的注入/翻译 DLL。
- 说明：ZIP 内 `docs/` 中很多历史文档会提到 BepInEx/XUnity 名称，属于文字记录，不是二进制；扫描未把它们计为组件文件。

### 3.3 Release 构建目录 `src/GTBox.App/bin/Release/net10.0-windows10.0.19041.0`

- 对同组关键词递归扫描：名称匹配 **2 项**，均为测试输出目录/文件，不是 BepInEx 安装或第三方二进制：
  - `selftest-work\XUnity\Text\GTBox.txt`（497 字节；内容开头为 `// GTBox 导出的 XUnity.AutoTranslator 译文表`、样例译文）
  - `selftest-work\XUnityMulti\Text\GTBox.txt`（467 字节；同类测试译文表）
- Release 根目录包含 `GTBox.exe`、`GTBox.Core.dll`、`ZstdSharp.dll`、`System.Drawing.Common.dll`、`Microsoft.Web.WebView2.*.dll`、`WebView2Loader.dll`、`Microsoft.Windows.SDK.NET.dll`、`WinRT.Runtime.dll` 与 `win-x64/` 自包含运行时；`win-x64/` 中亦未见 BepInEx/XUnity 组件。

### 3.4 Git 跟踪与 `third_party/`

- `git ls-files` 中关键字只命中 GTBox 自有源码/文档/测试证据（如 `MainViewModel.XUnity.cs`、`XUnityInstallCommand.cs`、`docs/evidence/...`、`tools/compat-new-unity-xunity/...` 日志/测试脚本等），**没有 BepInEx/XUnity/AutoTranslator/winhttp.dll/doorstop/Harmony/MonoMod/Cpp2IL/Il2CppInterop/Newtonsoft/ExIni 的库文件**。
- `third_party/` 当前仅 `third_party/webview2/` 三个文件：`Microsoft.Web.WebView2.Core.dll`（703,328 B）、`Microsoft.Web.WebView2.Wpf.dll`（86,368 B）、`WebView2Loader.dll`（194,912 B），均为微软专有 WebView2 组件，不是 BepInEx/XUnity。
- `native/locale/bin/` 含 GTBox 自研 `gtbox_locale_hook.dll`（x64/x86）与 probe；libunwind 是静态链接进该自研 Hook DLL，不是独立第三方 DLL。

### 3.5 安装包 `dist/GTBox-1.87.78-Setup.exe` 的核对程度

- 未对 Inno Setup 安装器二进制做逆向解包；但读取了其构建脚本：`build_setup.ps1` 的打包输入就是上述已核验的 `dist/GTBox-1.87.78-win-x64` 目录（去掉 `data`/`selftest-work`/日志），`GTBox.iss` 仅打包 `payload\*` 与 `安装说明.txt`。结合源码与脚本，未见把 BepInEx/XUnity 放入安装包的步骤。若需最强证据，可后续用 Inno Setup 解包工具补验 Setup.exe 内文件清单。

## 四、上游包与许可证原文核实

### 4.1 安装器使用的官方 URL 与本次 ZIP 下载哈希

审计时从安装器相同的官方 URL 直接 GET，均返回 **HTTP 200**；因下载到临时目录，审计后不保留在仓库。`r111-legal` 缓存中的 Mono 两个 ZIP 与本次直连下载哈希一致。

| 包 | 上游 URL | 字节数 | SHA-256 |
|---|---|---|---|
| BepInEx 5.4.23.2 Mono | `https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.2/BepInEx_win_x64_5.4.23.2.zip` | 637,157 | `F752CE4E838F4C305B9DA1404B6745F2CFF23B8BFD494F79F0C84D0A01F59B46` |
| XUnity.AutoTranslator 5.6.1 BepInEx（Mono） | `https://github.com/bbepis/XUnity.AutoTranslator/releases/download/v5.6.1/XUnity.AutoTranslator-BepInEx-5.6.1.zip` | 757,920 | `FBB7D1BBE2C7CC168DA6DCCBC500FB74786A85A548F52495C8A1592AC46407F5` |
| XUnity.AutoTranslator 5.6.1 BepInEx-IL2CPP | `https://github.com/bbepis/XUnity.AutoTranslator/releases/download/v5.6.1/XUnity.AutoTranslator-BepInEx-IL2CPP-5.6.1.zip` | 760,878 | `9D6B26E9D4957459BDB64B6D4852EDB39CD5E8D31C28E0A157CEFD6510ADA811` |
| BepInEx 6 IL2CPP BE 793 | `https://builds.bepinex.dev/projects/bepinex_be/793/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793%2Bdbc82f0.zip` | 34,339,235 | `5B63D7D0E92A2448CCD13B738FF95FF1CC1026C6D718555D4DF8E6C824953AC4` |

> 注：GTBox 安装器没有校验这些哈希；哈希仅用于本次审计确认下载物与缓存副本一致、可复现，并非安装器现有功能。

### 4.2 官方 LICENSE 原文

1. **BepInEx 5.4.23.2 = MIT**
   - 官方原文：`https://raw.githubusercontent.com/BepInEx/BepInEx/v5.4.23.2/LICENSE`（HTTP 200，1,062 字节）。
   - 文本开头：`MIT License`；`Copyright (c) 2018 Bepis`；随后为 MIT 标准的复制/再分发许可与免责声明。
   - 缓存副本：`H:\File\DeepSeek\gtbox-audit-20261224\r111-legal\https_raw_githubusercontent_com_BepInEx_BepInEx_v5_4_23_2_LICENSE`（1,062 B，SHA-256 `E6E534EF6F4347B6449407EE046A3D09CB0174C6F688C996AD0BED94B74B3933`），与官方原文内容一致。
   - 上游发布页：`https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.2`。

2. **BepInEx 6 BE 793（提交 `dbc82f0`）= LGPL-2.1-or-later**
   - 官方原文：`https://raw.githubusercontent.com/BepInEx/BepInEx/dbc82f0/LICENSE`（HTTP 200；另取 `master/LICENSE` 同为 25,338 B 的 LGPL 文本）。
   - 文本为 GNU Lesser General Public License Version 2.1 全文；末尾 NOTICE：`BepInEx - Unity`、`Copyright (C) 2020 BepInEx Team`，并声明 `either version 2.1 of the License, or (at your option) any later version`；结尾有 `Exemptions / alternate licenses are available for negotiation.`。
   - 缓存副本（并行审计进程写入，审计时可见）：`r111-legal\https_raw_githubusercontent_com_BepInEx_BepInEx_master_LICENSE`（25,338 B，SHA-256 `F2CECA48AF033D8ADF337A8F9453E633CFAD10A1F8C9FEC2E5AE55A2D8FFE952`）。
   - 构建页：`https://builds.bepinex.dev/projects/bepinex_be/793`；包文件名含 `6.0.0-be.793+dbc82f0`，对应上述提交。

3. **XUnity.AutoTranslator 5.6.1 = MIT**
   - 官方原文：`https://raw.githubusercontent.com/bbepis/XUnity.AutoTranslator/v5.6.1/LICENSE`（HTTP 200，1,062 字节；不带 `v` 的 `5.6.1` 路径为 404，应使用 `v5.6.1` tag）。
   - 文本：`MIT License`；`Copyright (c) 2018 Bepis`；标准 MIT 条款。
   - 缓存副本：`r111-legal\https_raw_githubusercontent_com_bbepis_XUnity_AutoTranslator_v5_6_1_LICENSE`（1,062 B，SHA-256 `E6E534EF6F4347B6449407EE046A3D09CB0174C6F688C996AD0BED94B74B3933`），与官方原文内容一致。

4. **HarmonyX（补充）**
   - lead 并行核实 HarmonyX `master/LICENSE` 为 MIT，Copyright (c) 2020 BepInEx；审计期间缓存可见 `r111-legal\https_raw_githubusercontent_com_BepInEx_HarmonyX_master_LICENSE`（1,063 B，SHA-256 `7E54AB4766EF78637A05FB3454663A66DE6BB960DBD4C7088890ED76B0844F36`，本次未逐字复读全文）。该结论仅适用于 HarmonyX 上游仓库，不自动外推到 BepInEx 包内具体版本文件或其它随附组件。

### 4.3 官方 ZIP 清单与包内许可证文件检查

- **BepInEx 5.4.23.2 ZIP**：`winhttp.dll`、`doorstop_config.ini`、`.doorstop_version`、`changelog.txt`、`BepInEx/core/` 下 `BepInEx.dll`、`BepInEx.Preloader.dll`、`0Harmony.dll`、`0Harmony20.dll`、`HarmonyXInterop.dll`、`MonoMod.RuntimeDetour.dll`、`MonoMod.Utils.dll`、`Mono.Cecil.dll` 及 Mdb/Pdb/Rocks 变体等。`changelog.txt` 写明 “Upgrade Doorstop to version 4.3.0”。ZIP 内无独立 `LICENSE`/`COPYING`/`NOTICE` 文件。
- **BepInEx 6.0.0-be.793 ZIP**：`winhttp.dll`、`doorstop_config.ini`、`.doorstop_version`、`changelog.txt`、`BepInEx/core/`（`BepInEx.Core.dll`、`BepInEx.Unity.IL2CPP.dll`、`BepInEx.Preloader.Core.dll`、`BepInEx.Unity.Common.dll`、`0Harmony.dll`、`MonoMod.*`、`Mono.Cecil.*`、`Cpp2IL.Core.dll`、`LibCpp2IL.dll`、`Il2CppInterop.*`、`AsmResolver.*`、`AssetRipper.*`、`Iced.dll`、`Gee.External.Capstone.dll`、`Disarm.dll`、`dobby.dll` 等）、以及 `dotnet/` 运行时文件集（含 `coreclr.dll`、`hostpolicy.dll` 等）。ZIP 内无独立 `LICENSE`/`COPYING`/`NOTICE`/`README` 文件。
- **XUnity.AutoTranslator 5.6.1 Mono ZIP**：`BepInEx/core/XUnity.Common.dll`；`BepInEx/plugins/README (AutoTranslator).md`；`BepInEx/plugins/XUnity.AutoTranslator/` 下 `ExIni.dll`、`XUnity.AutoTranslator.Plugin.BepInEx.dll`、`Plugin.Core.dll`、`Plugin.ExtProtocol.dll`、`Translators/*.dll`、`Translators/FullNET/*`（含 `Newtonsoft.Json.dll` 与多个 `.exe`/`.dll`）；`BepInEx/plugins/XUnity.ResourceRedirector/` 下两个 DLL。ZIP 内除 README 外无独立许可证文件。
- **XUnity.AutoTranslator 5.6.1 IL2CPP ZIP**：与 Mono 包结构相同，BepInEx 适配为 `XUnity.AutoTranslator.Plugin.BepInEx-IL2CPP.dll`、`XUnity.ResourceRedirector.BepInEx-IL2CPP.dll`，同样含 `ExIni.dll`、`Newtonsoft.Json.dll` 与各翻译器。ZIP 内除 README 外无独立许可证文件。
- **本地离线包**：`H:\File\DeepSeek\gtbox-compat-20261221\other\offline\xunity-bepinex5` 存在，顶层为 `BepInEx/`、`winhttp.dll`（26,112 B）、`doorstop_config.ini`（1,460 B）、`.doorstop_version`（5 B）；递归未找到 `LICENSE`/`COPYING`/`NOTICE`，仅见 `BepInEx/plugins/README (AutoTranslator).md`。说明历史测试解压包也没有留存独立许可证文件，不能据此假定包内随附组件的许可。
- `H:\File\DeepSeek\gtbox-audit-20261224\r101-...` 至 `r110-...` 下若干 `selftest-work\XUnity`、`XUnityMulti` 等目录是自测输出（如 `Text\GTBox.txt` 译文表），不是安装后的 BepInEx/XUnity 运行时目录；审计缓存中按深度 9 搜索 `BepInEx.dll` 无命中。

### 4.4 历史证据与口径演变

| 历史文件/位置 | 记录 | 本次判断 |
|---|---|---|
| `docs/Unity一键安装与运行时翻译-2026-12-14.md:14-34` | 记录 `A Small Village_v0.7`（Unity 2019.1 Mono）干净副本上下载 `BepInEx_win_x64_5.4.23.2.zip`（622 KB）与 `XUnity.AutoTranslator-BepInEx-5.6.1.zip`（740 KB）；写“都在官方 GitHub Release，LGPL/MIT”；当时 IL2CPP “不自动装” | 版本/来源与当前代码一致；许可表述笼统、未区分 v5 MIT/v6 LGPL；IL2CPP “不自动装” 是当时口径，已被 12-14 后出文档与当前源码的默认关闭开关取代 |
| `docs/Unity-IL2CPP与字体-2026-12-14.md:20-46` | 记录 GitHub v6.0.0-pre.2 对元数据 v31 不兼容，改用官方 nightly `be.793`（`6.0.0-be.793+dbc82f0`，约 32.7 MB）；新增默认关闭的“允许自动安装 IL2CPP 修改器”开关与 `--il2cpp-auto` | 与当前代码一致；支持“BE793 属于 v6 分支” |
| `docs/软件限制与引擎样本覆盖-2026-12-18.md:31` | 明确指出旧文档“IL2CPP 只打印手动步骤/未做”过时；当前默认关自动安装、开启可获取 BE793；只有加载/启动日志证据，未多游戏全流程画面验收 | 采用该最新口径；不夸大运行支持范围 |
| `docs/evidence/unity-compat-20261221/s1-bepinex.log` | 历史加载日志：`BepInEx 5.4.23.2`、`Running under Unity v2019.1.0...`、`Loading [XUnity Auto Translator 5.6.1]` | 证明 Mono 5.4.23.2 + XUnity 5.6.1 曾被实际加载；不改变许可证结论 |
| `docs/evidence/p0-unity-xunity-gui-backend.md:119` | 历史记录“未做真实外网下载安装…仅验证本地 `--from` stub” | 本次已直接向官方 URL 下载四个 ZIP 并核对清单/哈希，弥补该历史限制；但未运行游戏做安装后加载验证 |
| `docs/evidence/bastion-tmp-actual-deploy-2026-12-23.md:75`（及若干历史文档） | 再次出现“BepInEx（LGPL-2.1）/XUnity（MIT）”的笼统说法 | 属沿用的不准确标注；本声明已纠正为按 Mono v5 MIT / IL2CPP v6 LGPL-2.1-or-later 区分，未修改历史文档 |

## 五、本地缓存情况（`H:\File\DeepSeek\gtbox-audit-20261224`）

审计时该目录的 `r111-legal\` 子目录存在并行审计写入/更新的文件：

- `BepInEx_win_x64_5.4.23.2.zip`（637,157 B，SHA-256 与官方下载一致）
- `XUnity.AutoTranslator-BepInEx-5.6.1.zip`（757,920 B，SHA-256 与官方下载一致）
- `https_raw_githubusercontent_com_BepInEx_BepInEx_v5_4_23_2_LICENSE`（1,062 B，MIT）
- `https_raw_githubusercontent_com_bbepis_XUnity_AutoTranslator_v5_6_1_LICENSE`（1,062 B，MIT）
- 较晚出现的 `https_raw_githubusercontent_com_BepInEx_BepInEx_master_LICENSE`（25,338 B，LGPL-2.1 文本 + NOTICE）、`https_raw_githubusercontent_com_BepInEx_HarmonyX_master_LICENSE`（1,063 B）。

说明：`r111-legal` 是工作缓存而非仓库版本化证据，文件由并行工作产生且可能变化；本审计的关键许可证结论另以官方 raw 原文 HTTP 200 直接读取核对，不单独依赖该缓存。未向该缓存写入或删除任何文件。

## 六、限制与待核实

1. **不是法律意见**：本记录是工程事实核对；没有对 LGPL/ MIT 的链接方式、再分发义务、商标或商业使用作法律结论。
2. **仅覆盖上述固定版本**：BepInEx 6 nightly、XUnity 版本与 URL 若未来变化，需重新核对对应 tag/commit 的 LICENSE；不能把 5.4.23.2 的 MIT 或 BE793 的 LGPL 自动套到其它版本。
3. **包内随附组件未逐项核实**：Doorstop、Harmony/0Harmony（除 lead 补充的 HarmonyX 仓库 MIT 外）、MonoMod、Mono.Cecil、Cpp2IL、Il2CppInterop、AsmResolver、AssetRipper、ExIni、Newtonsoft.Json、各翻译器/FullNET 可执行文件等的具体版权与许可证未逐项核实；仅凭 ZIP 清单列出，**以各自上游发布包/源码仓库为准（待核实）**。
4. **上游 ZIP 内无独立许可证文件**：许可证/版权从官方仓库对应 tag/commit 的 LICENSE 获取；未验证官方发布二进制与源码 tag 的构建可复现性/签名，仅记录 URL、HTTP 状态、字节数与 SHA-256。
5. **GTBox 安装器完整性**：安装器未对下载 ZIP 做固定哈希或数字签名校验；本审计记录的哈希不表示产品已有校验功能。
6. **About 其它已声明组件**：.NET/WPF、System.Drawing.Common、ZstdSharp.Port、LLVM libunwind、WebView2 本轮仅对齐 About 声明、csproj 引用、构建脚本与输出文件，未重新下载其官方许可证全文；正式分发前建议保留对应 LICENSE/NOTICE。
7. **未做的动态验证**：未运行 GTBox 安装器（不写入真实游戏/缓存）、未修改系统、未校验安装后的运行效果；本次为源码/产物/上游发布包静态只读审计。`dist/GTBox-1.87.78-Setup.exe` 未解包，仅核对生成它的脚本与输入目录。
8. **未覆盖实时环境/服务**：XUnity 包内的在线翻译器及其服务条款、用户自备字体/TMP bundle 的许可、被翻译游戏内容权利均不在本次审计范围。

## 七、可复核命令（只读）

```powershell
$repo = 'H:\File\DeepSeek\GTBox'
# 1) 安装器、版本、About、构建脚本（按行号查看）
Select-String -LiteralPath "$repo\src\GTBox.Core\CommandLine\XUnityInstallCommand.cs" -Pattern 'BepInEx5Url|BepInEx6Il2CppUrl|XUnityBepInExUrl|XUnityIl2CppUrl|LGPL|AllowIl2CppAutoInstall|fromDir|CopyBepInExFrom|InstallZip'
# 2) 仓库跟踪清单与发布目录（预期无 BepInEx/XUnity 组件二进制）
git -C $repo ls-files | Select-String -Pattern 'BepInEx\.dll|XUnity.*\.dll|AutoTranslator.*\.dll|winhttp\.dll|doorstop|0Harmony|MonoMod|Cpp2IL|Il2CppInterop|Newtonsoft|ExIni'
Get-ChildItem "$repo\dist\GTBox-1.87.78-win-x64" -Recurse -File | Where-Object Name -match 'BepInEx|XUnity|AutoTranslator|^winhttp\.dll$|doorstop|Harmony|MonoMod|Cpp2IL|Il2CppInterop'
Get-ChildItem "$repo\src\GTBox.App\bin\Release\net10.0-windows10.0.19041.0" -Recurse -File | Where-Object Name -match 'BepInEx|XUnity|AutoTranslator|^winhttp\.dll$|doorstop|Harmony|MonoMod|Cpp2IL|Il2CppInterop'
tar -tf "$repo\dist\GTBox-1.87.78-win-x64.zip" | Select-String -Pattern 'BepInEx|XUnity|AutoTranslator|winhttp\.dll|doorstop|Harmony|MonoMod|Cpp2IL|Il2CppInterop'
# 3) 官方 LICENSE 原文（GitHub raw 偶有 503，重试或换代理；最终结果以 HTTP 200 原文为准）
curl.exe -sS -L 'https://raw.githubusercontent.com/BepInEx/BepInEx/v5.4.23.2/LICENSE'
curl.exe -sS -L 'https://raw.githubusercontent.com/BepInEx/BepInEx/dbc82f0/LICENSE' | Select-String -Pattern 'Copyright \(C\) 2020 BepInEx Team|version 2\.1 of the License, or|GNU LESSER'
curl.exe -sS -L 'https://raw.githubusercontent.com/bbepis/XUnity.AutoTranslator/v5.6.1/LICENSE'
# 4) ZIP 清单/哈希（结果与第四节一致）
Get-FileHash -Algorithm SHA256 -LiteralPath "$env:TEMP\gtbox-legal-r111b\bep5.zip"
tar -tf "$env:TEMP\gtbox-legal-r111b\bep5.zip"
tar -tf "$env:TEMP\gtbox-legal-r111b\xunity-mono.zip"
tar -tf "$env:TEMP\gtbox-legal-r111b\xunity-il2cpp.zip"
tar -tf "$env:TEMP\gtbox-legal-r111b\be793.zip" | Select-String -Pattern 'BepInEx/|winhttp|LICENSE|COPYING|NOTICE|README'
```

> 注：命令 4 中的 `%TEMP%\gtbox-legal-r111b` 为本次临时下载目录，不是仓库或缓存证据；如需复核请按第 4.1 节 URL 重新下载并比对哈希。
