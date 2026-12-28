# Round95 证据（注入主线 + 推送节点）：inject-early CLI + 首次 10 轮节奏 GitHub 推送

日期：2026-12-29（Asia/Shanghai）
轮次：Round 95（Goal active；首个按每 10 轮节奏的推送节点）
工作根：`G:\DeepSeek\GTBox`；审计：`G:\DeepSeek\gtbox-audit-20261224\r238-g1-cli`
版本：1.88.62

## 1. 代码改动
- 新增 `src/GTBox.Core/CommandLine/EarlyInjectCommand.cs`：`gtbox-cli inject-early` 封装 `EarlyInjector`；支持 `--exe`/`--payload-dll`/`--args`/`--working-dir`/`--timeout`/`--json`；用法错误 exit2，注入失败 exit1，成功 exit0。
- `src/GTBox.Core/CommandLine/Cli.cs`：switch 加 `inject-early`；帮助文本加用法行、子命令清单 45→46、桥与诊断列表加 `inject-early`。
- 版本 1.88.61→1.88.62。

## 2. Debug CLI 实测（`r238-g1-cli` 审计目录）
- `inject-early --help`：打印用法与“尚无命名管道/HMAC/capabilities/ping/shutdown/detach”的边界提示。
- x64：
  - 命令：`gtbox-cli inject-early --exe G:\DeepSeek\GTBox\native\locale\bin\x64\gtbox_locale_probe.exe --payload-dll G:\DeepSeek\GTBox\native\locale\bin\x64\gtbox_locale_hook.dll --timeout 10 --json`
  - 探针输出：`pid=42436`、`getAcp=932`、`userDefaultLCID=0x0411`、东京时区、Shift-JIS 文件/路径回读成功
  - JSON：`success=true stage=ok processId=42436 targetArch=x64 moduleBaseHex=0x5D500000 injectionThreadId=46628 entryGateUsed=true receiptSkipped=true elapsedMs=130`；exit0
- x86：
  - 同上（x86 路径）→ 探针 `pid=45660`、`getAcp=932`、`userDefaultLCID=0x0411`、东京时区/SJIS 成功
  - JSON：`success=true stage=ok processId=45660 targetArch=x86 moduleBaseHex=0x5A1B0000 injectionThreadId=48208 entryGateUsed=true receiptSkipped=true elapsedMs=128`；exit0
- 失败路径：`--payload-dll G:\DeepSeek\GTBox\missing.dll` → JSON `success=false stage=MissingHookDll processId=0 targetArch=x64 moduleBase=0 injectionThreadId=0 entryGateUsed=false receiptSkipped=false elapsedMs=12`，exit1；未启动目标进程。
- 证据：`r238-g1-cli\inject-early-x64.json.out.txt`、`inject-early-x86.json.out.txt`、`cli-build.log`。

## 3. 本轮门禁与状态
- Debug CLI build exit0；Debug App build exit0；Debug selftest **1772/1772 PASS**（`r238-g1-cli\selftest-debug\logs\selftest-20261229-051632.log`）。
- 从干净 HEAD 69ccb087 重建 publish+setup 成功；H 安装 `1.88.62+69ccb087f1800705f66b308aebfbcbd71a0f000c`（GTBox/CLI 一致）。
- H release selftest **1771/1771 PASS**（`r238-g1-cli\h-selftest\logs\selftest-20261229-052315.log`，含 3 条 G1 EarlyInjector 断言）。
- 安装版 H CLI 实测：
  - x64：`success=true stage=ok processId=21620 targetArch=x64 moduleBaseHex=0x5D500000 injectionThreadId=24168 entryGateUsed=true receiptSkipped=true elapsedMs=130`，exit0；`h-cli-inject-early-x64.json.out.txt`
  - x86：`success=true stage=ok processId=26844 targetArch=x86 moduleBaseHex=0x5A1B0000 injectionThreadId=30992 entryGateUsed=true receiptSkipped=true elapsedMs=129`，exit0；`h-cli-inject-early-x86.json.out.txt`
  - payload 缺失：`MissingHookDll`、ProcessId=0、exit1；`h-cli-inject-early-missing.out.txt`（未单独保存则见 stdout 记录）
- E 镜像 dist 保留 `1.88.60`、`1.88.61`、`1.88.62` 三版（各 Setup/zip/win-x64）。
- 边界：当前仍是通用 payload 注入（无 IPC/HMAC/capabilities 等）；只验证 probe 目标；非保护单机离线范围。

## 4. Round95 首次 GitHub 推送记录
- 本轮为每 10 轮首个推送节点。推送流程：G/E clean → `git -C E fetch dev main` + `ff-only` 同步 → 复制 1.88.62 dist → `git -C E ls-remote origin main` 核对 → `git -C E push origin main` 一次 → 回读远端 main。
- 推送范围：`6a68b715..<本次推送 HEAD>`；推送内容包含 Round86–95 的文档/产品提交（1.88.57–1.88.62、RGSS 真实验证、环境迁移、G1 EarlyInjector/CLI 等）。远端 main 应等于本次推送的 HEAD（具体 SHA 见推送命令回读/交接；不擅自 Release/签名）。
- 推送后不新增未推送提交；下一步 Round96 原生 bootstrap+命名管道/token/HMAC 握手。
