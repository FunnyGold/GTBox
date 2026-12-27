# G1 合成桥命名管道传输与响应认证（2026-12-27，Round134；未原生注入）

- 起点H1.87.96/commit e41ee096；本地版本1.87.97（未push/Release/签名；不测魔女；不动原件/H数据）。
- 依据`g1-bridge-prototype-2026-12-27.md`下一步：补受控本机回环传输+响应完整性；本轮只纯托管合成地基，**不做DLL注入/Rust原生桥/真实游戏接入/产品UI接线，G1仍未完成**。

## 新增/修改
- `src/GTBox.Core/Injection/BridgeProtocol.cs`：`BridgeResponse`新增可选`mac`（旧Gate直接返回Mac为空，不影响既有25断言）；新增`BridgeResponseAuth`：域`gtbox.bridge.v1.response-auth\0` + 长度前缀字段(sessionId/nonce/code/payload)+int32 version+int64 seq+ok字节做HMAC-SHA256；`Sign`/`ComputeMac`/`TryVerify`固定时间比较；校验version/sessionId/nonce格式/seq/MAC；密钥副本用完ZeroMemory。
- 新增`src/GTBox.Core/Injection/BridgeTransport.cs`：
  - `BridgePipeServer`：`NamedPipeServerStream(PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly)`（仅当前Windows用户）、管道名`GTBox.Bridge.<sessionId>.<128-bit随机hex>`、单连接串行、GTB1帧读→严格解码→Gate（请求MAC/时间窗/重放/白名单）→响应HMAC签名写回；坏帧/半帧/客户端断开只结束该连接并回到等待，不崩；Dispose取消等待有1.5s收尾。**边界**：不是内核连接方PID证明/无独立每连接握手，仅依赖随机管道名+会话token MAC；不支持多并发连接/跨进程服务发现。
  - `BridgePipeClient`：连接超时/请求响应超时（默认50..60000ms）、GTB1帧发送、严格响应JSON解码、必须通过`BridgeResponseAuth.TryVerify`才返回（篡改/错token响应抛CryptographicException；超时抛TimeoutException；EOF/坏帧抛明确异常）。
  - `PipeFrame`内部读满帧头/payload、长度上限`BridgeAbi.MaxPayloadBytes`。
- `src/GTBox.App/SelfTest.G1BridgeTransport.cs`+`SelfTest.cs`注册：新增10条断言：响应HMAC正确/篡改payload/错token/空MAC拒绝；管道名随机段；真实命名管道ping/capabilities（三项白名单无eval）；同一nonce重放拒绝且错误响应带MAC；错误token响应MAC不符客户端拒绝；客户端半帧断开后服务器仍可新连接ping；shutdown接受后新请求拒绝；不存在管道短超时不挂起；服务端Dispose幂等。修复缺using System.IO/Span→Memory/重放测试nonce未复用等编译/测试问题后，Debug selftest **1676/1676 PASS**（1666+10）。测试总超时8s，不依赖网络/游戏。

## 限制/下一步
- 无DLL加载/远程线程/挂起创建/Job Object/入口闸门/卸载；无真实原生桥或引擎Hook；未做真实跨进程父/子所有权闭环（`OwnedProcessIdentity`已有但本传输尚未绑定子进程句柄）；无响应防重放序号维护（客户端校验响应MAC+nonce/seq关联，但未持久化）；无ACL显式审计/签名/杀软评估；管道当前用户限制依赖.NET PipeOptions.CurrentUserOnly。
- 下一步：以自有短命合成子进程验证OwnedProcessIdentity+Job+管道服务端绑定；再封装CLI `bridge-selftest`/ABI capabilities真实往返；之后才接入原生桥（仍需安全评审/签名）。
