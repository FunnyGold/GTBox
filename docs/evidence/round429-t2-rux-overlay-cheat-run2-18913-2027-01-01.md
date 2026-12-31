# Round329 证据：H1.89.13 rux 悬浮层“修改”页 8 按钮作弊 UI 第二轮独立进程回归（r429 vs r430 摘要序列一致）

日期：2027-01-01；轮次：Round329；产品/H **1.89.13**（源码 `17b4a2a4…`，本轮无代码/版本改动）；T2 作弊 UI 验收（操作入口=GTBox 覆盖层“修改”页按钮；注入桥=RGSS 探针远程线程 HMAC-SHA256；真实状态读回）；审计 `r430-t2-rgss-statedigest-rux-18913-run2`。

## 1. 目的与结果
- 用新的独立进程/独立隔离数据目录再跑一次 H1.89.13 rux 8 按钮作弊 UI 回归，与 Round328（r429）比对可重复性。
- **结果：第二轮 8/8 按钮 UI 点击全部 ok=true，状态读回与 r429 完全一致；8 条 action/stateDigest 序列与 r429 完全一致（digest_sequence_equal=true）；独立重算 8/8 ALL_MATCH True；hostTestExit=0、elapsed 243.0s、无残留。**

## 2. 运行与注入桥证据
- H1.89.13（`1.89.13+17b4a2a4…`）；隔离 rux 副本；`GTBOX_RGSS_INJECT=1`/`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`；真实按键进入 Scene_Map（mapReady=true）；操作入口=GTBox 覆盖层“修改”页 8 按钮（UIA/真实点击，`ov-*.png`+`*-uia.json`）。
- game PID **42276**（r429 为 43216）；probe 模块 `GTBoxRgssProbe32-0550FE354F4B.dll` base **240,451,584（0x0E550000）**；HMAC 会话 **`05f7d5a20a078415`**（r429 为 `0aa95e38056173a2`）；legacyRun rc **-2013**；注入桥已加载；live-map `f1017ad9…json`（mapId3 冒険者ギルド(20,9)）；hostRestored=true、hostTestExit=0、elapsedSec=243.0。
- 8 按钮（与 r429 相同）：金钱+10000→gold10000；无敌→godtrue/modified1；穿墙→walltrue/modified2；全部恢复默认→gold保留/全false/modified0；不遇敌→noentrue/modified1；移速2×→speed2/modified2；移速4×→speed4/modified2；全部恢复默认→gold10000/全false/speed1/modified0；地图3/玩家(20,9)不变。
- bridge-audit 10 行：attach + 8 action（`initiator=overlay:modifier:button`、`result=ok`、`evalRc=0`、各 stateDigest）+ disable_skip(target_exited)，同一会话 `05f7d5a20a078415`；无密钥/HMAC/脚本正文。宿主动作日志 8 条“悬浮层修改器：…已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）”。

## 3. 两轮对比（r429 Round328 / r430 Round329）
| 项 | r429 | r430 | 一致 |
|---|---|---|---|
| H 版本 | 1.89.13 | 1.89.13 | 是 |
| game PID | 43216 | **42276** | 不同（独立进程） |
| HMAC sessionId | `0aa95e38056173a2` | **`05f7d5a20a078415`** | 不同（独立会话） |
| probe base | 240,451,584 | 240,451,584 | 是 |
| 8 按钮 ok | 8/8 | 8/8 | 是 |
| state 读回序列 | gold/god/wall/noenc/speed/modified 上述序列 | 完全相同 | 是 |
| stateDigest 序列（8 条） | c505…→81d4…→7f9f…→c505…→8463…→7f5d…→20a8…→c505… | **完全相同** | **digest_sequence_equal=true** |
| 独立重算 | 8/8 ALL_MATCH True | 8/8 ALL_MATCH True | 是 |
| hostTestExit / elapsed | 0 / 242.9s | 0 / 243.0s | 均干净 |
- `r430/summary.json` 记录 run1_vs_run2：action_count_equal=true、digest_sequence_equal=true、all_buttons_ok_both=true。

## 4. 边界与清理
- 同一 rux 样本、同版本 H 的两次独立进程运行（非跨游戏/非 OS 冷重启/非跨架构）；stateDigest 是状态字段 SHA-256 交叉校验，非 HMAC/签名；RGSS 数据面仍远程线程 HMAC，未接 G1 命名管道；未做字体验收。
- `new-engines2/data|evidence|home/rux-h18725-r430-18913b` 已清理（仅本轮创建）；原 rux 副本只读未改；无残留进程；真实 APPDATA 最新写入仍 2026-12-30 17:55；r430 manifest 63 文件；未推送/未 Release/未签名（领先6，Round335节点）。
