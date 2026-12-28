# GTBox 1.88.61 更新说明（Round94；本地构建，未 push）

## G1 自研 DLL 注入器通用化第一步（注入主线）
- `OwnLocaleLauncher` 扩展（保持默认 locale 行为完全不变）：
  - 新增 `OwnLocaleLaunchOptions.HookDllPath`：可直接指定要注入的任意 payload DLL（绝对路径）；省略时仍按 `HookDirectory\{x64,x86}\gtbox_locale_hook.dll`。
  - 新增 `OwnLocaleLaunchOptions.SkipReceipt`：true 时跳过 locale 回执文件校验，以 `LoadLibraryW` 返回非零模块基址 + 入口放行作为成功（通用 payload/G1）；默认 false 仍做原回执 token/PID/arch/59 hooks 校验。
  - `OwnLocaleLaunchResult` 新增 `ModuleBase`（LoadLibraryW 返回的模块基址）、`InjectionThreadId`（远程加载线程 ID）、`UsedEntryGate`、`ReceiptSkipped`，作为通用注入可观测结果。
- 新增 `GTBox.Core.Injection.EarlyInjector` 通用 API：
  - `EarlyInjectorOptions`（Target/Arguments/WorkingDirectory/PayloadDllPath/ReceiptDirectory/InjectionTimeout/EnvironmentOverrides/TerminateOnFailure）
  - `EarlyInjectionResult`（Success/Stage/Error/ProcessId/TargetArch/PayloadDllPath/ModuleBase/InjectionThreadId/EntryGateUsed/ReceiptSkipped/ElapsedMs）
  - 对空 payload 显式快速失败 `InvalidPayload`；复用挂起创建→入口闸门→Resume→远程 `LoadLibraryW`→放行入口；返回模块基址/线程/闸门使用情况。
- 自测新增 3 条（均不启动进程）：目标缺失快速失败、payload 缺失 `MissingHookDll` 快速失败、未指定 payload `InvalidPayload`。Debug **1772/1772 PASS**。

## 真实注入验证（审计 `EarlyInjectorProbe`，非脚本安装）
- 工具：`G:\DeepSeek\gtbox-audit-20261224\r237-g1-generic-injector\EarlyInjectorProbe`，调用 `EarlyInjector.Launch`，目标 `native\locale\bin\{x64,x86}\gtbox_locale_probe.exe`，payload 显式指定同架构 `gtbox_locale_hook.dll`。
- x64：`success=True stage=ok pid=46404 arch=x64 moduleBase=0x5D500000 injectionThreadId=46708 entryGateUsed=True receiptSkipped=True elapsedMs=139`；探针输出 `getAcp=932`、`userDefaultLCID=0x0411`、东京时区、Shift-JIS 文件回读成功。
- x86：`success=True stage=ok pid=47416 arch=x86 moduleBase=0x5A1B0000 injectionThreadId=41448 entryGateUsed=True receiptSkipped=True elapsedMs=141`；探针同样显示 ACP=932/LCID=0x0411/东京时区/SJIS 成功。
- 证据：`r237-g1-generic-injector\generic-x64.out.txt`、`generic-x86.out.txt`、`receipts-x64/x86`（locale hook 仍写回执，仅本通用路径不做校验；不把回执当作 G1 IPC 握手）。

## 边界与下一步
- 通用模式当前成功判据为 LoadLibraryW 返回非零 + 入口放行 + 探测线程/闸门字段；**尚无命名管道/token/HMAC 握手、capabilities/ping/shutdown/detach**；locale hook 的 receipt 文件仅是旧能力，未接入 G1 协议。
- 未验证真实游戏目标（仅 probe.exe）；TLS/加壳/自校验/CLR 既有边界未变；非保护单机离线目标范围内。
- 从干净 HEAD 768a0e63 重建 publish+setup 成功；H 安装 `1.88.61+768a0e6392a471c2bcbe48f5927cb9e3fa863b81`；H release selftest **1771/1771 PASS**（Debug 1772/1772）；E 镜像同步 1.88.61，dist 保留 1.88.60+1.88.61 两版（5 版滚动保留开始）；未 push（Round95 首推）。
