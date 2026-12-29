# Round110 证据（注入主线，T2 收尾）：rux 场景内悬浮层修改器真机验收 + 注入后看门狗故障注入 + G1/HMAC/卸载边界评估（1.88.75）

日期：2026-12-30 00:3x–01:3x（Asia/Shanghai）
轮次：Round 110（goal round 112；承接 Round109；非推送节点，下次 Round115）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r253-t2-rux-overlay-modifier`、`...\r254-t2-closeout`
版本：**1.88.75**（产品提交 `be79a287`；H 安装 `1.88.75+be79a287d6193a8dc778d365b65215c520634305`）
本轮性质：**注入主线（T2）**，口径不变：作弊必须经 GTBox 悬浮层 UI 按钮 → 注入桥 → 回读真实状态；游戏内 F8/脚本安装不计入。

## 1. 目标

Round110 计划：①rux 进入可操作 Scene_Map 后悬浮层修改器验收；②T2 收尾：G1/HMAC 统一桥评估、`RgssInjectionClient` 卸载边界、看门狗真实触发路径。

## 2. rux 场景内悬浮层修改器真机验收（`r110-rux-overlay-modifier3`，H 1.88.74+e83c7c33）

> 该验收在 1.88.74 上完成（1.88.75 仅增加看门狗故障注入诊断开关，作弊/悬浮层逻辑未变）。

条件：`GTBOX_RGSS_INJECT=1`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`、隔离 data/APPDATA、junction；无脚本安装/无游戏内 F8 按键。审计：`r253-t2-rux-overlay-modifier\run3\rux-overlay-modifier-result.json`、`run3\ov-*.png`、`run3\*.json`（UIA）、`rux-overlay-modifier3.out.txt`；宿主证据 `...\evidence\rux-h18725-r110-rux-overlay-modifier3\`。

### 2.1 导航与宿主恢复
- 启动/注入：首帧等待 15070ms 后 luma=126.2；`01:04:43 注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）`。
- 真实按键 UP + ENTER 进新游戏（**未使用 `DataManager.setup_new_game/SceneManager.goto` fallback**；脚本结果 `navFallback=false`）。
- 踩坑：rux 进新游戏时切全屏/显示模式，宿主被最小化约 15s（`icon=True, rect=-32000`；Round103 同现象）；首版脚本在宿主最小化时点悬浮层（64×44 黑图）失败并报“修改 tab not found”。修正脚本：进新游戏后轮询 `IsIconic/GetWindowRect` 等宿主+游戏子窗恢复可见（hostRect 320,110,1600,970；gameRect 412,140,1508,962；脚本时刻 135.47s），再操作悬浮层；`overlay open attempts` attempt 1：1514,194,1578,238 → **1148,194,1578,754** 成功展开。
- `live-map` 真实生成：`data\rux-h18725-r110-rux-overlay-modifier3\live-map\f1017ad9dee8dc1ef7fe26fe8d533d65.json`（地图 **#3「冒険者ギルド」25×20**、player(20,9)）。
- 说明：此时游戏处于新游戏开场的 `Scene_Map`（地图 3、带开场对话事件，未继续推进到对话结束/自由行走）。

### 2.2 悬浮层“修改”页操作与回读（全部 UIA 元素坐标真实鼠标点击）

初始状态（UIA）：`金币 0 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 3 冒険者ギルド (20,9) · 已修改 0 项`；独立 RGSSEval 基线：gold=0、god=false、wall=false。

| 点击的悬浮层按钮（坐标） | 悬浮层状态文本（UIA） | 独立 RGSSEval 回读 |
|---|---|---|
| `金钱 +10000` (1199.5,368.5) | `金币 10,000 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 3 冒険者ギルド (20,9) · 已修改 0 项` | **gold 0→10000** |
| `无敌` (1263,368.5) | `金币 10,000 · 无敌 开 · 穿墙 关 · … · 已修改 1 项` | **god false→true** |
| `穿墙` (1306,368.5) | `金币 10,000 · 无敌 开 · 穿墙 开 · 不遇敌 关 · 移速 1× · … · 已修改 2 项` | **wall false→true**（god=true） |
| `全部恢复默认` (1199,398.5) | `金币 10,000 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 3 冒険者ギルド (20,9) · 已修改 0 项` | **gold=10000 保留, god=false, wall=false** |

落盘日志：
```
[01:04:43] RGSS: 注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）
[01:05:52] RGSS: 悬浮层修改器：金钱 +10000 已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）
[01:05:57] RGSS: 悬浮层修改器：无敌开关 已执行（…RGSSEval=0；未写脚本）
[01:06:02] RGSS: 悬浮层修改器：穿墙开关 已执行（…RGSSEval=0；未写脚本）
[01:06:08] RGSS: 悬浮层修改器：全部恢复默认（无敌/穿墙/不遇敌/移速） 已执行（…RGSSEval=0；未写脚本）
```
- host-test exit 0；无残留；无 Scripts/Game.ini 改动；rux 完整清单 **1965/518,701,725B same=true**（`r254-t2-closeout\rux-manifest-compare-after-round110.json`）。
- 结论：rux 从“仅标题画面回归”推进到**场景内（Scene_Map）悬浮层修改器真机通过**。

## 3. 注入后看门狗故障注入（`r110-watchdog-forcedark`，H 1.88.75+be79a287…，sayoko）

- 代码（`NativeHostWindow.InitRgssInjectionAsync` 30s 稳定等待循环）：`GTBOX_RGSS_WATCHDOG_FORCE_DARK=1` 时探针附加后把亮度采样强制为 0.0（故障注入，默认不设置；不影响首帧等待与其它路径），用于真实走“注入后连续近黑 5 秒 → 中止 Ruby/回滚客户端”分支。
- 运行：`run-host-test -Key sayoko -SampleOffsets 999 -WaitSec 80 -Tag r110-watchdog-forcedark`，env `GTBOX_RGSS_INJECT=1` + `GTBOX_RGSS_WATCHDOG_FORCE_DARK=1`。
- 落盘日志（`data\sayoko-h18725-r110-watchdog-forcedark\logs\`）：
```
[01:20:14] 启动加载完成：宿主已显示（sayoko，窗口 1280×860 DIP，位置 320,110）。
[01:20:29] RGSS: 嵌入首帧等待完成：15092ms 后 luma=207.2（纯等待期未采样/未发送输入，游戏自行渲染）
[01:20:33] RGSS: 注入桥开始（sayoko，PID 47780）：等待游戏画面稳定后加载探针
[01:20:33] RGSS: 注入桥：画面稳定检测 luma=207.6 streak=2 waitMs=577
[01:20:33] RGSS: 注入桥：探针已附加（gameHwnd=0x3A07AE，RGSS300/301 双库探针）
[01:20:39] WARN  RGSS: 注入桥：注入后画面连续近黑（luma=0.0，streak=5，连续5秒），中止 Ruby 执行并回滚注入客户端（重启游戏可恢复；未写游戏文件）
```
- 验证：**无** `30s 稳定等待完成`、**无** `注入桥已加载`；`live-map` 目录**不存在**（Ruby 未执行）；host-test 正常关闭（gameGone 386ms/hostGone 388ms）；无残留；清单 sayoko **4086/450,027,368B same=true**。
- 性质说明：这是**故障注入**（真实进程/真实探针/真实看门狗循环，强制亮度采样 0），不是实际渲染黑屏；真实“探针导致黑屏”在 sayoko/rux/HeNTeRia 测试中仍未见。该测试验证了看门狗中止/回滚分支的真实代码路径与结果。

## 4. T2 收尾评估（设计/边界，尚未实现项如实列出）

### 4.1 RGSS 桥接统一 G1 桥 / 会话 token / HMAC 审计 — 现状与设计建议
- 现状：`RgssInjectionClient.TryAttach` 通过远程 `LoadLibraryW` + `CreateRemoteThread` 调 `GTBoxRgssRun`（探针导出）；`Eval` 只把 Ruby 字符串指针交给探针（探针把脚本拷入静态缓冲、临时子类化窗口 `SendMessageTimeout(WM_APP+77)` 在主线程调 `RGSSEval`），**无会话 token、无 HMAC、无白名单/命令审计**；与 T1 G1 的 HMAC 命名管道会话（Rust bootstrap）相互独立。当前 `TryAttach` 需要 PROCESS_CREATE_THREAD/VM_OPERATION/VM_WRITE 等权限（同用户进程边界内）；未发现跨用户越权路径，但确实缺少“G1 级”认证与审计。
- 建议方案 A（推荐，最小真实 HMAC，1–2 轮可落地）：
  1) FPC 探针增加导出：`GTBoxRgssAuthInit(KeyPtr, KeyLen): LongInt`（宿主注入后立即调用，探针保存会话密钥与 sessionId；返回 0=ok）、`GTBoxRgssRunAuth(ScriptPtr, MacPtr, MacLen): LongInt`（校验 HMAC-SHA256(key, scriptBytes) 后才执行；失败返回 -2001/-2002 等，不执行 Ruby）。
  2) 宿主：`RgssInjectionClient.TryAttach` 后用 `RandomNumberGenerator` 生成 32B 会话密钥，远程线程调用 `GTBoxRgssAuthInit`；每次 `Eval` 用 `HMACSHA256` 计算脚本 UTF-8 字节 MAC，调用 `GTBoxRgssRunAuth`；保留旧 `GTBoxRgssRun` 仅作 Init 前兼容或直接禁用；日志记录 sessionId/auth 成功/失败计数；失败明确向上抛出（现有 Execute/ReadState 逻辑不变）。
  3) 探针 HMAC：可用 Win32 CryptoAPI（advapi32 `CryptAcquireContext/CryptCreateHash(CALG_SHA_256)/CryptHashData/CryptGetHashParam`）或纯 Pascal SHA-256+HMAC；用 FPC ASCII 工具链重建 `GTBoxRgssProbe32.dll`，替换 `Assets\rgss` 并重新嵌入；自测 HMAC 向量/错误 MAC 拒绝/无 Init 拒绝；真机复跑 sayoko/rux 悬浮层修改器 + 看门狗故障注入。
  4) 之后可把 sessionId/HMAC 审计字段并入两侧日志/指标，评估是否进一步统一到 G1 命名管道（方案 B：在 WOW64 游戏内运行 x86 版 G1 bootstrap/agent 作为 RGSS 命令代理；工作量大，留待 T2/T6）。
- 结论：截至 Round110，**RGSS 路径尚未接统一 G1/HMAC 审计**；不得对外宣称已认证；建议 Round111 实施方案 A。

### 4.2 `RgssInjectionClient` 卸载边界
- 现状：`Dispose()` 只 `CloseHandle(_hProcess)`；探针 DLL 仍驻留；注入 Ruby 已定义 `::GTBoxCheats`、alias 了 `Game_Battler#execute_damage`、`Game_Player#passable?/update_encounter`、`Game_CharacterBase#real_move_speed`、`Scene_Map#update`（F8/MapProbe hook）等——若远程 `FreeLibrary` 会导致仍在执行/被引用的代码段释放 → 崩溃/异常风险。
- 当前安全边界：**探针生命周期 = 游戏进程生命周期**；宿主 owned 会话关闭（结束游戏）随进程释放；adopt-existing 断开时 DLL 仍驻留到游戏自然退出；看门狗“回滚”=停止后续 `Eval` + 释放客户端句柄（探针保持惰性，不再执行 Ruby；`_rgssInject` 置空，悬浮层修改器回到“等待注入桥”禁用态）。
- 热卸载设计（后续，需专门一轮）：注入 Ruby 增加 `deactivate`（还原 aliases、移除 Scene_Map hook/F8/MapProbe、清理常量与状态）→ 等一帧确认无代码引用 → 宿主远程线程 `FreeLibrary(probeBase)`；风险高、收益有限（owned 会话关闭即释放），建议列为 T2/T6 可选评估项，不作为近期主线。当前边界已在文档明确：**不支持热卸载**。

