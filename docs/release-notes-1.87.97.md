# GTBox 1.87.97 更新说明（Round134；本地构建，未 push/未 Release）

## G1：合成桥命名管道传输 + 响应 HMAC（纯托管地基，未原生注入）
- 新增`BridgePipeServer`/`BridgePipeClient`（`src/GTBox.Core/Injection/BridgeTransport.cs`）：仅当前用户的本机命名管道（`PipeOptions.CurrentUserOnly`）、随机管道名、GTB1帧请求/响应、连接/读写超时、GTB1大小上限、单连接串行、错误隔离；客户端强制验证响应HMAC；`BridgeResponseAuth`域分隔HMAC-SHA256（sessionId/nonce/code/payload/version/seq/ok），固定时间比较；错误响应也签名；`BridgeResponse`新增可选mac（既有25断言兼容）。
- 自测新增10条（响应篡改/错token/空MAC拒绝、管道名随机、真实ping/capabilities、nonce重放拒绝、错误token响应被拒、半帧断开恢复、shutdown拒绝后续、短超时不挂、Dispose幂等）；Debug selftest **1676/1676**；H release selftest预期1675/1675（见最终补记）。仍无DLL注入/Rust原生桥/真实引擎接入/产品UI接线/Job+进程绑定，G1未完成。
- 报告`docs/evidence/g1-bridge-transport-2026-12-27.md`；未push/未签名；未改原件/真实H数据。

## 最终门禁/安装补记
- 从干净HEAD 211b77b8重建publish+setup成功；H安装`1.87.97+211b77b841132748ec67fba57fbcb91f32cb647c`；H release selftest **1675/1675 PASS**；Debug selftest **1676/1676**；H/镜像dist同步为1.87.97；未push/Release/签名。
