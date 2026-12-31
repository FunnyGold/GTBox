# Round339 T2 Stage2 M3.3 stub 生命周期加固：nonce TTL/quota、Disable-in-Active 与错误 sid/version 联测

- 日期：2027-01-01
- 轮次：goal Round 339（文档续号 Round339；审计 r443）
- 性质：**T2 Stage2 M3.3 隔离 stub 收尾（注入主线/协议预研）**；仅实验 FPC 变体与 C# 联测/测试宿主更新；不进入产品构建/默认路径；未改主探针/产品代码/产品资产；H 仍 **1.89.14+ff210578…**；未启动游戏、未注入、未加载 `RGSS*.dll`、未调用 `RGSSEval`、未做作弊 UI 验收。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r443-t2-stage2-m3-stub-lifecycle`（manifest 21 文件，校验全部一致）

## 1. 本轮改动

### 1.1 FPC stub 探针（`experimental/RgssEvalProbe/GTBoxRgssProbe32M3.lpr`）

- 产物：源码 **56,222B** SHA-256 `b10260a4bd1f3b8b815bbf17d9cf668f53eec15705a10f48b82392cdbef9ca88`；实验 DLL **117,760B** SHA-256 `d4d8ff0f1f75ba66763634a76fd152efd2e9af673529660449b0100ebff4f350`；主探针/产品资产仍 40,960B SHA `0550fe35…0909`。
- **nonce TTL/满额失败关闭（修审查 M-1）**：重放缓存 1024 槽同时保存 nonce 与过期时刻 `ts + 30000ms`；收到请求在时间窗检查后调用 `G1PruneNonces(Now)` 清理已过期条目；只有未过期 nonce 参与查重；`G1RememberNonce(Nonce, Expiry)` 只在未满时追加；满额时不再覆盖旧 nonce，而是返回签名 `quota` 且不执行命令/不推进 seq。**仍未做 1024 满额/TTL 边界的自动压力测试**（仅代码路径与普通联测）。
- **Disable-in-Active 加固验证**：上一轮已把 `Disable` 改为检查 `G1Stop` 返回码（失败不清 key/缓冲、返回错误）；本轮新增独立测试会话直接验证：G1Init 连接后，宿主发送 ping/capabilities/state_read，然后 FPC 宿主调用 `GTBoxRgssDisable`（不先 G1Stop）→`Disable=0`、`G1Stop` 幂等=0、之后 `AuthInit=-2019`、`G1Init=-2019`。
- 保留的 stub 标记：`GTBoxRgssG1IsStub=1`、state mapName `[STUB] D 标题`；仍 8 导出（旧5+G1Init/G1Stop+IsStub）；G1Init 仍 576B v1 配置；仍为内存状态模拟。

### 1.2 测试宿主与 C# 联测

- FPC 测试宿主 `g1_m3_probe_host.lpr` 增加可选第 6 参数 `mode`（`stop` 默认/`disable`）：disable 模式等待 stop 文件后调用 `GTBoxRgssDisable`，再验证 `G1Stop`、`AuthInit`、`G1Init` 返回码；`ALL_OK` 同时要求 `STOP_FILE_SEEN=True`/`STUB_MODE=1`。重建宿主 exe **102,912B** SHA-256 `eb479ee79b0d47971a47db8b63ce1630e40b509a752cca79e7d3ac1b5059e3d6`。
- `FpcStubIntegrationTests.cs`：
  - 正常会话增加 raw 负例：**wrong sid → unauthorized**、**wrong version（version=2，MAC 仍有效，因为版本不在请求 MAC 规范串中）→ unauthorized**；连同原有坏 MAC、未知命令、speed1、malformed payload、过期 ts、nonce 重放、seq 回退，全部验证响应 HMAC 与请求 nonce/seq 绑定。
  - 新增 **Disable-in-Active 第二会话**：独立 token/服务器/管道/宿主进程，先 ping/capabilities/state_read（gold0、cheatModule true、`[STUB] D 标题`），再写 stop 文件触发 Disable 路径；断言 `Disable=0`、`G1Stop=0`、`AuthAfterDisable=-2019`、`G1InitAfterDisable=-2019`、`ALL_OK=True`、exit0/stderr空。

## 2. 测试结果

### 2.1 FPC 联测（3 次独立运行）

`r443/verification.json`：`all_run_sets_ok=true`；每次 **23 PASS / 0 FAIL**、`ALL_TESTS_PASSED`、exit0：

