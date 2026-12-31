# Round340 T2 Stage2 M3.4 首段：真实 RGSS 路径隔离联测（假 RGSS301.dll + 真实窗口/主线程 RGSSEval + 状态文件 + G1Init v2）

- 日期：2027-01-01
- 轮次：goal Round 340（文档续号 Round340；审计 r444）
- 性质：**T2 Stage2 M3.4 真实路径的第一步隔离验证（注入主线/协议预研）**；新增独立实验 FPC 变体 `GTBoxRgssProbe32M3Real.lpr` 与受控假 RGSS 模块/宿主；**未启动真实游戏、未向游戏注入、未加载真实 RGSS/GTBoxCheats、未调用真实游戏 RGSSEval、未接触真实 APPDATA、未改产品代码/产品资产**；H 仍 **1.89.14+ff210578…**；不计入作弊 UI 验收。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r444-t2-stage2-m3-real`（manifest 26 文件，校验全部一致）

## 1. 本轮实现

### 1.1 M3.4 实验实模式探针（`GTBoxRgssProbe32M3Real.lpr`）

从 M3.3 stub 基线复制为独立变体（不修改 stub/主探针/产品资产），保留 8 导出并新增 `GTBoxRgssG1InitV2(CfgPtr)`，共 **9 导出**；`GTBoxRgssG1IsStub` 返回 **0**。FPC 3.2.2 i386-Win32 `-Mdelphi -Twin32 -O2 -Xs -XX` 编译：

| 项 | 值 |
|---|---|
| 实验 DLL `r444/GTBoxRgssProbe32M3Real.dll` | **237,568B** SHA-256 `91e92d1b1020cc61f8f9b01f44c4bddb5741655304f5f3d63d7d0a1c3e01edea` |
| 源码 `experimental/RgssEvalProbe/GTBoxRgssProbe32M3Real.lpr` | **64,413B** SHA-256 `5ab434fb350b80f73bf00ad26f549c7d5c1a8438c1f560c52d688e4e62c2dfc7` |
| 产品主探针/资产 | 未改：`GTBoxRgssProbe32.dll` 40,960B SHA `0550fe35…0909`；`GTBoxRgssProbe32M3.lpr` stub 未改 |

- **G1Init v2（S1 状态文件路径）**：新增 packed `TG1ConfigV2`（1092B：Magic/Version=2、Wide pipe 名/PipeNameLen、16B sid、32B key、**StatePath[256] WideChar + StatePathLen**、Flags=0；路径限制可打印 ASCII 1..255 字符——本轮测试路径为 ASCII 临时文件，非 ASCII 用户路径尚未支持）。`G1InitV2` 校验 v2 配置，拷贝状态路径到 `G1StatePath` 后复用 v1 的 G1 启动/连接/线程逻辑（v1 仍保留）；失败/Reset 清路径；`IsStub=0` 明确实模式。
- **固定 Ruby 命令（不接受调用方 Ruby）**：按冻结白名单映射为固定脚本（与 `RgssModifier` 语义一致）：
  - gold_add_10000 → `$game_party.gain_gold(10000)`
  - toggle_god/toggle_wall/toggle_no_encounter → `::GTBoxCheats.god = !::GTBoxCheats.god?` 等
  - speed_set args 2/4 → `::GTBoxCheats.speed = 2/4`
  - restore_all → `::GTBoxCheats.god = false; ::GTBoxCheats.noclip = false; ::GTBoxCheats.no_encounter = false; ::GTBoxCheats.speed = 1`
  - state_read → 固定状态 Ruby（见下）
  - 请求外层/内层 JSON/HMAC/ts/nonce TTL/seq/白名单验证沿用 M3 stub 的加固实现（含 H-1/H-2 生命周期修复）。
- **主线程 RGSSEval**：`EvalOnMainThread` 拆为 `EvalOnMainThreadRaw` + 包装函数，包装用全局 `CRITICAL_SECTION`（库初始化时 `InitializeCriticalSection`）序列化旧入口与 G1 的 Eval 调用；仍在游戏窗口上子类化 + `SendMessageTimeoutA(WM_APP+77, 5000ms)`。**未实现**独立的 `WM_APP+78` 单槽队列/PostMessage 取消；`G1Init` 不等待在途旧 Eval；`G1Stop` join 仍 1.5s（若 Eval >1.5s 可能 -2106，失败关闭保留状态）。
- **state_read（S1 文件，固定 Ruby）**：生成固定状态 Ruby，首行 `# encoding: UTF-8` + `#G1STATEPATH:<raw path>`，用 `$game_party/$game_map/$data_mapinfos/$game_player/::GTBoxCheats` 计算 `schema/ok/inGame/gold/god/wall/noEncounter/speed/mapId/mapName/playerX/playerY/modified/modifiedCount/cheatModule` 15 字段 JSON，写入经转义的会话状态路径；探针先删旧文件，调用 `EvalOnMainThread`（先 `FindRgssModule` + `GetProcAddress('RGSSEval')` 初始化 `Fn`），随后有界等待（20×50ms）并最多读 4096B，返回原始 JSON 作为签名响应 payload；Eval 返回非 0 或超时/文件非法 → `internal`/`unavailable`。宿主 C# 对 payload 做严格 15 字段/范围/`modified` 一致性校验。
- 命令执行非 0 → `internal`；`FindRgssModule=0` → `unavailable`；不在模块/状态缺失时如实失败。

