# GTBox 1.88.62 更新说明（Round95；本地构建，首次按 10 轮节奏推送 GitHub）

## G1 自研 DLL 注入器 CLI 化（注入主线）
- 新增 CLI：`gtbox-cli inject-early --exe <目标.exe> --payload-dll <payload.dll> [--args <参数>] [--working-dir <目录>] [--timeout 1..120] [--json]`
  - 封装 `GTBox.Core.Injection.EarlyInjector`（挂起创建→入口闸门→Resume→远程 LoadLibraryW→放行入口，通用 payload）
  - 文本输出：成功显示 PID/架构/ModuleBase/注入线程/入口闸门/用时/payload；失败显示 `stage` 和 `error`，退出码 1；用法错误退出码 2
  - `--json` 输出：`success/stage/error/processId/targetArch/payloadDllPath/moduleBase/moduleBaseHex/injectionThreadId/entryGateUsed/receiptSkipped/elapsedMs`
- `gtbox-cli --help` 增加 `inject-early` 说明与子命令清单（45→46）；参数校验（未知参数/缺必填/超时范围）。
- 仅用于用户授权的单机离线自有程序；不用于联机/竞技/反作弊/DRM 目标。

## Debug CLI 真实注入实测
- x64：`inject-early --exe ...x64\gtbox_locale_probe.exe --payload-dll ...x64\gtbox_locale_hook.dll --timeout 10 --json`
  - `success=true stage=ok processId=42436 targetArch=x64 moduleBaseHex=0x5D500000 injectionThreadId=46628 entryGateUsed=true receiptSkipped=true elapsedMs=130`；探针 ACP=932/LCID=0x0411/东京时区/SJIS 成功
- x86：`...x86...` → `success=true stage=ok processId=45660 targetArch=x86 moduleBaseHex=0x5A1B0000 injectionThreadId=48208 entryGateUsed=true receiptSkipped=true elapsedMs=128`；探针 ACP=932/LCID=0x0411/东京时区/SJIS 成功
- 失败路径：payload 不存在 → `success=false stage=MissingHookDll processId=0`、exit1（未启动目标进程）
- 说明：CLI 仅封装已有 `EarlyInjector`；**尚无命名管道/token/HMAC 握手、capabilities/ping/shutdown/detach**；仍复用 locale 环境变量/回执文件（通用模式不校验回执）。

## H 门禁/镜像
- 从干净 HEAD 69ccb087 重建 publish+setup 成功；H 安装 `1.88.62+69ccb087f1800705f66b308aebfbcbd71a0f000c`；H release selftest **1771/1771 PASS**（Debug 1772/1772）。
- 安装版 H CLI 实测 inject-early：x64 PID21620/130ms、x86 PID26844/129ms，success=true stage=ok；payload 缺失 MissingHookDll exit1。
- E 镜像 dist 保留 1.88.60/1.88.61/1.88.62 三版。

## GitHub 推送（Round95 节点）
- 本轮执行每 10 轮首次推送：G/E clean、ff 同步、`git ls-remote` 核对后，从 E 镜像 `origin main` 推送一次；范围 `6a68b715..HEAD`（含 Round86–95 全部本地提交，最新版本 1.88.62）。推送后不新增未推送提交；未 Release/签名；远端 main 等于推送的 HEAD（SHA 见推送回读/交接记录）。
