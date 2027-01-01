# Round368 证据：H1.89.14 rux 悬浮层“修改”页 8 按钮 RGSS 作弊 UI 真机验收（真实点击→注入桥→状态读回+stateDigest）

- 日期：2027-01-01
- 轮次：Round368（goal round 367 自动轮；审计 **r498**）
- 性质：**T2 真实 GTBox UI 作弊验收**（操作入口=**GTBox 覆盖层“修改”页按钮**，由 UIA 查找与坐标真实点击；注入桥=RGSS 探针远程线程 HMAC-SHA256；真实状态读回 + `stateDigest` 独立重算）；**不是**实验宿主/协议预研，不计入 F8/脚本安装分支。
- 产品/H：**1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**；本轮**未改产品代码/资产**，H 未重装；app 74,707,298B SHA-256 `28dec0faac39920b68000b02eb753473c37d56df0826c9c46a82c203f7fa7f8b`，CLI 76,562,345B。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r498-t2-rgss-statedigest-rux-18914`（manifest **131** 文件全部一致；含 `fail1/`、`fail2/`、`live-map/`、`runner-evidence/`）。

## 1. 结论

当前 H1.89.14 在隔离 rux（鲁克斯利亚遗迹，VX Ace/RGSS300）真机上，悬浮层“修改”页 **8 个按钮全部经 GTBox 自身 UI 点击成功**：宿主经 RGSS 注入桥执行，状态文本读回与预期一致，独立重算 `stateDigest` **8/8 匹配（ALL_MATCH True）**；legacy 未认证入口返回 **-2013**；关闭后 `hostTestExit=0`、无残留进程。动作/摘要序列与 H1.89.13 的 r429/r430 **完全一致**（all_equal=True）。本轮为 H1.89.14 新版本的一次干净运行，非多 OS 冷重启/跨游戏矩阵。

## 2. 环境与操作入口

- H1.89.14（`1.89.14+ff210578…`）；隔离游戏副本 `new-engines2\games\rux`（原样本只读）；数据/证据/home 目录 `rux-h18725-r431-18914c`（隔离，已清理）；环境 `GTBOX_RGSS_INJECT=1`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`。
- 操作入口：**GTBox 覆盖层窗口 `GTBox 覆盖层` → “修改”页**；所有按钮由 `run-host-test.ps1`/`rux_embed_overlay_hmac_audit.py` 通过 UIA 查找与坐标真实点击（`ov-*.png` + `ov-*-uia.json` 留证）；导航为真实按键（UP/ENTER/新游戏/对话/输入名）进入 Scene_Map，`mapReady=true`，未使用夹具/脚本替代作弊入口。
- 注入证据：probe 模块 `GTBoxRgssProbe32-0550FE354F4B.dll`、base **240,386,048（0x0E540000）**；RGSS 注入桥 HMAC-SHA256 会话 **`c7d91153cb5695ee`**；日志“注入桥：探针已附加（gameHwnd=0x51116，RGSS300/301 双库探针，HMAC-SHA256 会话 c7d91153cb5695ee）”“注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）”“嵌入首帧等待完成：15068ms”；外部旧 `GTBoxRgssRun` 调用 rc **-2013**（AuthReady 后拒绝旧入口），`legacyRun.wait=0`。
- 进程：host PID **61664**（`H:\Game\Other\GTBox\GTBox.exe`，H 安装路径归属）；game PID **59984**（`G:\AI\DeepSeek\gtbox-compat-20261221\new-engines2\games\rux\Game.exe`，创建时间 **2027-01-01 19:09:07**）；live-map `f1017ad9…json`：mapId=3 冒険者ギルド、玩家 (20,9)；`hostRestored=true`、`injectionLoaded=true`、`hostTestExit=0`、`wmClose=true`、`elapsedSec=235.5`。

## 3. 按钮→桥→真实状态读回（8/8）

| # | 操作入口（悬浮层按钮） | 点击后状态文本读回（关键字段） | 桥审计 action | stateDigest（sha256 前16…后8） | 独立重算 |
|---|---|---|---|---|---|
| 初始 | —（“修改”页） | 金币 0 / 无敌 关 / 穿墙 关 / 不遇敌 关 / 移速 1× / 地图3 (20,9) / 已修改0 | — | — | — |
| 1 | 金钱+10000 | gold=10000、god=false、wall=false、noenc=false、speed=1、map=3、player=(20,9)、modified=0 | `gold_add_10000` | `c5050201…e456b1ed3` | True |
| 2 | 无敌 | gold=10000、god=true、wall=false、noenc=false、speed=1、modified=1 | `toggle_god` | `81d43493…c7664539` | True |
| 3 | 穿墙 | gold=10000、god=true、wall=true、noenc=false、speed=1、modified=2 | `toggle_wall` | `7f9f9f12…f9d2fe0` | True |
| 4 | 全部恢复默认 | gold=10000（保留）、god=false、wall=false、noenc=false、speed=1、modified=0 | `restore_all` | `c5050201…e456b1ed3` | True |
| 5 | 不遇敌 | gold=10000、god=false、wall=false、noenc=true、speed=1、modified=1 | `toggle_no_encounter` | `8463f8ea…f4c35dd` | True |
| 6 | 移速 2× | gold=10000、noenc=true、speed=2、modified=2 | `speed_set:2` | `7f5d0607…16479d8` | True |
| 7 | 移速 4× | gold=10000、noenc=true、speed=4、modified=2 | `speed_set:4` | `20a86b07…8255dd9` | True |
| 8 | 全部恢复默认 | gold=10000、god=false、wall=false、noenc=false、speed=1、modified=0 | `restore_all` | `c5050201…e456b1ed3` | True |