### 1.2 受控假 RGSS 与 x86 宿主（隔离夹具，不是游戏）

- **假 `RGSS301.dll`**（`r444/RGSS301.dll`，FPC i386，205,824B SHA-256 `1e4331ef1721ef6042b28e5a474db762363c41123e6e938b0039a51d8dec1b9d`；源码 `fake_rgss301.lpr`）：导出 `RGSSEval(Script): LongInt; cdecl`；只识别 6 条固定变更 Ruby + 一条状态 Ruby；状态 Ruby 时写 15 字段 JSON 到环境变量 `G1_FAKE_STATE_PATH`（测试宿主设置为 G1Init v2 的 StatePath）；内存模拟 gold/god/wall/noEncounter/speed；mapName `[FAKE] D 标题`（UTF-8）；不实现任何真实游戏引擎/数据/GTBoxCheats 行为。
- **x86 测试宿主** `g1_m3_real_host.exe`（203,776B SHA-256 `919bf0847d57a0e66231d496c581cd6be98979ed1389a8dcebd667cd717569ee`；源码 `g1_m3_real_host.lpr`）：创建 420×320 可见 Win32 窗口（供探针 `FindGameWindow`/子类化）；LoadLibrary 假 `RGSS301.dll`（使 `GetModuleHandleA('RGSS301.dll')` 命中）与 `GTBoxRgssProbe32M3Real.dll`；调用 `GTBoxRgssG1InitV2`（含状态文件路径）；`AuthInit` 应 -2020；主线程泵 `PeekMessage/Translate/Dispatch` 直到 stop 文件（让 `SendMessageTimeout(WM_APP+77)` 在主线程执行）；再调用 `G1Stop` 并退出。
- **C# `fpc-real` 联测**（`FpcRealIntegrationTests.cs`/`Program.cs` 新分支）：复用 `BridgeOutboundPipeServer` + `RgssG1CommandChannel`（Host-Outbound、响应绑定、Faulted/Unknown、审计可选），启动上述 x86 宿主并真实走命名管道；结束后写 stop 文件并校验宿主退出输出。

## 2. 测试结果

### 2.1 真实路径隔离联测（3 次独立运行）

`r444/verification.json` `all_runs_ok=true`；每次 **9 PASS / 0 FAIL**、`ALL_TESTS_PASSED`、exit0：

| 运行 | 通过/失败 | 耗时 |
|---|---|---|
| run1 | 9/0 | 2626ms |
| run2 | 9/0 | 2228ms |
| run3 | 9/0 | 2237ms |

9 项断言：真实管道 ping ok；capabilities 子集接受；state_read 初始（经固定 Ruby + 假 RGSSEval + 状态文件回读，gold0/god false/wall false/noEncounter false/speed1/modified0/mapId96/mapName `[FAKE] D 标题`/cheatModule true）；gold+toggle_god（gold10000/god true/modified1）；全开状态（gold10000/god/wall/noEncounter true/speed4/modified4）；restore_all（god/wall/noEncounter false/speed1/modified0/gold 保留10000）；真实会话 seq 精确13；宿主干净退出/stderr空；宿主 G1Init=0/STUB_MODE=0/AUTH_AFTER_G1=-2020/STOP_FILE_SEEN=True/G1_STOP=0/ALL_OK=True。

首轮宿主实际输出（run1）：

```
G1_INIT=0
STUB_MODE=0
AUTH_AFTER_G1=-2020
STOP_FILE_SEEN=True waited_ms=297
G1_STOP=0
ALL_OK=True
```

（另：同一实验项目默认 C# 77 项测试 1 次 **77 PASS/0 FAIL**；stub 联测 1 次 **23 PASS/0 FAIL**，确认新增 `fpc-real`/实模式变体未破坏上一轮测试。）

