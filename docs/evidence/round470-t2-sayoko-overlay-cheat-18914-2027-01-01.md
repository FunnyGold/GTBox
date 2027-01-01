# Round370 证据：H1.89.14 sayoko 悬浮层“修改”页 8 按钮真实 GTBox UI 作弊验收（跨样本）

- 日期：2027-01-01
- 轮次：Round370（goal round 369 自动轮；审计 **r500**）
- 性质：**T2 真实 GTBox UI 作弊验收（第二个游戏样本 sayoko）**（操作入口=GTBox 覆盖层“修改”页 8 按钮，UIA 查找+坐标真实点击；注入桥=RGSS 探针远程线程 HMAC-SHA256；真实状态读回+stateDigest 独立重算）；非实验宿主/非 F8/非脚本安装。
- 产品/H：**1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**（未改产品代码/资产，H 未重装；app 74,707,298B SHA `28dec0fa…fa7f8b`，CLI 76,562,345B）。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r500-t2-rgss-sayoko-overlay-cheat-18914`（manifest **64** 文件全部一致；`ov-01..10` PNG+UIA、live-map、runner-evidence、bridge-audit、digest 校验、审计脚本）。

## 1. 结论

在 H1.89.14 上对隔离 sayoko（RPG Maker VX Ace）执行真实 GTBox 悬浮层“修改”页 8 按钮：**8/8 点击 ok、真实状态文本读回与预期一致、stateDigest 独立重算 8/8 `ALL_MATCH True`**；`hostTestExit=0`、`wmClose=true`、elapsed 174.2s、无残留。sayoko 启动后直接位于地图（mapId 96「D 标题」，玩家 (1,0)），未发导航键、未用夹具/脚本替代作弊入口；legacy 外部 `GTBoxRgssRun` 返回 **-2013**。

## 2. 环境与操作入口

- H1.89.14；隔离副本 `new-engines2\games\sayoko`；数据/证据/home 标签 `r431-sayoko-18914`（隔离，已清理）；`GTBOX_RGSS_INJECT=1`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`。
- 操作入口：**GTBox 覆盖层窗口 `GTBox 覆盖层` → “修改”页 8 按钮**（UIA 查找+坐标真实点击；`ov-*.png` + `ov-*-uia.json`）；真实 click 位于按钮 UIA 矩形中心；未使用键盘注入状态。
- 注入证据：probe `GTBoxRgssProbe32-0550FE354F4B.dll`、base **247,005,184（0x0EB90000）**；HMAC-SHA256 会话 **`ea335ccee69fb3a0`**；日志“嵌入首帧等待完成：15075ms”“探针已附加（gameHwnd=0x531006，RGSS300/301 双库探针，HMAC-SHA256 会话 ea335ccee69fb3a0）”“注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）”；外部 legacy `GTBoxRgssRun` rc **-2013**、`wait=0`。
- 进程：host PID **51992**（`H:\Game\Other\GTBox\GTBox.exe`）；game PID **69180**（`G:\AI\DeepSeek\gtbox-compat-20261221\new-engines2\games\sayoko\Game.exe`，创建时间 **2027-01-01 19:45:59**）；live-map `617f7ce957be3f6082badfd04c981bb8.json`：mapId=96、name=「D 标题」、玩家 (1,0)；`hostRestored=true`、`mapReady=true`、`injectionLoaded=true`。

## 3. 按钮→桥→真实状态读回（8/8）

| # | 悬浮层按钮 | 真实状态文本读回（关键字段） | bridge action | stateDigest | 重算 |
|---|---|---|---|---|---|
| 初始 | — | 金币 0 / 无敌 关 / 穿墙 关 / 不遇敌 关 / 移速 1× / 地图 96 D 标题 (1,0) / 已修改 0 | — | — | — |
| 1 | 金钱+10000 | gold=10000、god=false、wall=false、noenc=false、speed=1、modified=0 | `gold_add_10000` | `db66713f0ee3a0a3d6904ae834d9ec71e94acf26180c998f7df4bc0686873278` | True |
| 2 | 无敌 | god=true、modified=1 | `toggle_god` | `27b8665b95218eeab623daf6909db06bc5bc5e8019ec1d5e06891dfd744ca010` | True |
| 3 | 穿墙 | god=true、wall=true、modified=2 | `toggle_wall` | `320a0e2e08933005df1f76a63d82b8233e550e1819105aa6e5cf93f68bf69a03` | True |
| 4 | 全部恢复默认 | gold=10000 保留、全 false、speed=1、modified=0 | `restore_all` | `db66713f0ee3a0a3d6904ae834d9ec71e94acf26180c998f7df4bc0686873278` | True |
| 5 | 不遇敌 | noenc=true、modified=1 | `toggle_no_encounter` | `e22cf670ba1428c353f7052920898d799600882a53beb16f331701d7b0052d88` | True |
| 6 | 移速 2× | noenc=true、speed=2、modified=2 | `speed_set:2` | `082a0abf0fde1341cf98a3e188a6777cadba3c1a126ca3f26843978d8a5e9e55` | True |
| 7 | 移速 4× | speed=4、modified=2 | `speed_set:4` | `012c2ececb4fac3c0bca10eb05bbc738e307a830bab6ebe090b4fe85ed7ad46c` | True |
| 8 | 全部恢复默认 | gold=10000、全 false、speed=1、modified=0 | `restore_all` | `db66713f0ee3a0a3d6904ae834d9ec71e94acf26180c998f7df4bc0686873278` | True |

