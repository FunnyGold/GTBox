# Round372 证据：H1.89.14 sayoko 悬浮层“修改”页 8 按钮第二轮独立进程真实 GTBox UI 验收（r502 vs r500）

- 日期：2027-01-01
- 轮次：Round372（goal round 371 自动轮；审计 **r502**）
- 性质：**T2 真实 GTBox UI 作弊验收第二轮（sayoko 样本）**（操作入口=GTBox 覆盖层“修改”页 8 按钮，UIA 查找+坐标真实点击；注入桥=RGSS 探针远程线程 HMAC-SHA256；真实状态读回+stateDigest 独立重算）；非实验宿主/非 F8/非脚本安装。
- 产品/H：**1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**（未改产品代码/资产，H 未重装；app 74,707,298B SHA `28dec0fa…fa7f8b`，CLI 76,562,345B）。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r502-t2-rgss-sayoko-overlay-cheat-18914-run2`（manifest **64** 文件全部一致）。

## 1. 结论

在 H1.89.14 上用新的独立宿主/游戏进程、独立数据目录和新的 HMAC 会话复验 sayoko 悬浮层“修改”页 8 按钮：**8/8 点击 ok、状态读回与 r500（sayoko 首轮）完全一致、stateDigest 独立重算 8/8 `ALL_MATCH True`**；action+stateDigest 序列与 r500 **完全相同（`seq500==502 True`）**。`hostTestExit=0`、`wmClose=true`、elapsed 174.7s、无残留。

## 2. 环境与操作入口

- H1.89.14；隔离副本 `new-engines2\games\sayoko`；数据/证据/home 标签 `r431-sayoko-18914b`（隔离，已清理）；`GTBOX_RGSS_INJECT=1`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`。
- 操作入口：**GTBox 覆盖层窗口 `GTBox 覆盖层` → “修改”页 8 按钮**（UIA 查找+坐标真实点击；`ov-*.png` + `ov-*-uia.json`）；sayoko 启动即位于 map96「D 标题」(1,0)，未发导航键、未用夹具/脚本替代。
- 注入证据：probe `GTBoxRgssProbe32-0550FE354F4B.dll`、base **247,005,184（0x0EB90000）**；HMAC-SHA256 会话 **`0433fe0494ea46df`**；日志“嵌入首帧等待完成：15072ms（luma=204.9）”“探针已附加（gameHwnd=0x14109C，RGSS300/301 双库探针，HMAC-SHA256 会话 0433fe0494ea46df）”“注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）”；外部 legacy `GTBoxRgssRun` rc **-2013**、`wait=0`。
- 进程：host PID **66604**（`H:\Game\Other\GTBox\GTBox.exe`）；game PID **63376**（`G:\AI\DeepSeek\gtbox-compat-20261221\new-engines2\games\sayoko\Game.exe`，创建时间 **2027-01-01 20:14:50**）；live-map：mapId=96、name=「D 标题」、玩家 (1,0)；`hostRestored=true`、`mapReady=true`、`injectionLoaded=true`。

## 3. 按钮→桥→真实状态读回（8/8，与 r500 相同）

| # | 悬浮层按钮 | 真实状态读回（关键字段） | bridge action | stateDigest | 重算 |
|---|---|---|---|---|---|
| 初始 | — | 金币 0 / 无敌关 / 穿墙关 / 不遇敌关 / 移速1× / 地图96 D 标题 (1,0) / 已修改0 | — | — | — |
| 1 | 金钱+10000 | gold=10000、god/wall/noenc=false、speed=1、modified=0 | `gold_add_10000` | `db66713f0ee3a0a3d6904ae834d9ec71e94acf26180c998f7df4bc0686873278` | True |
| 2 | 无敌 | god=true、modified=1 | `toggle_god` | `27b8665b95218eeab623daf6909db06bc5bc5e8019ec1d5e06891dfd744ca010` | True |
| 3 | 穿墙 | god=true、wall=true、modified=2 | `toggle_wall` | `320a0e2e08933005df1f76a63d82b8233e550e1819105aa6e5cf93f68bf69a03` | True |
| 4 | 全部恢复默认 | gold=10000 保留、全 false、speed=1、modified=0 | `restore_all` | `db66713f0ee3a0a3d6904ae834d9ec71e94acf26180c998f7df4bc0686873278` | True |
| 5 | 不遇敌 | noenc=true、modified=1 | `toggle_no_encounter` | `e22cf670ba1428c353f7052920898d799600882a53beb16f331701d7b0052d88` | True |
| 6 | 移速 2× | noenc=true、speed=2、modified=2 | `speed_set:2` | `082a0abf0fde1341cf98a3e188a6777cadba3c1a126ca3f26843978d8a5e9e55` | True |
| 7 | 移速 4× | speed=4、modified=2 | `speed_set:4` | `012c2ececb4fac3c0bca10eb05bbc738e307a830bab6ebe090b4fe85ed7ad46c` | True |
| 8 | 全部恢复默认 | gold=10000、全 false、speed=1、modified=0 | `restore_all` | `db66713f0ee3a0a3d6904ae834d9ec71e94acf26180c998f7df4bc0686873278` | True |

