# Round333 证据：T2 Stage2 M1 协议向量（C# 生产实现 vs FPC i386 规范串 HMAC/GTB1 帧一致性）

日期：2027-01-01；轮次：Round333；产品/H **1.89.14**（无产品改动）；T2 Stage2 M1 离线协议向量（**未启动游戏/未注入/未改探针 DLL**）；审计 `r434-t2-stage2-m1-vectors`。

## 1. 内容
- 新增实验测试程序 `experimental/RgssEvalProbe/g1_vectors.lpr`（FPC 3.2.2 / i386-Win32）：独立实现 G1 请求/响应 HMAC-SHA256 规范串与 GTB1 帧编码，读取 C# 生产实现生成的 `vectors.txt` 逐项比对。
- C# 向量生成器 `r434/cs/Program.cs` 引用 `GTBox.Core`，用生产 `BridgeRequestAuth.Sign`、`BridgeJson.EncodeRequest`、`BridgeFrameCodec.Encode(BridgeFrameType.Request/Response)`、`BridgeResponseAuth.Sign`、`BridgeJson.EncodeResponse` 生成固定测试向量（合成测试 key 0x00..0x1f、sid `001122...eeff`、nonce `0f1e...e1f0`、ts `1767225600000`、seq `7`、command payload `{"action":"toggle_god"}`、响应 code `ok`/payload `{"action":"toggle_god","result":"ok"}`）。
- 向量：`req_mac=9653d9afa4bf38b099a81caa7fd8b06cf34377c7aa17710dc9ef74cae9d9f6f3`；`resp_mac=7031c6e571cafc00525870e02a0dd441e3cadfdd1f085763de63dd43089e7382`；请求帧（type1, payload 0x106=262B）与响应帧（type2, payload 0x11c=284B）完整 hex 存 `vectors.txt`/`summary.json`。

## 2. 结果
- FPC 编译成功（3 个 managed-result 初始化 warning，不影响结果）；FPC 程序运行 **exit0、`ALL_MATCH=True`**：
  - `req_mac` MATCH=True（FPC 独立 HMAC-SHA256 与 C# 生产签名一致）
  - `req_frame` MATCH=True（FPC 独立 GTB1 版本/类型/flags/LE长度/JSON payload 与 C# 帧逐字节一致）
  - `resp_mac` MATCH=True
  - `resp_frame` MATCH=True
- 过程修正：FPC 首次 BuildFrame 漏 header version=1 字节导致 req/resp_frame 不匹配，补齐后一致；另 FPC 自带 GNU ar.exe 在当前环境创建归档 Permission denied，最终用 TEMP 复制的 FPC（原安装未改）并将副本 ar.exe 替换为 llvm-mingw ar.exe 完成链接。
- 产物：`r434/{vectors.txt, cs/*, csharp-run.out.txt, fpc-build.out.txt, fpc-run.out.txt, g1_vectors.exe, summary.json, manifest}`；r434 manifest；临时 FPC 副本已清理。

## 3. 边界与结论
- M1 仅验证固定向量的 canonical HMAC 与 GTB1 帧编码；**未实现/验证** FPC 的 JSON 编解码、请求验签/时间窗/seq/nonce、响应验签、管道客户端、探针导出/线程/状态机——这些属于 M2/M3；未编译/替换探针 DLL（`GTBoxRgssProbe32.dll` 哈希仍 `0550FE35…0909`）；未启动/未注入/未做作弊 UI 验收。
- FPC 3.2.2 i386 可用（借助复制的 ar）；x86 字节级规范串与 x64 C# 一致，支持 Stage2 M1 通过，下一步 M2 可做探针管道线程/握手原型。无产品代码/版本变更；APPDATA 未碰；无残留；未 push（领先约11，Round335 节点）。
