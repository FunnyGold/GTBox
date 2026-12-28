# Round94 证据（注入主线）：EarlyInjector 通用 payload API + 真实 x64/x86 注入

日期：2026-12-29（Asia/Shanghai）
轮次：Round 94（Goal active）
工作根：`G:\DeepSeek\GTBox`；审计：`G:\DeepSeek\gtbox-audit-20261224\r237-g1-generic-injector`
版本：1.88.61（本轮产品源码改动）

## 1. 代码改动
- `src/GTBox.Core/Launching/OwnLocaleLauncher.cs`
  - 选项：`HookDllPath`（显式任意 payload DLL；默认仍按 HookDirectory\{x64,x86}\gtbox_locale_hook.dll）；`SkipReceipt`（通用模式跳过 locale 回执校验，默认 false 保持原行为）。
  - 结果：`ModuleBase`（LoadLibraryW 返回）、`InjectionThreadId`（CreateRemoteThread out tid）、`UsedEntryGate`（gate!=null）、`ReceiptSkipped`。
  - 步骤 3 支持自定义 payload 路径；步骤 9 记录线程 ID/模块基址；步骤 10–11 包裹在 `if (!SkipReceipt)` 中，原 locale 校验逻辑不变；step 12 放行入口逻辑共用。
- 新增 `src/GTBox.Core/Injection/EarlyInjector.cs`：
  - `EarlyInjectorOptions`、`EarlyInjectionResult`、`EarlyInjector.Launch`；`PayloadDllPath` 为空直接 `InvalidPayload`；否则以 `HookDllPath=payload, SkipReceipt=true, RequireAllHooks=false` 调 OwnLocaleLauncher；返回模块基址/线程/闸门/耗时等。
- 新增 `src/GTBox.App/SelfTest.G1EarlyInjector.cs` + `SelfTest.cs` 调用：
  - 目标缺失快速失败且未启动进程（`TargetNotFound`/`InvalidTarget`）
  - payload 缺失快速失败 `MissingHookDll` 且未启动进程
  - 未指定 payload `InvalidPayload`
- 本轮无 CLI/版本 UI 变更；版本 bump 1.88.60→1.88.61。

## 2. 门禁（Debug）
- `dotnet build src\GTBox.Cli\... -c Debug` exit0；`src\GTBox.App\... -c Debug` exit0。
- Debug selftest **1772/1772 PASS**（`r237-g1-generic-injector\selftest-debug\logs\selftest-20261229-045128.log`）；原有 OwnLocaleSupport 预检/P0 自测全部继续通过。

## 3. 审计工具与真实注入结果
- `r237-g1-generic-injector\EarlyInjectorProbe`（独立 console，引用 GTBox.Core.csproj）调用 `EarlyInjector.Launch`；`PayloadDllPath` 显式指定 `gtbox_locale_hook.dll`；`ReceiptDirectory` 指向审计目录（仅 locale hook 仍写回执，通用路径 `SkipReceipt=true` 不校验回执）。
- x64（`generic-x64.out.txt`）：
  - `success=True stage=ok pid=46404 arch=x64 payload=...x64\gtbox_locale_hook.dll moduleBase=0x5D500000 injectionThreadId=46708 entryGateUsed=True receiptSkipped=True elapsedMs=139 wallMs=142`
  - 探针输出：`getAcp=932`、`userDefaultLCID=0x0411`、`localeInfoW_nativeLangName=日本語`、`tzBias=-540`、`readBack_via_CreateFileW=GTBox probe: ...`；进程自行退出（wait_process 报 not running，符合探针速度）。
- x86（`generic-x86.out.txt`）：
  - `success=True stage=ok pid=47416 arch=x86 payload=...x86\gtbox_locale_hook.dll moduleBase=0x5A1B0000 injectionThreadId=41448 entryGateUsed=True receiptSkipped=True elapsedMs=141 wallMs=144`
  - 探针输出同上 ACP=932/LCID=0x0411/东京时区/SJIS 成功。
- 对比 Round93 locale 模式（等待回执，约 3.15s/3.13s）：通用模式仅等待 LoadLibraryW 返回并放行入口，约 139/141ms；证明通用 payload 路径生效且可观测，不依赖 locale receipt 校验。
- 说明：探针的 `createDirectoryA_sjis_rc` 本轮为 0（上轮 1，因目录已存在）而 `lastError=6`、`createFileA_sjis_ok=1`、路径回读仍成功；未影响结论。

## 4. 边界与未完成
- 目前仍复用 locale 注入器骨架与 locale 环境变量（即使通用模式也写 GTBOX_OWN_LOCALE_*）；**不是最终 G1 通用 IPC 协议**。
- 无命名管道/token/HMAC 握手、capabilities/ping/shutdown/detach 命令通道；`ModuleBase`/`InjectionThreadId` 为一次性观测，无进程内模块枚举/卸载验证。
- 仅 probe.exe 目标；未验证真实游戏；TLS/加壳/自校验/CLR 既有边界未变。
- 下一步 Round95：将通用注入接到原生 bootstrap（Rust）并接命名管道+token/HMAC 握手（ping/capabilities）；或先加 `inject-early` CLI 与更完整生命周期；Round95 为 GitHub 推送节点（节点序列 95/105/115…），需完成版本/门禁/推送。

## 5. H 门禁/镜像
- 从干净 HEAD 768a0e63 重建 publish+setup 成功；H 安装 `1.88.61+768a0e6392a471c2bcbe48f5927cb9e3fa863b81`（GTBox/CLI 一致）；H release selftest **1771/1771 PASS**（`r237-g1-generic-injector\\h-selftest\\logs\\selftest-20261229-050434.log`，含 3 条 G1 EarlyInjector 断言）；Debug **1772/1772**。
- 本地镜像/dist 同步 1.88.61：E dist 保留 `1.88.60` + `1.88.61` 两版（各三项），开始按“最近 5 版”滚动保留；本次非推送节点，未 push GitHub（main 仍 `6a68b715`）。