- 8 次点击事件 `done ok=True`；`sayoko-hmac-overlay-result.json` 03-gold/04-god/05-wall/06-restore/07-noenc/08-speed2/09-speed4/10-restore 均 `ok=true`。
- 宿主动作日志 8 条均为“悬浮层修改器：… 已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）”；无 `Scripts.gtbox.rvdata2`。
- `bridge-audit.jsonl` 10 行：attach（pid 63376）+ 8 action（`initiator=overlay:modifier:button`、result ok、evalRc 0、各 stateDigest）+ disable_skip（target_exited），同一会话 `0433fe0494ea46df`，无密钥/HMAC/脚本正文；`verify_digests.py` 独立重算 **8/8 `ALL_MATCH True`**。
- 地图 96「D 标题」、玩家 (1,0) 全程不变；`hostTestExit=0`、`wmClose=true`、elapsed 174.7s。

## 4. sayoko 两轮对比（r500 / r502，同为 H1.89.14）

| 项 | r500（Round370） | **r502（Round372）** | 一致 |
|---|---|---|---|
| host PID | 51992 | **66604** | 不同（独立宿主进程） |
| game PID | 69180 | **63376** | 不同（独立游戏进程） |
| game 创建时间 | 2027-01-01 19:45:59 | **2027-01-01 20:14:50** | 不同（新启动） |
| probe base | 0x0EB90000 (247,005,184) | **0x0EB90000 (247,005,184)** | 相同（本轮 ASLR 下同址） |
| HMAC sessionId | `ea335ccee69fb3a0` | **`0433fe0494ea46df`** | 不同（独立会话） |
| legacyRun | -2013 | **-2013** | 是 |
| 8 按钮 ok | 8/8 | **8/8** | 是 |
| action+stateDigest 序列 | 8 条 | **完全相同（seq500==502 True）** | 是 |
| 独立重算 | ALL_MATCH True | **ALL_MATCH True** | 是 |
| hostTestExit / elapsed | 0 / 174.2s | **0 / 174.7s** | 均干净 |

## 5. 边界与清理

- 目前 H1.89.14 上 rux 2 轮、sayoko 2 轮、HeNTeRia 1 轮真实 GTBox UI 8 按钮验收；**HeNTeRia 第二轮、多轮 OS 冷重启、强杀/超时矩阵、字体/缺字验收未做**。
- `stateDigest` 是状态字段拼接后的 SHA-256 交叉校验，**不是 HMAC/签名**；RGSS 数据面仍为远程线程 HMAC-SHA256，**未接 G1 命名管道**（Stage2 仍为实验预研）；未写游戏脚本。
- 清理：`new-engines2/data|home|evidence/sayoko-h18725-r431-sayoko-18914b` 已清理；sayoko 副本本轮无写入（最新写入仍 2026-12-29 01:47 `Game.ini`）；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55；无残留进程。
- 本轮未改产品代码/资产/探针（产品探针 40,960B SHA `0550fe35…0909`）；实验 G1 宿主未改（78,509B SHA `a7797d8c…73bd08ea`）。未 Release/未签名；**非推送节点，下一推送节点 Round375**。

## 6. 产物

- `r502/summary.json`、`sayoko-hmac-overlay-result.json`、`bridge-audit.jsonl`、`digest-verification.txt`、`host-data-log-*.log`、`host-run.out.txt`、`run.out.txt`。
- `ov-01-open`、`ov-02-modifier-tab`、`ov-03..10-{before,after}` PNG 与 UIA JSON。
- `live-map/`、`runner-evidence/`、`sayoko_embed_overlay_hmac_audit.py`、`verify_digests.py`、`run-host-test.ps1`、`uia-dump.ps1`、`manifest-sha256.txt`（64 文件）。
