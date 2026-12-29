# GTBox 1.88.76 发布说明（Round111，本地，未推送/未 Release/未签名）

日期：2026-12-30
性质：**注入主线**（T2 收尾：RGSS 探针层 **HMAC-SHA256 认证会话**；旧未认证入口禁用；真机验证悬浮层修改器经认证 Eval 生效 + 负向认证测试 + 看门狗故障注入复跑）
上次 GitHub 推送：Round105（`a6400f84`）；下次推送节点：Round115。

## 变更（提交 `2ef6675d`；`89f81120` → `2ef6675d`，1.88.76）

### 1. RGSS 探针 `GTBoxRgssProbe32.dll`（FPC 重建，40,960B，SHA-256 `833FCD383330A58BDD3F795DE075F7BBAD8A46C360FC5B0AF8614CD4B631AA1E`）
`experimental/RgssEvalProbe/GTBoxRgssProbe32.lpr` 新增：
- `GTBoxRgssAuthInit(Key: PAnsiChar): LongInt; stdcall;`（**单参数**，仅 32 字节密钥指针；一次性建立会话：已建立后再次 Init 返回 `-2010`，Key=nil 返回 `-2015`）。
- `GTBoxRgssRunAuth(ReqPtr: Pointer): LongInt; stdcall;`（单参数；请求结构 `Magic=$47545541, Script, Mac, MacLen=64`；对脚本 UTF-8 字节（不含结尾 NUL）计算 HMAC-SHA256（Win32 CryptoAPI `PROV_RSA_AES/CRYPT_VERIFYCONTEXT/CALG_SHA_256`），与 64 字符小写十六进制 MAC 常量时间比较后，才在主线程执行 RGSSEval）。
  拒绝码：`-2011` 未认证；`-2012` MAC 不匹配；`-2014` HMAC 内部错误；`-2016` 请求非法；`-2017` 指针/MacLen 非法；`-2018` 脚本过长。
- 认证会话建立后：旧 `GTBoxRgssRun` 一律返回 `-2013`；旧 `GTBoxAgentProcess` 返回 `Result2=100009`（禁用旁路）。
- 踩坑修复：`GTBoxRgssAuthInit` 初版为双参数 `(Key, KeyLen)`，而 `CreateRemoteThread` 只能传一个参数（KeyLen 为垃圾）→ 返回 `-2015`；改为单参数（固定 32 字节）后通过（`2ef6675d`）。

### 2. 宿主 `RgssInjectionClient`
- `TryAttach`：LoadLibraryW 成功后生成 32B 随机会话密钥 + 8B sessionId → 远程 `GTBoxRgssAuthInit(key)`；失败则日志 `RGSS 探针认证会话初始化失败（code=…）；拒绝使用未认证旧入口` 并返回 null（**不回退旧入口**）。
- `Eval`：对脚本 UTF-8 字节计算 `HMACSHA256(会话密钥)` → 组装远程块（脚本+NUL、64 字符 MAC、`TAuthRequest`）→ 远程 `GTBoxRgssRunAuth`；保留串行锁；返回 RGSSEval/认证码。
- 日志：`注入桥：探针已附加（gameHwnd=0x…，RGSS300/301 双库探针，HMAC-SHA256 会话 <sid>）`。
- 探针自测增加新导出检查（`GTBoxRgssAuthInit`/`GTBoxRgssRunAuth`）。

## 真机验收（H 1.88.76+2ef6675d…，`GTBOX_RGSS_INJECT=1`，无脚本安装）

### A. sayoko 悬浮层修改器 + 认证负向测试（`r111-sayoko-hmac-overlay2`，audit `r255-t2-rgss-hmac\run2`）

- 注入加载：`02:18:37 探针已附加（gameHwnd=0x71490，…，HMAC-SHA256 会话 a098f2f280b2dd1f）` → `02:19:08 注入桥已加载`。
- 探针层负向测试（外部进程调用注入探针导出）：
  - 旧 `GTBoxRgssRun("$game_party.gold.to_s")` → **-2013**（认证会话建立后禁用）；
  - 再次 `GTBoxRgssAuthInit(随机32B)` → **-2010**（会话锁定，不可覆盖）；
  - `GTBoxRgssRunAuth` 使用错误 MAC（64 个 '0'）→ **-2012**（MAC 校验拒绝）。
