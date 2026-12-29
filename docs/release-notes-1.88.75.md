# GTBox 1.88.75 发布说明（Round110，本地，未推送/未 Release/未签名）

日期：2026-12-30
性质：**注入主线**（T2：rux 场景内悬浮层修改器真机验收 + 注入后看门狗故障注入验证 + T2 收尾评估）
上次 GitHub 推送：Round105（`a6400f84`）；下次推送节点：Round115。

## 变更（提交 `be79a287`，1.88.75）

- `NativeHostWindow.InitRgssInjectionAsync` 注入后 30s 稳定等待循环加入**诊断故障注入开关**：`GTBOX_RGSS_WATCHDOG_FORCE_DARK=1` 时在探针附加后把亮度采样强制为 0.0，用于真实验证“注入后画面连续近黑（<15）5 秒 → 中止 Ruby 执行并回滚注入客户端”分支；默认未设置、不影响真实亮度判定与其它路径。
- 版本号 bump 到 1.88.75（六文件）。

> 其余产品逻辑与 1.88.74 相同；本轮 rux 场景内验收在 H 1.88.74+e83c7c33 上完成（同一产品逻辑；1.88.75 仅增加上述诊断开关）。

## 真机验收 A：rux 进入可操作 Scene_Map 后悬浮层修改器（`r110-rux-overlay-modifier3`，H 1.88.74+e83c7c33，inject=1，无脚本安装）

- 启动：H 嵌入 rux；首帧等待 15070ms 后 luma=126.2；`注入桥已加载`（01:04:43，未修改游戏文件）；真实按键 UP+ENTER 进新游戏（**未用 fallback 夹具**，`navFallback=false`）；进入新游戏时宿主短暂最小化约 15s（全屏/显示模式切换），脚本等待宿主/游戏窗口恢复（hostRect 320,110,1600,970；gameRect 412,140,1508,962）后再操作悬浮层。
- `live-map` 真实生成：`f1017ad9dee8dc1ef7fe26fe8d533d65.json`（地图 #3「冒険者ギルド」25×20、player(20,9)）。
- 实点悬浮球打开覆盖层（rect 1514,194,1578,238 → 1148,194,1578,754）→ 点“修改”tab；UIA 状态：`金币 0 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 3 冒険者ギルド (20,9) · 已修改 0 项`。
- 操作入口均为 GTBox 悬浮层按钮（UIA 元素坐标真实鼠标点击）+ 独立 RGSSEval 回读核验：

| 点击悬浮层按钮（坐标） | 悬浮层状态（UIA） | 独立 RGSSEval 回读 |
|---|---|---|
| 基线 | 金币 0 / 无敌 关 / 穿墙 关 / 已修改 0 项 | gold=0, god=false, wall=false |
| `金钱 +10000` (1199.5,368.5) | `金币 10,000 · …` | **gold=10000** |
| `无敌` (1263,368.5) | `金币 10,000 · 无敌 开 · … · 已修改 1 项` | **god=true** |
| `穿墙` (1306,368.5) | `… 无敌 开 · 穿墙 开 · … · 已修改 2 项` | **wall=true**, god=true |
| `全部恢复默认` (1199,398.5) | `金币 10,000 · 无敌 关 · 穿墙 关 · … · 已修改 0 项` | **gold=10000 保留, god=false, wall=false** |

- 落盘日志（01:05:52/57、01:06:02/08）：`悬浮层修改器：金钱 +10000 / 无敌开关 / 穿墙开关 / 全部恢复默认… 已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）`。
- host-test exit 0；无残留；无 Scripts/Game.ini 改动；rux 清单 **1965/518,701,725B same=true**。

## 真机验收 B：注入后看门狗故障注入（`r110-watchdog-forcedark`，H 1.88.75+be79a287…，sayoko）

条件：`GTBOX_RGSS_INJECT=1` + `GTBOX_RGSS_WATCHDOG_FORCE_DARK=1`；真实进程/探针/30s 稳定等待循环，仅将注入后亮度采样强制为 0.0（故障注入，不是实际渲染黑屏）。

