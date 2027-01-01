# Round373 证据：H1.89.14 HeNTeRia 悬浮层“修改”页 8 按钮第二轮独立进程真实 GTBox UI 验收（r503 vs r501）

- 日期：2027-01-01
- 轮次：Round373（goal round 372 自动轮；审计 **r503**）
- 性质：**T2 真实 GTBox UI 作弊验收第二轮（HeNTeRia 样本）**（操作入口=GTBox 覆盖层“修改”页 8 按钮，UIA 查找+坐标真实点击；注入桥=RGSS 探针远程线程 HMAC-SHA256；真实状态读回+stateDigest 独立重算）；非实验宿主/非 F8/非脚本安装。
- 产品/H：**1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**（未改产品代码/资产，H 未重装；app 74,707,298B SHA `28dec0fa…fa7f8b`，CLI 76,562,345B）。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r503-t2-rgss-hent-overlay-cheat-18914-run2`（manifest **64** 文件全部一致）。

## 1. 结论

在 H1.89.14 上用新的独立宿主/游戏进程、独立数据目录和新的 HMAC 会话复验 HeNTeRia 悬浮层“修改”页 8 按钮：**8/8 点击 ok、状态读回与 r501（HeNTeRia 首轮）完全一致、stateDigest 独立重算 8/8 `ALL_MATCH True`**；action+stateDigest 序列与 r501 **完全相同（`seq501==503 True`）**。`hostTestExit=0`、`wmClose=true`、elapsed 175.1s、无残留。

## 2. 环境与操作入口

- H1.89.14；隔离副本 `new-engines2\games\hent`；数据/证据/home 标签 `r431-hent-18914c`（隔离，已清理）；`GTBOX_RGSS_INJECT=1`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`。
- 导航：无存档标题默认 New Game → **仅发 ENTER**（不发 UP）→ 开场对话 ENTER 推进 → 到达 map221「Skip Intro」，玩家 (10,13)；真实按键，未用夹具/脚本替代。
- 操作入口：**GTBox 覆盖层窗口 `GTBox 覆盖层` → “修改”页 8 按钮**（UIA 查找+坐标真实点击；`ov-*.png` + `ov-*-uia.json`）。
- 注入证据：probe `GTBoxRgssProbe32-0550FE354F4B.dll`、base **245,628,928（0x0EA40000）**；HMAC-SHA256 会话 **`cb6a0c1d7f4a7226`**；日志“嵌入首帧等待完成：15076ms（luma=177.5）”“探针已附加（gameHwnd=0x92103A，RGSS300/301 双库探针，HMAC-SHA256 会话 cb6a0c1d7f4a7226）”“注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）”；外部 legacy `GTBoxRgssRun` rc **-2013**、`wait=0`。
- 进程：host PID **68992**（`H:\Game\Other\GTBox\GTBox.exe`）；game PID **59796**（`G:\AI\DeepSeek\gtbox-compat-20261221\new-engines2\games\hent\Game.exe`，创建时间 **2027-01-01 20:24:39**）；live-map：mapId=221、name=「Skip Intro」、玩家 (10,13)；`hostRestored=true`、`mapReady=true`、`injectionLoaded=true`。

## 3. 按钮→桥→真实状态读回（8/8，与 r501 相同）

| # | 悬浮层按钮 | 真实状态读回（关键字段） | bridge action | stateDigest | 重算 |
|---|---|---|---|---|---|
| 初始 | — | 金币 0 / 无敌关 / 穿墙关 / 不遇敌关 / 移速1× / 地图221 Skip Intro (10,13) / 已修改0 | — | — | — |
| 1 | 金钱+10000 | gold=10000、god/wall/noenc=false、speed=1、modified=0 | `gold_add_10000` | `053dc0175e9923322c664ab0065926849b97a38224950018f216ba8b847d2b08` | True |
| 2 | 无敌 | god=true、modified=1 | `toggle_god` | `9c62c17da16e89f8dd34e5c5e59fa0991b83a6ef98528305cf4911b07375dfc5` | True |
| 3 | 穿墙 | god=true、wall=true、modified=2 | `toggle_wall` | `50115acafbce9c26698b2e44cba5b2916cffdaf6702e2c93958975d373cd1cf6` | True |
| 4 | 全部恢复默认 | gold=10000 保留、全 false、speed=1、modified=0 | `restore_all` | `053dc0175e9923322c664ab0065926849b97a38224950018f216ba8b847d2b08` | True |
| 5 | 不遇敌 | noenc=true、modified=1 | `toggle_no_encounter` | `3ddbc974cb2cd2c1336558c982d83ede8128bd2db5abbbf921c9198a9dc23b02` | True |
| 6 | 移速 2× | noenc=true、speed=2、modified=2 | `speed_set:2` | `aebdc9350914e9f953c69235bc98d5f5c24b96f576383724046efa32b6da49bf` | True |
| 7 | 移速 4× | speed=4、modified=2 | `speed_set:4` | `a54efb478a450a937973d5de68d5fa66c2515ec2c6c7272c158950dc61fd00d6` | True |
| 8 | 全部恢复默认 | gold=10000、全 false、speed=1、modified=0 | `restore_all` | `053dc0175e9923322c664ab0065926849b97a38224950018f216ba8b847d2b08` | True |