### 4.3 看门狗真实触发路径评估
- 代码路径：`_rgssInject` 创建后、30s 稳定等待循环中每秒 `TryRgssLumaAsync`；`luma>=0 && luma<15` 连续 5 次 → 写 WARN 日志并 return（`handedOver=false` → finally Dispose 客户端；不执行 Ruby）；`luma<0`（屏外/采样失败）不计数（1.88.69 修复）；`luma>=15` 清零。
- 真实触发：本轮用 `GTBOX_RGSS_WATCHDOG_FORCE_DARK=1` 故障注入验证了中止/回滚分支（§3）；真实渲染黑屏未复现（sayoko/rux/HeNTeRia 附加后保持亮屏）。后续如需真实触发，可考虑在隔离测试副本上用“探针加载后实际阻塞/黑屏”的条件样本（未找到）；当前以故障注入 + 代码审查作为验证。
- 残余：看门狗仅覆盖注入后 30s 窗口；30s 之后若发生黑屏无看门狗（依赖重嵌/看门狗仅此时段）；是否延长/周期化留待 T2 后续评估。

## 5. 门禁与状态

- Debug selftest **1783/1783 PASS**（`r254-t2-closeout\selftest-debug\logs\selftest-20261230-011223.log`）。
- H 1.88.75 selftest **1782/1782 PASS**（`r254-t2-closeout\verify\h-selftest\logs\selftest-20261230-012356.log`）。
- H CLI bridge：PID 29192、`echo:h-r110`、targetExit 0、335ms。
- 三游戏完整清单逐文件一致：sayoko **4086/450,027,368B**、rux **1965/518,701,725B**、HeNTeRia **292/274,799,599B**（`r254-t2-closeout\{sayoko,rux,hent}-manifest-compare-after-round110.json`，均 same=true）。
- 产品提交：`be79a287`（1.88.75）；H 安装 `1.88.75+be79a287d6193a8dc778d365b65215c520634305`。
- E dist：复制 1.88.75（Setup/zip/win-x64），移除 1.88.70，保留 **1.88.71–1.88.75 五版**。
- 非推送节点：远端 main 仍 `a6400f84c568523216a32fc67860ab730f0dab64`；下次 Round115。

