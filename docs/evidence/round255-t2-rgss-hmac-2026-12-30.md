# Round111 证据（注入主线，T2）：RGSS 探针 HMAC-SHA256 认证会话 + 旧入口禁用 + 真机复跑（1.88.76）

日期：2026-12-30 01:4x–02:3x（Asia/Shanghai）
轮次：Round 111（goal round 113；承接 Round110；非推送节点，下次 Round115）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r255-t2-rgss-hmac`
版本：**1.88.76**（产品提交 `2ef6675d`；`89f81120` → `2ef6675d`；H 安装 `1.88.76+2ef6675da965506238481543f3d974fc9874bb1e`）
本轮性质：**注入主线（T2 收尾）**：把 Round110 评估的“探针层 HMAC 认证（方案 A）”落地并真机验证。作弊验收口径不变：GTBox 悬浮层按钮 → 注入桥 → 真实状态回读；F8/脚本安装不计入。

## 1. 实现

### 1.1 探针 `GTBoxRgssProbe32.dll`（FPC 3.2.2 重建，40,960B，SHA-256 `833FCD383330A58BDD3F795DE075F7BBAD8A46C360FC5B0AF8614CD4B631AA1E`）
源 `experimental/RgssEvalProbe/GTBoxRgssProbe32.lpr`（构建副本/日志：`r255-t2-rgss-hmac\build`）：
- `GTBoxRgssAuthInit(Key: PAnsiChar): LongInt; stdcall;`：单参数（Key 指向 32B）；一次性会话锁定（`AuthReady`）；已建立后再 Init → `-2010`，Key=nil → `-2015`。
- `GTBoxRgssRunAuth(ReqPtr: Pointer): LongInt; stdcall;`：单参数；`TAuthRequest = packed record Magic: LongWord; Script: Pointer; Mac: Pointer; MacLen: LongInt; end`（Magic `$47545541`，MacLen 必须 64）；对 `Script`（NUL 结尾，lstrlenA 长度，UTF-8 字节不含 NUL）计算 HMAC-SHA256（`advapi32` CryptoAPI：`CryptAcquireContextA(PROV_RSA_AES, CRYPT_VERIFYCONTEXT)` / `CryptCreateHash(CALG_SHA_256)` / `CryptHashData` / `CryptGetHashParam`；手工 ipad/opad 构造）；与 64 字符小写 hex MAC 逐字节异或比较；通过后才调用 `FindRgssModule` + `RGSSEval`（`EvalOnMainThread`）。
  拒绝码：`-2011` 未认证；`-2012` MAC 不匹配；`-2014` HMAC 内部错误；`-2016` 请求/Magic 非法；`-2017` 指针/MacLen 非法；`-2018` 脚本过长；`-1004/-1005` RGSS 模块/导出缺失（同旧）。
- 认证会话建立后：`GTBoxRgssRun` 直接 `-2013`；`GTBoxAgentProcess` 设 `Result2=100009` 并退出（禁用未认证旁路）。
- 踩坑：初版 `GTBoxRgssAuthInit(Key, KeyLen)` 为双参数 stdcall，但 `CreateRemoteThread` 仅传一个参数（Key），KeyLen 为垃圾 → 真机返回 `0xFFFFF821`（-2015）；改为单参数（固定 32B）后通过（提交 `2ef6675d`，新探针 SHA 如上；初版 `9ECF0F18…` 作废）。
- 产物：`src\GTBox.App\Assets\rgss\GTBoxRgssProbe32.dll`（EmbeddedResource，GTBox.App.csproj）；`SelfTest.RgssProbe` 增加检查 `GTBoxRgssAuthInit`/`GTBoxRgssRunAuth` 导出。

### 1.2 宿主 `RgssInjectionClient`
- `TryAttach`：LoadLibraryW 得 moduleBase 后解析 `GTBoxRgssAuthInit`/`GTBoxRgssRunAuth` RVA；`RandomNumberGenerator.GetBytes(32)` 生成会话密钥、8B sessionId（hex 16 字符）；远程 `Alloc` 32B 密钥 → `CreateRemoteThread(authInitAddr, keyRemote)` → 退出码必须 0；失败则 `Log.Warn("RGSS 探针认证会话初始化失败（code=0x...）；拒绝使用未认证旧入口")` 并返回 null（**不回退旧入口**）。客户端保存 authRun 地址 + 密钥 + SessionId；`Loaded` 要求认证已就绪。
- `Eval`：串行锁；`HMACSHA256.HashData(_sessionKey, UTF8(ruby))` → 64 字符小写 hex；远程块 = `script+NUL` + `macHex(64)` + `TAuthRequest`（Magic、ScriptPtr、MacPtr、MacLen=64，均 32 位）；`CreateRemoteThread(authRunAddr, reqAddr)`；返回退出码（RGSSEval 码或认证码）。
- `NativeHostWindow`：日志 `注入桥：探针已附加（gameHwnd=0x…，RGSS300/301 双库探针，HMAC-SHA256 会话 <sid>）`；失败日志补充 HMAC 认证初始化失败原因。
- 说明：`State`/`RgssModifier` 悬浮层按钮与读回逻辑不变，全部自动经认证 Eval。

## 2. 真机验收 A：HMAC 认证 + 悬浮层修改器（`r111-sayoko-hmac-overlay2`，H 1.88.76+2ef6675d…）

审计：`r255-t2-rgss-hmac\run2\hmac-overlay-result.json`、`run2\ov-*.png`、`run2\*-uia.json`、`hmac-overlay2.out.txt`；宿主证据/数据：`...\evidence\sayoko-h18725-r111-sayoko-hmac-overlay2\`、`...\data\sayoko-h18725-r111-sayoko-hmac-overlay2\`。

- 条件：`GTBOX_RGSS_INJECT=1`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`、隔离 data/APPDATA、junction；无游戏内按键、无脚本安装。
- 注入：`02:18:37 探针已附加（gameHwnd=0x71490，RGSS300/301 双库探针，HMAC-SHA256 会话 a098f2f280b2dd1f）` → `02:19:08 注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）`。
- **探针层负向认证测试**（外部进程对已加载探针导出的 direct 远程线程调用）：
  | 测试 | 调用 | 返回（int32） | 说明 |
  |---|---|---|---|
  | legacy_run | `GTBoxRgssRun("$game_party.gold.to_s")` | **-2013** | 认证会话建立后旧未认证入口禁用 |
  | reinit | `GTBoxRgssAuthInit(任意32B)` | **-2010** | 会话已锁定，不可被覆盖/重设 |
  | wrong_mac | `GTBoxRgssRunAuth`（MAC=64 个 '0'） | **-2012** | HMAC 校验失败，不执行 Ruby |
