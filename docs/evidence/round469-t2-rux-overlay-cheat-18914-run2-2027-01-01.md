# Round369 证据：H1.89.14 rux 悬浮层“修改”页 8 按钮第二次独立进程真机 UI 验收（r499 vs r498）

- 日期：2027-01-01
- 轮次：Round369（goal round 368 自动轮；审计 **r499**）
- 性质：**T2 真实 GTBox UI 作弊验收第二轮**（操作入口=GTBox 覆盖层“修改”页 8 按钮，UIA 查找+坐标真实点击；注入桥=RGSS 探针远程线程 HMAC-SHA256；真实状态读回+stateDigest 独立重算）；非实验宿主/非 F8/非脚本安装。
- 产品/H：**1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**（本轮未改产品代码/资产，H 未重装；app 74,707,298B SHA `28dec0fa…fa7f8b`，CLI 76,562,345B）。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r499-t2-rgss-statedigest-rux-18914-run2`（manifest **63** 文件全部一致；`ov-01..10` PNG+UIA、live-map、runner-evidence、bridge-audit、digest 校验）。

## 1. 结论

在 H1.89.14 上用新的独立进程/独立数据目录再跑一次 rux 悬浮层“修改”页 8 按钮：**8/8 点击 ok、状态读回与 r498 完全一致、stateDigest 独立重算 8/8 ALL_MATCH True**；action+stateDigest 序列与 r498（H1.89.14 首轮）以及 r429/r430（H1.89.13 两轮）**完全一致（all_equal=True）**。`hostTestExit=0`、`wmClose=true`、elapsed 234.3s、无残留。

## 2. 环境与操作入口

- H1.89.14（`1.89.14+ff210578…`）；隔离 rux 副本；数据/证据/home 标签 `r431-18914d`（隔离，已清理）；`GTBOX_RGSS_INJECT=1`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`。
- 操作入口：**GTBox 覆盖层窗口 `GTBox 覆盖层` → “修改”页 8 按钮**（UIA 查找+坐标真实点击；`ov-*.png` + `ov-*-uia.json`）；真实按键 UP/ENTER/新游戏/对话/输入名进入 Scene_Map（`mapReady=true`，未用夹具/脚本替代）。
- 注入证据：probe `GTBoxRgssProbe32-0550FE354F4B.dll`、base **240,320,512（0x0E530000）**；HMAC-SHA256 会话 **`a005745d740d78eb`**；日志“嵌入首帧等待完成：15079ms”“探针已附加（gameHwnd=0x1C110E，RGSS300/301 双库探针，HMAC-SHA256 会话 a005745d740d78eb）”“注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）”；外部 legacy `GTBoxRgssRun` rc **-2013**、`legacyRun.wait=0`。
- 进程：host PID **59528**（`H:\Game\Other\GTBox\GTBox.exe`）；game PID **65240**（`G:\AI\DeepSeek\gtbox-compat-20261221\new-engines2\games\rux\Game.exe`，创建时间 **2027-01-01 19:28:27**）；live-map：mapId=3 冒険者ギルド、玩家 (20,9)；`hostRestored=true`、`injectionLoaded=true`、`mapReady=true`、`hostTestExit=0`、`wmClose=true`、`elapsedSec=234.3`。

## 3. 按钮→桥→真实状态读回（8/8）

| # | 悬浮层按钮 | 真实状态读回（关键字段） | bridge action | stateDigest（前16…后8） | 重算 |
|---|---|---|---|---|---|
| 初始 | — | 金币 0 / 无敌关 / 穿墙关 / 不遇敌关 / 移速1× / 地图3 (20,9) / 已修改0 | — | — | — |
| 1 | 金钱+10000 | gold=10000、god=false、wall=false、noenc=false、speed=1、modified=0 | `gold_add_10000` | `c5050201…e456b1ed3` | True |
| 2 | 无敌 | god=true、modified=1 | `toggle_god` | `81d43493…c7664539` | True |
| 3 | 穿墙 | god=true、wall=true、modified=2 | `toggle_wall` | `7f9f9f12…f9d2fe0` | True |
| 4 | 全部恢复默认 | gold=10000 保留、全 false、speed=1、modified=0 | `restore_all` | `c5050201…e456b1ed3` | True |
| 5 | 不遇敌 | noenc=true、modified=1 | `toggle_no_encounter` | `8463f8ea…f4c35dd` | True |
| 6 | 移速 2× | noenc=true、speed=2、modified=2 | `speed_set:2` | `7f5d0607…16479d8` | True |
| 7 | 移速 4× | speed=4、modified=2 | `speed_set:4` | `20a86b07…8255dd9` | True |
| 8 | 全部恢复默认 | gold=10000、全 false、speed=1、modified=0 | `restore_all` | `c5050201…e456b1ed3` | True |