| 运行 | 通过/失败 | 耗时 |
|---|---|---|
| run1 | 23/0 | 2213ms |
| run2 | 23/0 | 2145ms |
| run3 | 23/0 | 2202ms |

- 正常会话：ping/capabilities/初始 state、7 命令（gold+10000、toggle god/wall/noEncounter、speed2/4、restore_all 保留 gold）与状态差/seq=12；raw 负例 9 项：bad MAC、unknown command、speed_set1、malformed inner payload、expired ts、wrong sid、wrong version、nonce 重放、seq 回退，全部为签名响应且绑定验证通过；G1Init=0/STUB_MODE=1/Auth=-2020/STOP_FILE_SEEN=True（首轮 waited_ms=234ms）/G1Stop=0/ALL_OK=True。
- Disable-in-Active 会话实际输出（首轮）：

```
G1_INIT=0
STUB_MODE=1
AUTH_AFTER_G1=-2020
STOP_FILE_SEEN=True waited_ms=32
DISABLE_WHILE_ACTIVE=0
G1_STOP_AFTER_DISABLE=0
AUTH_AFTER_DISABLE=-2019
G1_INIT_AFTER_DISABLE=-2019
ALL_OK=True
```

### 2.2 C# 回归（3 次独立运行）

同一实验项目默认 77 项 C# 模型/HO/假探针测试 3 次均 **77 PASS / 0 FAIL**、`ALL_TESTS_PASSED`、exit0；耗时 2902/2973/2892ms。新增 `fpc-stub` 改动未破坏 C# 测试。

## 3. 审计文件

`r443`：`src/`（M3 探针源码、C# 实验项目源码副本、FPC 宿主源码共10文件）、`GTBoxRgssProbe32M3.dll`、`g1_m3_probe_host.exe`、`fpc-probe-build.out.txt`、`fpc-host-build.out.txt`、`fpc-stub-run1/2/3.out.txt`、`csharp-run1/2/3.out.txt`、`verification.json`、`manifest-sha256.txt`（21文件）。
（Round338 的审计 r442 已从其旧源码副本重建旧 DLL/宿主并按旧验证摘要恢复运行输出，保持其历史哈希/内容一致；本轮生命周期产物均在 r443。）

## 4. 边界/未完成

1. **仅 stub**：内存状态模拟；无真实 RGSS/GTBoxCheats/RGSSEval、无 G1Init v2/S1 状态文件、无真实主线程单槽队列/`WM_APP+78`/busy|unknown；未接入产品 RgssAudit/Core；未启动/未注入/未做 GTBox UI 作弊验收。
2. **未覆盖**：nonce 满 1024 quota/TTL 过期边界压力；坏帧 magic/flags/length/截断/EOF/第二连接；停止失败 `-2106` 注入、半帧/写阻塞停止、取消中继失败；外部并发 Init/Stop/Disable；旧 Eval 全局锁（stub 不调用 Eval）；UTF-8 深校验/孤立代理项；响应固定时间比较（M3 未用函数）；Core `BridgeRequestAuth.ComputeMac` 密钥副本清零（继承，改 Core 需版本/H）。
3. **stub 能力声明**：caps 仍协议兼容 `rgss.vxace`，通过 `GTBoxRgssG1IsStub=1`/`[STUB] D 标题`/独立目录标识；产品化前需独立 stub profile 且禁止真实按钮/审计成功；当前仅隔离测试，不作为真实 RGSS 能力证据。
4. 无产品代码/资产/H 改动（H 1.89.14；产品资产 0550fe35…0909）；未 push/未 Release/未签名；Round339 非每10轮推送节点（上一 Round335 推送；下一 Round345）。

## 5. 下一步

- 进入 **M3.4 真实 RGSS 路径**（需先实现，再考虑隔离游戏真机）：固定 Ruby 命令/状态查询、S1 状态文件 + G1Init v2 配置、主线程单槽队列/`WM_APP+78`/全局 Eval 锁、busy/unknown 超时语义；然后在隔离游戏副本验证真实状态读回（rux/Justan/sayoko），最终 M4 产品开关默认 OFF。
- 提升到 `GTBox.Core` 时统一 `TryVerifyForRequest`/审计/密钥副本清零并做产品构建/自测/版本决策；继续保留 T2 Stage1 基线。
