# GTBox G1 原生 bootstrap（自研）

`native/g1` 是 G1 通用自研 DLL 注入器的原生会话端：

- `bootstrap/`：Rust `cdylib`，构建为 `gtbox_g1_bootstrap.dll`（x64 / x86）。注入后由 `DllMain` 启动工作线程，读取注入器通过环境变量传入的会话参数，连接托管侧 `BridgePipeServer`，按 `BridgeProtocol` 的 GTB1 帧 + HMAC-SHA256 完成 `ping` → `capabilities` → `shutdown` 握手，并把阶段/响应码写入状态 JSON。
- `selftest/`：自测目标 `gtbox_g1_target.exe`（x64 / x86），仅用于验证注入/握手/正常退出；不随产品发布。
- `build.ps1`：使用 LLVM-MinGW（静态 `libunwind.a`，最终二进制不依赖 `libunwind.dll`）交叉构建 x64/x86。
- `bin/`：预构建 `gtbox_g1_bootstrap.dll`（仅此两文件随产品发布到 `g1\{x64,x86}\`；自测目标 exe 由审计/构建现场生成，不入库）。

## 构建

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File native\g1\build.ps1 `
  -ToolchainDir G:\AI\DeepSeek\locale-own-toolchain\llvm-mingw-20261215-ucrt-x86_64\bin
```

依赖：Rust（`rustup target` 已有 `x86_64-pc-windows-gnullvm` / `i686-pc-windows-gnullvm`）与 LLVM-MinGW。
**零第三方 Rust 依赖**：SHA-256/HMAC-SHA256/hex 与响应 JSON 解析均为自包含实现，因此构建不需要宿主 MSVC 链接器（`serde_json`/`hmac` 依赖链带 build script，会要求 `link.exe`）。

## 会话环境变量（由注入器/宿主设置）

| 变量 | 含义 |
|---|---|
| `GTBOX_G1_PIPE` | 托管 `BridgePipeServer.PipeName`（`GTBox.Bridge.<sid>.<random>`） |
| `GTBOX_G1_SESSION` | `BridgeSessionToken.SessionId` |
| `GTBOX_G1_KEY` | 会话密钥 32 字节的 64 位 hex；只经环境变量传入，不落盘、不写日志 |
| `GTBOX_G1_STATUS` | 可选：握手状态 JSON 输出路径（只含阶段/响应码/能力字节数，不含密钥） |
| `GTBOX_G1_GRACEFUL` | 可选：`1` 时创建/置位自测目标停止事件（`Local\GTBox.G1.Stop.<session>`）；真实目标忽略 |
| `GTBOX_G1_BRIDGE_CMD` | 可选：`1` 时在 capabilities 后执行真实桥命令 `command(g1.echo)`，再执行 shutdown（seq 4） |
| `GTBOX_G1_BRIDGE_ARGS` | 可选：`g1.echo` 参数（默认 `gtbox-g1`）；宿主 gate 返回 `echo:<args>` |

握手使用 `ping`(seq 1) → `capabilities`(seq 2) → `shutdown`(seq 3)，每个请求独立随机 nonce（`BCryptGenRandom`）与当前毫秒时间戳。
响应必须通过会话密钥的 HMAC 校验并回显 `sid`/`nonce`/`seq`；失败时不采信未认证的 `code`。

启用 `GTBOX_G1_BRIDGE_CMD=1`（Round98）时顺序为 `ping`(1) → `capabilities`(2) → `command`(3, payload `{"name":"g1.echo","args":"<args>"}`) → `shutdown`(4)：
宿主 `G1Session` 的 `BridgeSessionGate` 以 allowlist（`g1.echo`/`g1.host_info`）+ `commandHandler` 处理，`g1.echo` 返回 `echo:<args>`；原生端校验响应 payload 必须等于 `echo:<args>`。默认关闭，保持旧 3 步握手与 Round96/97 审计兼容。

## 生命周期事件（Round97）

`GTBOX_G1_GRACEFUL=1` 时，bootstrap 在握手前创建手动重置命名事件 `Local\GTBox.G1.Stop.<session>`；`ping`/`capabilities`/`shutdown` 全部成功后：
1. 先原子写状态 JSON（`stage=ok`、`stopEventSignaled=true`）；
2. 再 `SetEvent` 置位停止事件；
3. 保持事件句柄约 1.5s 供目标主线程启动后 `OpenEventW`，随后关闭。

自测目标 `gtbox_g1_target.exe` 在 `GTBOX_G1_GRACEFUL=1` 时打开该事件并等待；已置位则立即退出（`marker: stop=event`），否则按 `GTBOX_G1_TARGET_MS` 回退计时退出（`stop=timeout`/`fallback`）。宿主侧由 `GTBox.Core.Injection.G1Session` 自动编排并等待退出。

## 边界

- 仅用于单机离线自有程序；不用于联机、竞技、反作弊、DRM 或受保护目标。
- 本阶段只覆盖认证握手；尚无 detach/unload、目标侧主动清理、连接方 PID 内核证明或真实 Hook/桥行为。
- `shutdown` 当前语义是通知宿主 `BridgeSessionGate.ShutdownRequested=true`，不直接结束目标进程。