- **悬浮层“修改”页**（UIA 元素坐标真实鼠标点击；状态文本由宿主经认证 Eval 回读真实游戏变量）：
  - 初始：`金币 0 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 96 D 标题 (1,0) · 已修改 0 项`。
  - 点 `金钱 +10000` (1199.5,355.5) → `金币 10,000 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 96 D 标题 (1,0) · 已修改 0 项`。
  - 点 `无敌` (1263,368.5) → `金币 10,000 · 无敌 开 · 穿墙 关 · 不遇敌 关 · 移速 1× · … · 已修改 1 项`。
  - 点 `全部恢复默认` (1199,398.5) → `金币 10,000 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · … · 已修改 0 项`。
  - 落盘日志：`02:19:16 悬浮层修改器：金钱 +10000 已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）`；`02:19:20 无敌开关 已执行`；`02:19:24 全部恢复默认…已执行`（均在 HMAC 会话 a098f2f280b2dd1f 下）。
- host-test exit 0；无残留；无 Scripts/Game.ini 改动；sayoko 清单 **4086/450,027,368B same=true**（`r255-t2-rgss-hmac\sayoko-manifest-compare-after-round111.json`）。
- 说明：认证建立后外部 audit 不能再直接 `GTBoxRgssRun` 写 marker（旧入口 -2013，正是设计目标）；本轮真实状态证据 = GTBox 悬浮层 UIA 状态文本（宿主经 HMAC 认证 Eval 回读）+ 探针层负向测试 + 落盘日志。

## 3. 真机验收 B：看门狗故障注入复跑（`r111-watchdog-forcedark`，H 1.88.76，sayoko，`GTBOX_RGSS_WATCHDOG_FORCE_DARK=1`）

```
[02:23:41] 启动加载完成：宿主已显示（sayoko）
[02:23:56] RGSS: 嵌入首帧等待完成：15088ms 后 luma=207.6（纯等待期未采样/未发送输入，游戏自行渲染）
[02:24:00] RGSS: 注入桥开始（sayoko，PID 19116）
[02:24:01] RGSS: 注入桥：画面稳定检测 luma=207.3 streak=2 waitMs=567
[02:24:01] RGSS: 注入桥：探针已附加（gameHwnd=0x614C2，RGSS300/301 双库探针，HMAC-SHA256 会话 46021fafe9c68275）
[02:24:06] WARN  RGSS: 注入桥：注入后画面连续近黑（luma=0.0，streak=5，连续5秒），中止 Ruby 执行并回滚注入客户端（重启游戏可恢复；未写游戏文件）
```
- 无 `注入桥已加载`、无 `live-map` 目录、无残留；认证会话建立 + 看门狗中止/回滚分支在新探针下均正常。