- 悬浮层“修改”页（真实鼠标点击 UIA 元素；状态由宿主经**认证 Eval** 回读）：
  - 初始：`金币 0 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 96 D 标题 (1,0) · 已修改 0 项`。
  - 点 `金钱 +10000` (1199.5,355.5) → 状态 `金币 10,000 · 无敌 关 · …`。
  - 点 `无敌` (1263,368.5) → 状态 `金币 10,000 · 无敌 开 · 穿墙 关 · 不遇敌 关 · 移速 1× · … · 已修改 1 项`。
  - 点 `全部恢复默认` (1199,398.5) → 状态 `金币 10,000 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · … · 已修改 0 项`。
  - 日志：`02:19:16 金钱 +10000 已执行…RGSSEval=0`、`02:19:20 无敌开关 已执行`、`02:19:24 全部恢复默认…已执行`（均经 `RgssInjectionClient.Eval` → 认证 `GTBoxRgssRunAuth`）。
- host-test exit 0；无残留；无 Scripts/Game.ini 改动；sayoko 清单 **4086/450,027,368B same=true**。
- 说明：认证建立后旧 `GTBoxRgssRun` 禁用，故外部 audit 不再能直接 RGSSEval 写 marker；本机读回证据=GTBox 悬浮层 UIA 状态文本（宿主经认证通道回读真实游戏变量）+ 探针层负向测试 + 落盘日志。

### B. 看门狗故障注入复跑（`r111-watchdog-forcedark`，H 1.88.76，sayoko，`GTBOX_RGSS_WATCHDOG_FORCE_DARK=1`）

```
[02:23:56] 嵌入首帧等待完成：15088ms 后 luma=207.6（…游戏自行渲染）
[02:24:01] 注入桥：探针已附加（gameHwnd=0x614C2，…，HMAC-SHA256 会话 46021fafe9c68275）
[02:24:06] WARN 注入桥：注入后画面连续近黑（luma=0.0，streak=5，连续5秒），中止 Ruby 执行并回滚注入客户端（重启游戏可恢复；未写游戏文件）
```
- 无 `注入桥已加载`、无 `live-map` 目录、无残留；认证会话 + 看门狗中止/回滚在新探针上均正常。

## 门禁与状态

- Debug selftest **1783/1783 PASS**（`r255-t2-rgss-hmac\selftest-debug\logs\selftest-20261230-020912.log`）；H selftest **1782/1782 PASS**（`r255-t2-rgss-hmac\verify\h-selftest\logs\selftest-20261230-022719.log`）。
- H CLI bridge：PID 20848、`echo:h-r111`、exit 0、317ms。
- 三游戏清单逐文件一致：sayoko **4086/450,027,368B**、rux **1965/518,701,725B**、HeNTeRia **292/274,799,599B**（`r255-t2-rgss-hmac\*-manifest-compare-after-round111.json`，均 same=true）。
- H 安装：`1.88.76+2ef6675da965506238481543f3d974fc9874bb1e`；E dist 保留 **1.88.72–1.88.76 五版**（移除 1.88.71）；G/E 同步 clean；未 push（远端 main 仍 `a6400f84…`，下次 Round115）。

## 边界

- 本次 HMAC 为 **RGSS 探针层认证会话**（会话密钥仅存于宿主与探针内存；同用户且拥有进程内存读/调试权限的攻击者仍可读取密钥，不属于防调试器级安全）；尚未并入 T1 G1 的 HMAC 命名管道/会话审计（统一桥仍待后续）。
- `RgssInjectionClient` 仍无热卸载（边界=游戏进程生命周期）；看门狗仅覆盖注入后 30s；真实“探针导致黑屏”仍未复现。
- 未 Release/未签名/未推送（下次 Round115）。
