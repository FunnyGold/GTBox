# Round93 证据（注入主线）：LLVM-MinGW 工具链恢复 + OwnLocaleLauncher 真实注入基线（x64/x86）

日期：2026-12-29（Asia/Shanghai）
轮次：Round 93（Goal 已由用户手动启动，active/armed）
工作根：`G:\DeepSeek`；仓库：`G:\DeepSeek\GTBox`；审计：`G:\DeepSeek\gtbox-audit-20261224\r236-g1-dll-injector`
版本：1.88.60（本轮无产品源码改动/无版本 bump）

## 1. 目的
按 2026-12-29 用户确认的新目标（自研 DLL 注入器为 G1 主线、不要图省事、每轮记录文档与记忆）执行第一步：
1. 恢复被清理删除的原生构建工具链 LLVM-MinGW；
2. 验证 `native/locale` Rust Hook/Probe 能在本机重建；
3. 用现有 `OwnLocaleLauncher` 对 x64/x86 目标做**真实注入**基线（不是脚本安装/合成测试），为后续 G1 通用化与认证 IPC 提供基线证据。

## 2. 工具链恢复
- 来源：`https://github.com/mstorsjo/llvm-mingw/releases/tag/20261215` 资产 `llvm-mingw-20261215-ucrt-x86_64.zip`（190,743,735B）。
- GitHub API asset digest `sha256:3a8a99a53ba23f48e8f9c41214e3170a97aeb1b0b7d9dd2eb4e2c514669a2797`；下载后 SHA-256 完全一致。
- 解压到：`G:\DeepSeek\locale-own-toolchain\llvm-mingw-20261215-ucrt-x86_64`（zip 保留在同目录作外部依赖缓存，不在 repo）。
- 验证：`x86_64-w64-mingw32-clang.exe`/`i686-w64-mingw32-clang.exe`、`llvm-readobj.exe`、`x86_64-w64-mingw32\lib\libunwind.a`、`i686-w64-mingw32\lib\libunwind.a` 存在。
- 重建命令：`powershell -NoProfile -ExecutionPolicy Bypass -File .\native\locale\build.ps1 -ToolchainDir G:\DeepSeek\locale-own-toolchain\llvm-mingw-20261215-ucrt-x86_64\bin` → exit0（日志 `r236-g1-dll-injector\native-locale-build.log`）。
- 产物（与仓库已跟踪二进制一致；重建后 `git status` 无二进制改动）：
  - x64 `gtbox_locale_hook.dll` 4,507,648B sha256 `eb90d366da742191e5cd833949ce73d627467adc479ef2cdf2501568f3c067ec`
  - x64 `gtbox_locale_probe.exe` 4,463,616B sha256 `e220b8eb92ca1f3eca2bb7de5a6cdadc2c6fffa34a50b8278e7dd636317beeb4`
  - x86 `gtbox_locale_hook.dll` 4,252,160B sha256 `fb9218e0693a6e2e428e8e792d12d96be418272416e04c87b76147925ccde5c2`
  - x86 `gtbox_locale_probe.exe` 4,206,080B sha256 `306787ece23a7011a5e0669e6fd795faf311e8bc84f167d650704b18ab96f8be`
  - 检查：x64/x86 hook 均 **no libunwind.dll import（static libunwind OK）**。
- 清理：构建产生的 `native/locale/cargo.log` 与 `native/locale/target/` 已删除；G 仓库 clean。

## 3. 真实注入基线（OwnLocaleLauncher，x64 + x86）
- 审计工具：`r236-g1-dll-injector\EarlyInjectProbe`（独立 console，引用 `GTBox.Core.csproj`，不加入产品仓库）。调用 `OwnLocaleLauncher.Launch(new OwnLocaleLaunchOptions{ ExecutablePath=probe, HookDirectory=native\locale\bin, ReceiptDirectory=..., ReceiptTimeout=15s, InjectionTimeout=10s, TerminateOnFailure=true, RequireAllHooks=true })`。
- 目标：`native\locale\bin\{x64,x86}\gtbox_locale_probe.exe`（自带探针；执行 locale API/Shift-JIS 路径/时区实测并输出）。
- **x64**（`r236...\earlyinject-x64.out.txt`，receipt `receipts-x64\receipt-37fad24844fa47ae9958351ae480f541.json`）：
  - `arch=X64 detail=PE32+ x64`；`success=True stage=ok error=`；PID **48556**；`HookCount=59 HookFailures=[] LooksConsistent=true`；耗时约 3151ms。
  - 探针实测：`getAcp=932`、`userDefaultLCID=0x0411`、`getUserDefaultLocaleName` 等 ja-JP、`getTimeZoneInformation` 东京标准/夏时间、`createFileA_sjis_ok=1`、`mb2wcAcp_roundtrip=日本語`；receipt 含 token/PID/arch 与 59 hooks 结果。
- **x86**（`r236...\earlyinject-x86.out.txt`，receipt `receipts-x86\receipt-44031a761c7a45b1800733bb4c83a411.json`）：
  - `arch=X86 detail=PE32 x86`；`success=True stage=ok error=`；PID **48612**；`HookCount=59 HookFailures=[] LooksConsistent=true`；耗时约 3134ms。
  - 探针实测：`getAcp=932`、`userDefaultLanguageID=0x0411`、东京时区、Shift-JIS 文件/路径回读成功；receipt 校验通过。
- 说明：探针进程自行快速退出，`wait_process` 报 “Process with an Id ... is not running”（符合探针行为，不算失败）；`OwnLocaleLauncher` 返回成功前已校验 receipt 的 token/PID/arch/hook 列表。
- 结论：**现有自研早期注入器 + 重建后的 Hook DLL 在 x64/x86 上真实工作**：挂起创建→入口闸门→远程 LoadLibraryW→Hook 安装（59 个）→回执校验→放行原入口；不是脚本安装或纯合成桥。

## 4. 基线局限（下一步 T1 要解决的）
- `OwnLocaleLauncher` 仍面向 locale：固定 `gtbox_locale_hook.dll`/locale receipt schema/环境变量；**不是通用 G1 payload/桥**。
- 回执为**文件** + 环境变量 token，未使用 `BridgeProtocol` 的命名管道 + HMAC 首帧/响应认证；无 capabilities/ping/shutdown/detach 命令通道。
- 仅验证自带 `gtbox_locale_probe.exe`（原生 x64/x86）；未验证真实游戏目标；TLS/加壳/自校验/CLR 等既有边界未变。
- 本轮无产品源码改动；未 push GitHub（非 Round 95 节点）。

## 5. 本轮门禁与记录
- Debug 构建 exit0、Debug selftest **1769/1769 PASS**（`r236-g1-dll-injector\selftest-debug\logs\selftest-20261229-043522.log`）。
- H release selftest **1768/1768 PASS**（`r236-g1-dll-injector\h-selftest\logs\selftest-20261229-043652.log`）；H 安装仍 1.88.60。
- G 仓库提交 docs/证据后同步 E 镜像；E dist 仍仅 1.88.60（保留最近 5 版策略）。
- 下一步（Round94）：G1 通用化——从 `OwnLocaleLauncher` 抽通用 `EarlyInjector` API/CLI 或先做通用 Rust bootstrap + 命名管道/HMAC 握手（ping/capabilities），保留 locale 作为模块；继续按每轮记录交接/证据/目标记忆。