落盘日志：
```
[01:20:14] 启动加载完成：宿主已显示（sayoko）
[01:20:29] RGSS: 嵌入首帧等待完成：15092ms 后 luma=207.2（纯等待期未采样/未发送输入，游戏自行渲染）
[01:20:33] RGSS: 注入桥开始（sayoko，PID 47780）
[01:20:33] RGSS: 注入桥：画面稳定检测 luma=207.6 streak=2 waitMs=577
[01:20:33] RGSS: 注入桥：探针已附加（gameHwnd=0x3A07AE，RGSS300/301 双库探针）
[01:20:39] WARN  RGSS: 注入桥：注入后画面连续近黑（luma=0.0，streak=5，连续5秒），中止 Ruby 执行并回滚注入客户端（重启游戏可恢复；未写游戏文件）
```
- 验证：**无** `30s 稳定等待完成` / **无** `注入桥已加载`；`live-map` 目录**不存在**（Ruby 未执行）；host-test 正常关闭（gameGone 386ms/hostGone 388ms）；无残留。看门狗中止与回滚分支真实走到。

## T2 收尾评估（详见证据 round254 §4）

- **G1/HMAC 统一桥**：RGSS 路径仍为同用户进程边界内未认证的远程线程 Eval（`GTBoxRgssRun`），未接 T1 G1 的 HMAC 命名管道；设计建议下一步在探针层增加 `GTBoxRgssAuthInit(key)` + `GTBoxRgssRunAuth(script, HMAC-SHA256)`（FPC 重建探针 + C# 客户端随机会话密钥/HMACSHA256 + 拒绝码），预计 1–2 轮；之后再评估统一 G1 会话审计。
- **`RgssInjectionClient` 卸载边界**：`Dispose` 仅关句柄；探针 DLL 与注入 Ruby 的 aliases/hooks（GTBoxCheats、Game_Battler/Game_Player/Game_CharacterBase/Scene_Map 钩子）驻留，无安全热卸载；当前边界=随游戏进程退出释放；看门狗“回滚”=停止 Eval + 释放客户端句柄（DLL 已加载但保持惰性）。安全热卸载需要 Ruby 侧 deactivate 还原 aliases + 远程 FreeLibrary，风险高，列为后续评估项。
- **看门狗真实触发**：本轮已用故障注入验证中止/回滚分支；真实“探针导致黑屏”在 sayoko/rux/HeNTeRia 测试中未再观察到（附加后画面均保持亮）。

## 门禁与状态

- Debug selftest **1783/1783 PASS**（`r254-t2-closeout\selftest-debug\logs\selftest-20261230-011223.log`）；H selftest **1782/1782 PASS**（`r254-t2-closeout\verify\h-selftest\logs\selftest-20261230-012356.log`）。
- H CLI bridge：PID 29192、`echo:h-r110`、exit 0、335ms。
- 三游戏完整清单逐文件一致：sayoko **4086/450,027,368B**、rux **1965/518,701,725B**、HeNTeRia **292/274,799,599B**（`r254-t2-closeout\*-manifest-compare-after-round110.json`，均 same=true）。
- H 安装：`1.88.75+be79a287d6193a8dc778d365b65215c520634305`；E dist 保留 **1.88.71–1.88.75 五版**（移除 1.88.70）；G/E 同步 clean；未 push（远端 main 仍 `a6400f84…`，下次 Round115）。

## 边界

- 本轮 rux 验收为“新游戏开场后处于 Scene_Map（带开场对话）”状态下的悬浮层修改器操作（地图 3、player(20,9)）；未继续推进到对话结束/自由行走；未跑 HeNTeRia 场景内修改器。
- 看门狗为故障注入（强制亮度 0），非真实探针黑屏；真实黑屏触发仍未观察到。
- 未接 G1/HMAC；无探针热卸载；未 Release/未签名/未推送（下次 Round115）。