## 4. 门禁与状态

- Debug selftest **1783/1783 PASS**（`r255-t2-rgss-hmac\selftest-debug\logs\selftest-20261230-020912.log`；探针自测确认 40960B、含新导出）。
- H selftest **1782/1782 PASS**（`r255-t2-rgss-hmac\verify\h-selftest\logs\selftest-20261230-022719.log`）。
- H CLI bridge：PID 20848、`echo:h-r111`、exit 0、317ms。
- 三游戏完整清单逐文件一致：sayoko **4086/450,027,368B**、rux **1965/518,701,725B**、HeNTeRia **292/274,799,599B**（`r255-t2-rgss-hmac\*-manifest-compare-after-round111.json`，均 same=true）。
- 产品提交：`89f81120`（HMAC 功能）→ `2ef6675d`（AuthInit 单参数修复）；H 安装 `1.88.76+2ef6675da965506238481543f3d974fc9874bb1e`。
- E dist：复制 1.88.76、移除 1.88.71，保留 **1.88.72–1.88.76 五版**。
- 非推送节点：远端 main 仍 `a6400f84c568523216a32fc67860ab730f0dab64`；下次 Round115。

## 5. 边界与下一步

- HMAC 为 **RGSS 探针层认证会话**：会话密钥仅存于宿主与探针内存（32B 随机），旧未认证入口/legacy agent 在认证后禁用；但同用户且具备进程内存读/调试权限的攻击者仍可读取密钥——不是防调试器级安全。尚未并入 T1 G1 的 HMAC 命名管道/统一会话审计（T2 后续/T6 可继续：将 sessionId/auth 结果写入指标/审计日志，或让 RGSS 命令走 G1 x86 agent 通道）。
- `RgssInjectionClient` 仍无热卸载（边界=游戏进程生命周期）；看门狗仅覆盖注入后 30s；真实“探针导致黑屏”仍未复现。
- rux/HeNTeRia 本轮未重跑（probe 变化是通用认证层；下一轮应至少复跑 rux 悬浮层修改器或标题回归以确认认证层在 RGSS300/不同目标正常；本轮 sayoko 已验证）。
- 下一步 Round112：①rux（RGSS300）在 1.88.76 认证探针下复跑悬浮层修改器/标题回归（覆盖 RGSS300 路径）；②HeNTeRia 场景内或标题回归；③T2 收尾文档/边界；④T3（MZ CDP+G4.1）规划启动；⑤Round115 推送准备（G/E clean、ff、ls-remote 核对）。

## 6. 证据文件清单

- `G:\AI\DeepSeek\gtbox-audit-20261224\r255-t2-rgss-hmac\`：
  - `build\GTBoxRgssProbe32.lpr`、`build\GTBoxRgssProbe32.dll`（SHA `833FCD38…`）
  - `run2\hmac-overlay-result.json`、`run2\ov-*.png`、`run2\*-uia.json`、`hmac-overlay2.out.txt`
  - `watchdog-forcedark.out.txt`（tag `r111-watchdog-forcedark`）
  - `selftest-debug\logs\selftest-20261230-020912.log`、`verify\h-selftest\logs\selftest-20261230-022719.log`、`verify\cli-bridge.out.txt`
  - `{sayoko,rux,hent}-manifest-compare-after-round111.json`、`publish*.log`、`setup*.log`
- 宿主证据/数据：`...\evidence\sayoko-h18725-r111-sayoko-hmac-overlay2\`、`...\data\sayoko-h18725-r111-sayoko-hmac-overlay2\{logs, live-map}`；`...\data\sayoko-h18725-r111-watchdog-forcedark\logs\gtbox-20261230.log`。
- 源码：`experimental\RgssEvalProbe\GTBoxRgssProbe32.lpr`、`src\GTBox.App\Assets\rgss\GTBoxRgssProbe32.dll`、`src\GTBox.App\RgssInjectionClient.cs`、`src\GTBox.App\NativeHostWindow.xaml.cs`、`src\GTBox.App\SelfTest.RgssProbe.cs`。