- 8 次点击事件 `done ok=True` 全部为真；`sayoko-hmac-overlay-result.json` 的 03-gold/04-god/05-wall/06-restore/07-noenc/08-speed2/09-speed4/10-restore 均 `ok=true`。
- 宿主动作日志 8 条均为“悬浮层修改器：… 已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）”；首次执行前注入桥已加载；无 `Scripts.gtbox.rvdata2`。
- `bridge-audit.jsonl` 10 行：attach（pid 69180）+ 8 action（`initiator=overlay:modifier:button`、result ok、evalRc 0、各 stateDigest）+ disable_skip（target_exited），同一会话 `ea335ccee69fb3a0`，无密钥/HMAC/脚本正文；`verify_digests.py` 独立重算 **8/8 digest_match=True、ALL_MATCH True**。
- 地图 96「D 标题」、玩家 (1,0) 全程不变；`hostTestExit=0`、`wmClose=true`、elapsed 174.2s。

## 4. 与 rux 样本对比

| 项 | rux（r498/r499，H1.89.14） | **sayoko（r500，H1.89.14）** |
|---|---|---|
| game PID | 59984 / 65240 | **69180** |
| probe base | 0x0E540000 / 0x0E530000 | **0x0EB90000** |
| HMAC 会话 | c7d91153cb5695ee / a005745d740d78eb | **ea335ccee69fb3a0** |
| 地图/玩家 | map3 冒険者ギルド (20,9) | **map96 D 标题 (1,0)** |
| 8 条 action 名称 | gold_add_10000,toggle_god,toggle_wall,restore_all,toggle_no_encounter,speed_set:2,speed_set:4,restore_all | **相同（names_equal=True）** |
| stateDigest | 见 r498 | **全部独立重算匹配；与 rux 不同**（因 mapId/mapName/player 不同，预期） |
| 8/8 按钮 + 干净退出 | 是 | **是（hostTestExit=0、174.2s）** |

- `stateDigest` 的 SHA-256 明文规范化串为 `inGame=1;gold=…;god=…;wall=…;noEncounter=…;speed=…;mapId=96;mapName=D 标题;playerX=1;playerY=0;modified=…`（已在 r500 的 `verify_digests.py` 中按状态文本解析 mapName 后重算）。

## 5. 审计脚本适配说明（非产品问题）

- r500 的 `sayoko_embed_overlay_hmac_audit.py` 由 r498 的 rux 脚本派生（15,885B，独立副本）：`-Key sayoko`、数据目录前缀 `sayoko-h18725-`、结果文件 `sayoko-hmac-overlay-result.json`、移除导航按键（sayoko 启动即 map96）、等待 live-map 出现。
- 旧 round252 sayoko harness 用 legacy `GTBoxRgssRun` 写标记文件做独立验证，当前 H1.89.14 的 HMAC 会话会返回 **-2013**；故本脚本删除该标记验证路径，仅保留负向 `GTBoxRgssRun` 检查，真实状态读回改用**悬浮层“修改”页 UIA 状态文本**（与 rux 验收同一口径），并由 `verify_digests.py` 以 mapName 解析结果独立重算 `stateDigest`。
- 本轮未修改产品代码/探针/H，也未改动旧 r252 审计原档。

## 6. 边界与清理

- 两个样本（rux、sayoko）在 H1.89.14 各完成真实 GTBox UI 8 按钮验收；**未做 HeNTeRia、多轮 OS 冷重启、强杀/超时矩阵、字体/缺字验收**。
- `stateDigest` 是状态字段拼接后的 SHA-256 交叉校验，**不是 HMAC/签名**；RGSS 数据面仍为远程线程 HMAC-SHA256，**未接 G1 命名管道**（Stage2 仍为实验预研）；未写游戏脚本（无 `Scripts.gtbox.rvdata2`）。
- 清理：`new-engines2/data|home|evidence/sayoko-h18725-r431-sayoko-18914` 已清理；sayoko 隔离副本本轮无写入（最新写入仍 2026-12-29 01:47 `Game.ini`）；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55；无残留进程。
- 未 Release/未签名；**非推送节点，下一推送节点 Round375**。

## 7. 产物

- `r500/summary.json`、`sayoko-hmac-overlay-result.json`、`bridge-audit.jsonl`、`digest-verification.txt`、`host-data-log-*.log`、`host-run.out.txt`、`run.out.txt`。
- `ov-01-open`、`ov-02-modifier-tab`、`ov-03..10-{before,after}` PNG 与 UIA JSON。
- `live-map/617f7ce957be3f6082badfd04c981bb8.json`、`runner-evidence/`（00-executable/00-runtime-process/03-processes/04-before-close/result.json/timeline.txt 等）、`sayoko_embed_overlay_hmac_audit.py`、`verify_digests.py`、`run-host-test.ps1`、`uia-dump.ps1`、`manifest-sha256.txt`（64 文件）。
