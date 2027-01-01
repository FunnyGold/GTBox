# Round371 证据：H1.89.14 HeNTeRia 悬浮层“修改”页 8 按钮真实 GTBox UI 作弊验收（第三个 RGSS 样本）

- 日期：2027-01-01
- 轮次：Round371（goal round 370 自动轮；审计 **r501**）
- 性质：**T2 真实 GTBox UI 作弊验收（第三个样本 HeNTeRia Chronicles）**（操作入口=GTBox 覆盖层“修改”页 8 按钮，UIA 查找+坐标真实点击；注入桥=RGSS 探针远程线程 HMAC-SHA256；真实状态读回+stateDigest 独立重算）；非实验宿主/非 F8/非脚本安装。
- 产品/H：**1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**（未改产品代码/资产，H 未重装；app 74,707,298B SHA `28dec0fa…fa7f8b`，CLI 76,562,345B）。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r501-t2-rgss-hent-overlay-cheat-18914`（manifest **105** 文件全部一致；含 `fail1/` 等待参数调试现场、`ov-01..10` PNG+UIA、live-map、runner-evidence、bridge-audit、digest 校验、审计脚本）。

## 1. 结论

在 H1.89.14 上对隔离 HeNTeRia Chronicles 执行真实 GTBox 悬浮层“修改”页 8 按钮：**8/8 点击 ok、真实状态文本读回与预期一致、stateDigest 独立重算 8/8 `ALL_MATCH True`**；`hostTestExit=0`、`wmClose=true`、elapsed 175.1s、无残留。无存档时标题 New Game 经真实 ENTER 进入，推进开场对话后到达 **mapId 221「Skip Intro」，玩家 (10,13)**；未用夹具/脚本替代作弊入口；legacy 外部 `GTBoxRgssRun` 返回 **-2013**。

## 2. 环境与操作入口

- H1.89.14；隔离副本 `new-engines2\games\hent`；数据/证据/home 标签 `r431-hent-18914b`（隔离，已清理）；`GTBOX_RGSS_INJECT=1`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`。
- 操作入口：**GTBox 覆盖层窗口 `GTBox 覆盖层` → “修改”页 8 按钮**（UIA 查找+坐标真实点击；`ov-*.png` + `ov-*-uia.json`）。
- 导航：无存档时标题默认 New Game → **仅发 ENTER**（不发 UP，避免选到其它项）→ 开场对话用 ENTER 推进直至 `live-map` 出现（真实按键，未用夹具）；`hostRestored=true`、`mapReady=true`。
- 注入证据：probe `GTBoxRgssProbe32-0550FE354F4B.dll`、base **245,628,928（0x0EA40000）**；HMAC-SHA256 会话 **`7d2f0438440ab7f0`**；日志“嵌入首帧等待完成：15063ms（luma=177.2）”“探针已附加（gameHwnd=0x1710FA，RGSS300/301 双库探针，HMAC-SHA256 会话 7d2f0438440ab7f0）”“注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）”；legacy `GTBoxRgssRun` rc **-2013**、`wait=0`。
- 进程：host PID **67396**（`H:\Game\Other\GTBox\GTBox.exe`）；game PID **55128**（`G:\AI\DeepSeek\gtbox-compat-20261221\new-engines2\games\hent\Game.exe`，创建时间 **2027-01-01 20:03:40**）；live-map：mapId=221、name=「Skip Intro」、玩家 (10,13)；`injectionLoaded=true`。

## 3. 按钮→桥→真实状态读回（8/8）

| # | 悬浮层按钮 | 真实状态文本读回（关键字段） | bridge action | stateDigest | 重算 |
|---|---|---|---|---|---|
| 初始 | — | 金币 0 / 无敌 关 / 穿墙 关 / 不遇敌 关 / 移速 1× / 地图 221 Skip Intro (10,13) / 已修改 0 | — | — | — |
| 1 | 金钱+10000 | gold=10000、god=false、wall=false、noenc=false、speed=1、modified=0 | `gold_add_10000` | `053dc0175e9923322c664ab0065926849b97a38224950018f216ba8b847d2b08` | True |
| 2 | 无敌 | god=true、modified=1 | `toggle_god` | `9c62c17da16e89f8dd34e5c5e59fa0991b83a6ef98528305cf4911b07375dfc5` | True |
| 3 | 穿墙 | god=true、wall=true、modified=2 | `toggle_wall` | `50115acafbce9c26698b2e44cba5b2916cffdaf6702e2c93958975d373cd1cf6` | True |
| 4 | 全部恢复默认 | gold=10000 保留、全 false、speed=1、modified=0 | `restore_all` | `053dc0175e9923322c664ab0065926849b97a38224950018f216ba8b847d2b08` | True |
| 5 | 不遇敌 | noenc=true、modified=1 | `toggle_no_encounter` | `3ddbc974cb2cd2c1336558c982d83ede8128bd2db5abbbf921c9198a9dc23b02` | True |
| 6 | 移速 2× | noenc=true、speed=2、modified=2 | `speed_set:2` | `aebdc9350914e9f953c69235bc98d5f5c24b96f576383724046efa32b6da49bf` | True |
| 7 | 移速 4× | speed=4、modified=2 | `speed_set:4` | `a54efb478a450a937973d5de68d5fa66c2515ec2c6c7272c158950dc61fd00d6` | True |
| 8 | 全部恢复默认 | gold=10000、全 false、speed=1、modified=0 | `restore_all` | `053dc0175e9923322c664ab0065926849b97a38224950018f216ba8b847d2b08` | True |

