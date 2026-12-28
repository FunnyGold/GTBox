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

## 3. 本轮门禁与状态（待补 H/推送）
- Debug CLI build exit0；后续 Debug App/selftest 与 H 安装/selftest 待补。
- G/E HEAD/镜像与 GitHub 推送：待补记（本轮为 Round95 推送节点；从 E 镜像 `origin main` 推送前确认 G/E clean、ff 同步、ls-remote）。
- 边界：当前仍是通用 payload 注入（无 IPC/HMAC/capabilities 等）；只验证 probe 目标；非保护单机离线范围。

## 4. 首次推送记录（待补）
- 推送范围/远端 SHA/是否含全部 commits 待补。