## 6. 边界与下一步

- rux 验收在“Scene_Map 开场对话”状态完成（地图 3、player(20,9)），未推进到对话结束/自由行走；HeNTeRia 未做场景内修改器（沿用标题画面回归）。
- 看门狗为故障注入；真实探针黑屏未复现；RGSS 尚未接 G1/HMAC；无热卸载。
- 下一步 Round111：①实施 §4.1 方案 A（探针 HMAC 认证 `GTBoxRgssAuthInit/GTBoxRgssRunAuth` + 宿主 HMACSHA256 + 重建探针 + selftest + 真机复跑 sayoko 悬浮层与看门狗故障注入）；②如时间允许，继续 rux 对话后/HeNTeRia 场景内验收；③T3（MZ CDP + G4.1）规划；④Round115 推送前收尾（G/E clean、ff 同步、ls-remote 核对）。

## 7. 证据文件清单

- 审计根 `G:\AI\DeepSeek\gtbox-audit-20261224\r253-t2-rux-overlay-modifier\`：`run3\rux-overlay-modifier-result.json`、`run3\ov-*.png`、`run3\*-uia.json`、`run3\markers\*.txt`、`rux-overlay-modifier3.out.txt`（run/run2 为导航/等待宿主恢复修正过程）。
- 审计根 `G:\AI\DeepSeek\gtbox-audit-20261224\r254-t2-closeout\`：`watchdog-forcedark.out.txt`、`selftest-debug\logs\selftest-20261230-011223.log`、`verify\h-selftest\logs\selftest-20261230-012356.log`、`verify\cli-bridge.out.txt`、`{sayoko,rux,hent}-manifest-compare-after-round110.json`、`publish*.log`、`setup*.log`。
- 宿主证据/数据：`...\evidence\rux-h18725-r110-rux-overlay-modifier3\`、`...\data\rux-h18725-r110-rux-overlay-modifier3\{live-map\f1017ad9….json, logs\gtbox-20261230.log}`；`...\data\sayoko-h18725-r110-watchdog-forcedark\logs\gtbox-20261230.log`。