- 8 次点击事件 `done ok=True` 全部为真；`rux-hmac-overlay-result.json` 的 03-gold/04-god/05-wall/06-restore/07-noenc/08-speed2/09-speed4/10-restore 均 `ok=true`。
- 宿主动作日志 8 条均为“悬浮层修改器：… 已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）”。
- `bridge-audit.jsonl` 10 行：attach（pid 65240）+ 8 action（`initiator=overlay:modifier:button`、result ok、evalRc 0、各 stateDigest）+ disable_skip（target_exited），同一会话 `a005745d740d78eb`，无密钥/HMAC/脚本正文。
- `verify_digests.py` 独立重算 8/8 `digest_match=True`、`ALL_MATCH True`（`digest-verification.txt`）。

## 4. H1.89.14 同版本两轮对比（r498 / r499）

| 项 | r498（Round368） | **r499（Round369）** | 一致 |
|---|---|---|---|
| H 版本 | 1.89.14 | 1.89.14 | 是 |
| host PID | 61664 | **59528** | 不同（独立宿主进程） |
| game PID | 59984 | **65240** | 不同（独立游戏进程） |
| game 创建时间 | 2027-01-01 19:09:07 | **2027-01-01 19:28:27** | 不同（新启动） |
| probe base | 240,386,048 (0x0E540000) | **240,320,512 (0x0E530000)** | 不同（ASLR） |
| HMAC sessionId | `c7d91153cb5695ee` | **`a005745d740d78eb`** | 不同（独立会话） |
| legacyRun | -2013 | **-2013** | 是 |
| 8 按钮 ok | 8/8 | **8/8** | 是 |
| action+stateDigest 序列 | 8 条 | **相同** | **是** |
| 独立重算 | ALL_MATCH True | **ALL_MATCH True** | 是 |
| hostTestExit / elapsed | 0 / 235.5s | **0 / 234.3s** | 均干净 |

- 四轮（r429/r430 H1.89.13 + r498/r499 H1.89.14）action+stateDigest 序列完全一致（`all_equal=True`）。

## 5. 边界与清理

- 仅 rux 一个样本；H1.89.14 两次独立运行 + H1.89.13 两次；**未做 sayoko/HeNTeRia、多轮 OS 冷重启、强杀/超时矩阵**；未做字体/缺字验收。
- `stateDigest` 是状态字段拼接后的 SHA-256 交叉校验，**不是 HMAC/签名**；RGSS 数据面仍为远程线程 HMAC-SHA256，**未接 G1 命名管道**（Stage2 仍为实验预研）；未写游戏脚本（无 `Scripts.gtbox.rvdata2`）。
- 清理：`new-engines2/data|home|evidence/rux-h18725-r431-18914d` 已清理；rux 隔离副本本轮未产生 `.gtbox/cache` 写入（最新写入保持 2026-12-21 13:23）；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55；无残留进程。
- 本轮未改产品代码/资产/探针（产品探针 40,960B SHA `0550fe35…0909`）；实验 G1 宿主未改（78,509B SHA `a7797d8c…73bd08ea`）。未 Release/未签名；**非推送节点，下一推送节点 Round375**。

## 6. 产物

- `r499/summary.json`、`rux-hmac-overlay-result.json`、`bridge-audit.jsonl`、`digest-verification.txt`、`host-data-log.txt`、`host-run.out.txt`、`run.out.txt`。
- `ov-01-open`、`ov-02-modifier-tab`、`ov-03..10-{before,after}` PNG 与 UIA JSON。
- `live-map/`、`runner-evidence/`（00-executable/00-runtime-process/03-processes/04-before-close/result.json/timeline.txt 等）；`manifest-sha256.txt`（63 文件）。