### 2.2 实现要点/首轮问题修正

- 首次 real 联测 ping/caps 成功但 state_read 返回 `internal`；定位为 G1 命令路径直接调用 `EvalOnMainThread` 时未通过 `FindRgssModule/GetProcAddress('RGSSEval')` 初始化全局 `Fn`（只有旧入口会设置）→ 空指针在 `SubclassProc` 中被捕获为 -97。已在 `G1ExecuteRealCommand` 的 state_read 与普通命令路径先解析 `RGSS301.dll` 的 `RGSSEval` 再执行，重测通过。
- 真实路径测试的序号期望为 13（比 stub 正常会话多一个中间 state_read），已对齐并通过。

## 3. 审计文件

`r444`：`src/`（Real M3 探针源码、C# 实验项目源码副本、fake_rgss301.lpr、g1_m3_real_host.lpr 共 12 文件）、`GTBoxRgssProbe32M3Real.dll`、`RGSS301.dll`、`g1_m3_real_host.exe`、`fpc-probe-build.out.txt`、`fpc-fake-build.out.txt`、`fpc-host-build.out.txt`、`fpc-real-run1/2/3.out.txt`、`csharp-run1.out.txt`、`stub-run1.out.txt`、`verification.json`、`manifest-sha256.txt`（26文件）。

## 4. 明确边界/未完成

1. **不是真实游戏验证**：本轮只在受控假 `RGSS301.dll` + 自建可见窗口宿主上验证“真实 RGSSEval 路径/固定 Ruby/主线程/状态文件/G1Init v2”的管线；未启动任何游戏进程、未注入、未加载真实 RGSS/GTBoxCheats、未触碰真实 APPDATA，**不计入 T2/作弊 UI 验收**；假模块只模拟固定命令/状态，不代表真实游戏行为。
2. **未实现设计中的完整主线程队列**：当前用全局临界区串行化 `EvalOnMainThread`（旧入口与 G1 共用），仍走同步 `SendMessageTimeoutA(5000ms)`；无 `WM_APP+78`/PostMessage 单槽队列/等待 UI 取走 1000ms/执行等待 5000ms/`busy|unknown` 细分；G1Init 不等待在途旧 Eval；G1Stop join 1.5s 在长 Eval 时可能 -2106（失败关闭保留状态）。旧 Eval 已进入子类化后才切换 G1 的极端竞态仅在锁层面缓解，未做压力测试。
3. **配置/状态路径限制**：G1Init v2 的 StatePath 仅接受可打印 ASCII 路径（1..255）；未处理中文/UTF-16 路径；状态文件读取限定 ≤4096B；探针只检查非空，严格 JSON schema 由 C# 校验；S1 状态文件由测试宿主/探针清理，真实产品路径与清理策略未接。
4. **未覆盖**：真实游戏进程注入/隔离副本/APPDATA 重定向；真实 GTBoxCheats 缺失/受限；真实 Eval 超时/长耗时/切图/黑屏看门狗/强杀/多轮冷热；G1Stop 失败 -2106 注入、并发 Init/Stop/Disable；坏帧/截断/EOF/第二连接（真实路径未单测）；真实路径审计 sink 未在 `fpc-real` 中注入验证（C# 默认测试已覆盖审计模型）；产品 `RgssInjectionClient` 未接 G1、产品 `RgssAudit`/Core 未改；Core 请求签名密钥副本清零未改。
5. 无产品代码/资产/H 改动：H 1.89.14；产品资产 40,960B SHA `0550fe35…0909`；实验 DLL/假 RGSS 仅在审计目录/`experimental`；未 push/未 Release/未签名；Round340 非推送节点（下一 Round345）。

## 5. 下一步

- 编写**实验注入宿主管线**（加载 `GTBoxRgssProbe32M3Real.dll` 到隔离真实 RGSS 游戏副本，类似 `RgssInjectionClient` 的远程 LoadLibrary/远程线程 G1InitV2，但不替换产品资产、默认 OFF），先在 rux/Justan/sayoko 隔离副本做 M3.4 真机状态验证（需遵守原游戏只读/APPDATA 重定向/只测自有离线游戏约束）；验证真实 GTBoxCheats/地图/金币/恢复语义与 stateFile/主线程队列/超时/停止/旧入口互斥。
- 在真机前补齐主线程 `WM_APP+78` 单槽队列/busy/unknown 语义、G1Stop/Disable 失败与并发测试、状态路径 Unicode/清理、真实路径审计；再评估提升 `GTBox.Core`（TryVerifyForRequest/审计/密钥清零）与 M4 产品开关默认 OFF 灰度。
