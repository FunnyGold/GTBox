# G1 端到端合成夹具：OwnedChildProcess + Job + 命名管道 + 响应MAC（2026-12-27，Round136）

- 起点H1.87.98/commit18a46547；本地版本1.87.99（未push/Release/签名；不测魔女；不改原件/H数据；不新建游戏副本）。仍是**纯合成夹具**，不向任何游戏/进程注入DLL/SDK，不是完整G1。
- 新增`src/GTBox.Core/CommandLine/BridgeSelfTestCommand.cs`+`Cli.cs`接入：
  - `bridge-child`（子进程模式）：读环境`GTBOX_BRIDGE_CHILD_SESSION`/`GTBOX_BRIDGE_CHILD_KEY`重建同一BridgeSessionToken，启动`BridgePipeServer`（CurrentUserOnly命名管道），stdout只打印管道名（不含密钥），等待Gate.ShutdownRequested或20s超时；shutdown后短暂等待响应刷新退出0。
  - `bridge-selftest`（父模式）：`OwnedChildProcess.TryStart(Environment.ProcessPath ...) `启动自身bridge-child（App为`--cli bridge-child`；CLI apphost为`bridge-child`）；用`OwnedProcessIdentity`捕获自有子进程身份；读取随机管道名；通过`BridgePipeClient`发Sign(ping/capabilities/shutdown)，逐步验证响应HMAC；核对子进程仍在本Job/身份匹配、shutdown后自行退出0、退出后身份不匹配；Dispose幂等；异常只清理自有子进程。CLI实际运行输出9/9 PASS（子进程绑定OwnedJob/身份捕获、管道名随机段、跨进程ping→pong+响应HMAC、capabilities三项白名单无eval、身份持续匹配、shutdown响应签名、子进程退出0、退出后身份不匹配、OwnedChildProcess Dispose幂等）。
- 新增`src/GTBox.App/SelfTest.G1BridgeChild.cs`+`SelfTest.cs`注册：selftest内调`BridgeSelfTestCommand.Run`真实拉起自身子进程并返回exit==0（1断言）；Debug selftest **1687/1687 PASS**（1686+1）。H release selftest/构建见release notes。
- 安全/边界：仍是G1合成夹具——没有DLL注入/远程线程/挂起创建入口闸门/Rust原生桥/真实引擎Hook/产品UI接线/反作弊或杀软适配；子进程仅承载合成BridgePipeServer；token经子进程环境变量传递（生命周期短、仅合成测试）；OwnedJob仍是IntPtr版（未SafeHandle）；未做连接方内核PID证明/响应重放序号持久化/多并发；不把本自测当实际原生桥或产品功能验收。下一步：合成夹具稳定后考虑自有原生桥DLL的挂起/入口闸门/手工映射与安全评审；G7 Godot/MV-MZ/Electron字体fallback仍待。