- 8 次点击事件 `done ok=True` 全部为真；`rux-hmac-overlay-result.json` 的 03-gold/04-god/05-wall/06-restore/07-noenc/08-speed2/09-speed4/10-restore 均 `ok=true`。
- 宿主动作日志 8 条均为“悬浮层修改器：… 已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）”。
- `bridge-audit.jsonl` 10 行：attach（`initiator=auto:attach`，pid 59984）+ 8 action（`initiator=overlay:modifier:button`，action/result=ok/evalRc=0/各 stateDigest）+ `disable_skip`（result=target_exited）；同一 sessionId `c7d91153cb5695ee`、transport `remote-thread-hmac-sha256`；无密钥/HMAC/脚本正文。
- `verify_digests.py` 独立重算：8/8 `digest_match=True`、`ALL_MATCH True`（`digest-verification.txt`）。

## 4. 与 H1.89.13 两轮比对

| 项 | r429 (H1.89.13) | r430 (H1.89.13) | **r498 (H1.89.14)** |
|---|---|---|---|
| game PID | 43216 | 42276 | **59984**（创建 19:09:07） |
| host PID | — | — | **61664** |
| probe base | 240,451,584 (0x0E550000) | 240,451,584 | **240,386,048 (0x0E540000)** |
| HMAC sessionId | `0aa95e38056173a2` | `05f7d5a20a078415` | **`c7d91153cb5695ee`** |
| legacyRun | -2013 | -2013 | **-2013** |
| 8 按钮 ok | 8/8 | 8/8 | **8/8** |
| stateDigest 序列 | 见 r429 | 同 r429 | **同 r429/r430（all_equal=True）** |
| 独立重算 | ALL_MATCH True | ALL_MATCH True | **ALL_MATCH True** |
| hostTestExit / elapsed | 0 / 242.9s | 0 / 243.0s | **0 / 235.5s** |

- 三轮 `bridge-audit` 的 action+stateDigest 序列完全一致（`430==498 True`、`429==498 True`、`all_equal True`）。

## 5. 审计 harness 调试记录（非产品问题）

- **run1（`fail1/`）**：`wait_sec=155` 过短，宿主测试器在点击“移速 2×”后自动关闭宿主，审计抓图遇空图报 `ValueError: cannot write empty image`；此前 5/8 按钮已通过。残留 GTBox 已优雅关闭，隔离目录清理后重跑。
- **run2（`fail2/`）**：`wait_sec=260`；8/8 按钮 ok，但宿主测试器自身关闭时刻超出审计 `p.wait(90s)`，`hostTestExit=None`（宿主已回主界面、游戏退出）。保留现场后关闭宿主清理重跑。
- **run3（正式）**：`wait_sec=210`；8/8 + `hostTestExit=0` + `wmClose=true` + 无残留，耗时 235.5s。
- 该调试仅涉及审计脚本等待参数，不改产品/探针逻辑；`fail1/`、`fail2/` 保留在 r498 内可追溯。

## 6. 边界与清理

- 仅 rux 一个样本；H1.89.14 一次干净运行 + H1.89.13 两次（r429/r430）；未做 sayoko/HeNTeRia、多轮冷热、强杀、OS 重启矩阵。
- `stateDigest` 是状态字段拼接后的 SHA-256 交叉校验，**不是 HMAC/签名**；RGSS 数据面仍为远程线程 HMAC-SHA256，**未接 G1 命名管道**（Stage2 仍为实验预研）；未做字体/缺字验收。
- 注入桥仍走 `RgssInjectionClient.Eval`（悬浮层按钮→注入桥→RGSSEval），未写游戏脚本；`Scripts.gtbox.rvdata2` 不存在。
- 清理：`new-engines2/data|home|evidence/rux-h18725-r431-18914*` 已清理；rux 隔离副本本轮仅更新 `.gtbox/cache/translation-cache.json`（内容 `{}`），已移除，原游戏文件最新写入恢复为 2026-12-21 13:23；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55；无残留进程。
- 本轮未改 `GTBox` 产品代码/资产/探针（产品探针仍 40,960B SHA `0550fe35…0909`）；实验 G1 宿主未改（78,509B SHA `a7797d8c…73bd08ea`）。未 Release/未签名；**非推送节点，下一推送节点 Round375**。

## 7. 产物

- `r498/summary.json`、`rux-hmac-overlay-result.json`、`bridge-audit.jsonl`、`digest-verification.txt`、`host-data-log.txt`、`host-run.out.txt`、`run.out.txt`。
- `ov-01-open`、`ov-02-modifier-tab`、`ov-03..10-{before,after}` 的 PNG 与 UIA JSON。
- `live-map/f1017ad9…json`；`runner-evidence/`（含 00-executable/03-processes/04-before-close/result.json/timeline.txt 等）；`fail1/`、`fail2/` 调试现场；`manifest-sha256.txt`（131 文件）。
