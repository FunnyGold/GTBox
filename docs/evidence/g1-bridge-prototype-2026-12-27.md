# G1 合成桥纯托管地基原型（2026-12-27；未网络/未原生注入）

- 依据：`g1-native-foundations-2026-12-27.md`建议先做不含真实引擎Hook的合成桥/身份/自测。本轮由子代理实现纯托管底层；未接产品UI/OwnLocale/RGSS/Godot路径，未做DLL注入/Rust/套接字/命名管道服务器，不代表G1完成。
- 新增文件：
  - `src/GTBox.Core/Injection/BridgeProtocol.cs`：ABI v1；32字节会话token（CSPRNG，脱敏ToString/CopyKey防御副本）；HMAC-SHA256首帧认证覆盖domain+sid+nonce+op+payload+ts+seq（域分隔/长度前缀/固定时间比较）；`BridgeSessionGate`内存状态机：±30s时间窗、nonce仅成功后登记且单次使用、4096有界重放缓存满额关闭、操作白名单仅`ping/capabilities/shutdown`（eval等拒绝）、ACK后shutdown拒绝新请求、JSON严格解析（重复键/未知字段/尾随/非对象/超限拒绝）、GTB1二进制帧编解码（magic/version/type/flags/length/reserved/截断/超限拒绝）。
  - `src/GTBox.Core/Injection/ProcessIdentity.cs`：`OwnedProcessIdentity`只读捕获/匹配`(ProcessId, CreationFileTimeUtc原始FILETIME, 规范化ImagePath, SessionId)`；OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION)/GetProcessTimes/QueryFullProcessImageNameW/ProcessIdToSessionId/CloseHandle；不终止/不挂起/不写入；异常/退出/拒绝返回false；路径仅词法规范化（不解析符号链接/8.3）。
  - `src/GTBox.App/SelfTest.G1Bridge.cs`+`SelfTest.cs`注册：25条纯断言（token随机/HMAC正确错误/篡改payload nonce op ts seq/重放/时间窗/白名单未知签名有效仍拒/缓存满额/超限/JSON严格/帧往返坏帧/shutdown/当前进程身份匹配/PID或时间或路径不匹配/退出进程不抛等）。
- 验证：Lead集成Debug build 0错误（修复一处缺`using System.IO`），Debug selftest **1666/1666 PASS**（1.87.95基线1641+25）；不依赖网络/游戏/真实注入，仅一条短命cmd用于已退出身份查询。H release selftest新版本见release notes。
- 未验/风险：无真实传输服务器/ACL/命名管道；响应无独立MAC；重放缓存不持久化/系统时钟回拨不保证；token在托管内存可CopyKey不清零；OwnedProcessIdentity不是句柄所有权/同用户证明，有TOCTOU；未签名开发自测地基；不把当前模块当完整IPC或G1产品化。下一阶段：本机受控传输+连接方ACL+响应完整性+自有Job/句柄所有权+合成桥CLI夹具验证，再谈原生桥接入。