- 8 次点击事件 `done ok=True`；`hent-hmac-overlay-result.json` 03-gold/04-god/05-wall/06-restore/07-noenc/08-speed2/09-speed4/10-restore 均 `ok=true`。
- 宿主动作日志 8 条均为“悬浮层修改器：… 已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）”；无 `Scripts.gtbox.rvdata2`。
- `bridge-audit.jsonl` 10 行：attach（pid 59796）+ 8 action（`initiator=overlay:modifier:button`、result ok、evalRc 0、各 stateDigest）+ disable_skip（target_exited），同一会话 `cb6a0c1d7f4a7226`，无密钥/HMAC/脚本正文；`verify_digests.py` 独立重算 **8/8 `ALL_MATCH True`**。
- 地图 221「Skip Intro」、玩家 (10,13) 全程不变；`hostTestExit=0`、`wmClose=true`、elapsed 175.1s。

## 4. HeNTeRia 两轮对比（r501 / r503，同为 H1.89.14）

| 项 | r501（Round371） | **r503（Round373）** | 一致 |
|---|---|---|---|
| host PID | 67396 | **68992** | 不同（独立宿主进程） |
| game PID | 55128 | **59796** | 不同（独立游戏进程） |
| game 创建时间 | 2027-01-01 20:03:40 | **2027-01-01 20:24:39** | 不同（新启动） |
| probe base | 0x0EA40000 (245,628,928) | **0x0EA40000 (245,628,928)** | 相同（本轮 ASLR 下同址） |
| HMAC sessionId | `7d2f0438440ab7f0` | **`cb6a0c1d7f4a7226`** | 不同（独立会话） |
| legacyRun | -2013 | **-2013** | 是 |
| 8 按钮 ok | 8/8 | **8/8** | 是 |
| action+stateDigest 序列 | 8 条 | **完全相同（seq501==503 True）** | 是 |
| 独立重算 | ALL_MATCH True | **ALL_MATCH True** | 是 |
| hostTestExit / elapsed | 0 / 175.1s | **0 / 175.1s** | 均干净 |

- 目前 H1.89.14 上 rux 2 轮（r498/r499）、sayoko 2 轮（r500/r502）、HeNTeRia 2 轮（r501/r503）真实 GTBox UI 8 按钮验收全部通过。

## 5. 边界与清理

- 三样本各两轮均在 H1.89.14 上完成；**未做跨版本/多轮 OS 冷重启、强杀/超时矩阵、HeNTeRia map84 战斗/事件推进、字体/缺字验收**。
- `stateDigest` 是状态字段拼接后的 SHA-256 交叉校验，**不是 HMAC/签名**；RGSS 数据面仍为远程线程 HMAC-SHA256，**未接 G1 命名管道**（Stage2 仍为实验预研）；未写游戏脚本。
- 清理：`new-engines2/data|home|evidence/hent-h18725-r431-hent-18914c` 已清理；HeNTeRia 副本本轮由游戏自身更新了 `Game.ini` 时间戳（原配置未变），GTBox 写入的 `.gtbox/cache/translation-cache.json`（`{}`）已移除；无 `Scripts.gtbox.rvdata2`；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55；无残留进程。
- 本轮未改产品代码/资产/探针（产品探针 40,960B SHA `0550fe35…0909`）；实验 G1 宿主未改（78,509B SHA `a7797d8c…73bd08ea`）。未 Release/未签名；**非推送节点，下一推送节点 Round375**。

## 6. 产物

- `r503/summary.json`、`hent-hmac-overlay-result.json`、`bridge-audit.jsonl`、`digest-verification.txt`、`host-data-log-*.log`、`host-run.out.txt`、`run.out.txt`。
- `ov-01-open`、`ov-02-modifier-tab`、`ov-03..10-{before,after}` PNG 与 UIA JSON。
- `live-map/`、`runner-evidence/`、`hent_embed_overlay_hmac_audit.py`、`verify_digests.py`、`run-host-test.ps1`、`uia-dump.ps1`、`manifest-sha256.txt`（64 文件）。
