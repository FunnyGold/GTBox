# GTBox 1.88.63 发布说明（Round96，本地，未推送/未 Release/未签名）

日期：2026-12-29
性质：**注入主线**（G1 自研 DLL 注入器：原生 bootstrap + HMAC 认证 IPC 握手）
上次 GitHub 推送：Round95（`dd6ae963`）；下次推送节点：Round105。

## 变更

### 1. 原生 Rust bootstrap（x64/x86）
- 新增 `native/g1` workspace：
  - `gtbox_g1_bootstrap.dll`（x64/x86）：DllMain 启动 worker，读取 `GTBOX_G1_PIPE` / `GTBOX_G1_SESSION` / `GTBOX_G1_KEY` / `GTBOX_G1_STATUS`，连接托管 `BridgePipeServer`，完成 `ping` → `capabilities` → `shutdown` 的 HMAC-SHA256 认证握手。
  - `gtbox_g1_target.exe`（x64/x86，仅自测/审计，不随产品发布）：保持存活，供握手完成并正常退出。
  - `build.ps1`：LLVM-MinGW gnullvm 静态 libunwind 构建；**零第三方 Rust 依赖**（自带 SHA-256/HMAC/hex/扁平 JSON），无需宿主 MSVC 链接器。
- 请求/响应严格遵循 `BridgeProtocol` GTB1 帧与 HMAC 域；响应必须验签通过才采信字段；状态文件不含密钥。
- 产品打包：`GTBox.exe` / `gtbox-cli.exe` 输出与 `publish.ps1` 均携带 `g1\{x64,x86}\gtbox_g1_bootstrap.dll`（松散文件，单文件发布不丢）。

### 2. 修复响应 HMAC 规范未覆盖 version 的 bug
- `BridgeResponseAuth.BuildCanonicalSigningInput` 原用 `stackalloc byte[8]`，先写 int32 version 再写 int64 sequence 导致 version 被覆盖。
- 改为 12 字节缓冲：4B version + 8B sequence + 1B ok；新增回归断言（规范长度 129、尾 13 字节 `00000001000000000000000701`）。此前只有 C# 自签自验、无硬编码向量，旧测试全过。

### 3. 自测/审计
- Debug selftest 新增 1 条断言（1772 → 1773）。
- 审计 harness `G1NativeHandshakeProbe` 真实注入 x64/x86 自测目标并验证：
  - 正确 key：`ping`/`capabilities`/`shutdown` 服务端审计 3 条 ok、`ShutdownRequested=true`；原生 `stage=ok`。
  - 错误 key：服务端审计 `ping unauthorized`、`ShutdownRequested=false`；原生 `stage=ResponseMacInvalid`，不采信未认证响应。
  - 两架构进程模块列表可见 `gtbox_g1_bootstrap.dll`，目标 exit 0。

## 验证摘要

| 架构 | key | 注入 PID / ModuleBase / 线程 | 结果 | 服务端审计 | 目标退出 |
|---|---|---|---|---|---|
| x64 | 正确 | 45952 / 0x63300000 / 10636 | `stage=ok`（131ms） | ping/capabilities/shutdown 全 ok | 0 |
| x64 | 错误 | 40060 / 0x63300000 / 41700 | `stage=ResponseMacInvalid`（2ms） | ping unauthorized | 0 |
| x86 | 正确 | 39080 / 0x5A1B0000 / 40360 | `stage=ok`（3ms） | ping/capabilities/shutdown 全 ok | 0 |
| x86 | 错误 | 36024 / 0x5A1B0000 / 39440 | `stage=ResponseMacInvalid`（1ms） | ping unauthorized | 0 |

- Debug selftest：**1773/1773 PASS**。
- H 安装 `1.88.63+e95f418ea5b067da76f439f553cd11c51760eb46`（GTBox/CLI 一致）；H release selftest **1772/1772 PASS**（`r239-g1-native-handshake\h-selftest\logs\selftest-20261229-062110.log`）；H 的 `g1\{x64,x86}\gtbox_g1_bootstrap.dll` 哈希与测试/发布包一致。
- E 镜像 dist 保留 1.88.60–1.88.63 四版；G/E 已同步；未 push（Round96 非节点轮）。

## 边界

- 本轮只覆盖“注入 + 认证握手 + 错误 key 拒绝 + 目标定时正常退出”；尚无 detach/unload、握手失败超时回滚、连接方 PID 内核证明、真实 Hook/桥行为。
- 未在真实游戏上验证；仅单机离线自测目标；TLS/加壳/自校验/CLR 边界不变。
- 未 Release、未签名、未推送（Round96 非节点轮；main 仍 `dd6ae963`）。