- 8 次点击事件 `done ok=True` 全部为真；`hent-hmac-overlay-result.json` 的 03-gold/04-god/05-wall/06-restore/07-noenc/08-speed2/09-speed4/10-restore 均 `ok=true`。
- 宿主动作日志 8 条均为“悬浮层修改器：… 已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）”；无 `Scripts.gtbox.rvdata2`。
- `bridge-audit.jsonl` 10 行：attach（pid 55128）+ 8 action（`initiator=overlay:modifier:button`、result ok、evalRc 0、各 stateDigest）+ disable_skip（target_exited），同一会话 `7d2f0438440ab7f0`，无密钥/HMAC/脚本正文；`verify_digests.py` 独立重算 **8/8 digest_match=True、ALL_MATCH True**。
- 地图 221「Skip Intro」、玩家 (10,13) 全程不变；`hostTestExit=0`、`wmClose=true`、elapsed 175.1s。

## 4. 与 rux / sayoko 样本对比

| 项 | rux（r498/r499） | sayoko（r500） | **HeNTeRia（r501）** |
|---|---|---|---|
| game PID | 59984 / 65240 | 69180 | **55128** |
| probe base | 0x0E540000 / 0x0E530000 | 0x0EB90000 | **0x0EA40000** |
| HMAC 会话 | c7d91153cb5695ee / a005745d740d78eb | ea335ccee69fb3a0 | **7d2f0438440ab7f0** |
| 地图/玩家 | map3 冒険者ギルド (20,9) | map96 D 标题 (1,0) | **map221 Skip Intro (10,13)** |
| 8 条 action 名称 | 见 r498 | 相同 | **相同（names_equal=True）** |
| stateDigest | 见 r498 | 全部匹配 | **全部独立重算匹配；与 rux 不同（mapId/mapName/player 不同，预期）** |
| 8/8 按钮 + 干净退出 | 是 | 是 | **是（hostTestExit=0、175.1s）** |

- HeNTeRia canonical 规范化串为 `inGame=1;gold=…;god=…;wall=…;noEncounter=…;speed=…;mapId=221;mapName=Skip Intro;playerX=10;playerY=13;modified=…`（r501 的 `verify_digests.py` 从状态文本解析 mapName 后重算；含空格的 `Skip Intro` 正确保留）。

## 5. 审计脚本与调试记录（非产品问题）

- r501 的 `hent_embed_overlay_hmac_audit.py`（18,419B）由 r498 rux 脚本派生：`-Key hent`、数据前缀 `hent-h18725-`、结果 `hent-hmac-overlay-result.json`；导航改为 **先 ENTER 进 New Game（不发 UP）**，对话推进循环增至 24 次并等待 `live-map`；状态解析改为可含空格的地图名（`Skip Intro`）；不做旧式 legacy 标记验证，只保留负向 `GTBoxRgssRun` 检查（-2013）。
- **fail1（保留在 r501/fail1）**：`wait_sec=210`；8/8 按钮 ok、stateDigest 校验已通过，但 runner 自身关闭时刻晚于审计 90s `p.wait`，`hostTestExit=None`（宿主已回主界面、游戏已退出）。关闭残留宿主并清理隔离目录后，以 `wait_sec=150`、标签 `r431-hent-18914b` 重跑。
- **正式 run（r431-hent-18914b）**：`wait_sec=150`；8/8 + `hostTestExit=0` + `wmClose=true` + 无残留，elapsed 175.1s。仅审计等待参数调整，不改产品/探针逻辑。

## 6. 边界与清理

- 三个 RGSS 样本（rux、sayoko、HeNTeRia）在 H1.89.14 上各完成真实 GTBox UI 8 按钮验收；**未做 HeNTeRia map84 战斗/事件推进、多轮 OS 冷重启、强杀/超时矩阵、字体/缺字验收**。
- `stateDigest` 是状态字段拼接后的 SHA-256 交叉校验，**不是 HMAC/签名**；RGSS 数据面仍为远程线程 HMAC-SHA256，**未接 G1 命名管道**（Stage2 仍为实验预研）；未写游戏脚本（无 `Scripts.gtbox.rvdata2`）。
- 清理：`new-engines2/data|home|evidence/hent-h18725-r431-hent-18914*` 已清理；HeNTeRia 隔离副本本轮由游戏自身更新了 `Game.ini` 时间戳（创建于 2026-12-21 13:25:50，仍为原配置 `RTP=RPGVXAce`/`Library=System\RGSS301.dll`），GTBox 写入的 `.gtbox/cache/translation-cache.json`（内容 `{}`）已移除；未改原始数据/脚本/存档文件；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55；无残留进程。
- 本轮未改产品代码/资产/探针（产品探针 40,960B SHA `0550fe35…0909`）；实验 G1 宿主未改（78,509B SHA `a7797d8c…73bd08ea`）。未 Release/未签名；**非推送节点，下一推送节点 Round375**。

## 7. 产物

- `r501/summary.json`、`hent-hmac-overlay-result.json`、`bridge-audit.jsonl`、`digest-verification.txt`、`host-data-log-*.log`、`host-run.out.txt`、`run.out.txt`。
- `ov-01-open`、`ov-02-modifier-tab`、`ov-03..10-{before,after}` PNG 与 UIA JSON。
- `live-map/`、`runner-evidence/`（00-executable/00-runtime-process/03-processes/04-before-close/result.json/timeline.txt 等）、`hent_embed_overlay_hmac_audit.py`、`verify_digests.py`、`run-host-test.ps1`、`uia-dump.ps1`、`fail1/`；`manifest-sha256.txt`（105 文件）。
