# Round328 证据：H1.89.13 rux 悬浮层“修改”页 8 按钮 RGSS 作弊 UI 真机回归（真实点击→注入桥→状态读回+stateDigest）

日期：2026-12-31（运行跨至 2027-01-01 00:xx）；轮次：Round328；产品/H **1.89.13**（源码 `17b4a2a4…`，本轮无代码/版本改动）；T2 作弊 UI 验收（**操作入口=GTBox 覆盖层“修改”页按钮；注入桥=RGSS 探针远程线程 HMAC-SHA256；真实状态读回**）；审计 `r429-t2-rgss-statedigest-rux-18913`。

## 1. 结论
当前 H1.89.13 在隔离 rux（鲁克斯利亚遗迹，VX Ace/RGSS300）真机上，悬浮层“修改”页 **8 个按钮全部经 GTBox 自身 UI 点击成功**：宿主经 RGSS 注入桥执行，状态文本读回与预期一致，独立重算 `stateDigest` **8/8 匹配（ALL_MATCH True）**；legacy 未认证入口返回 **-2013**；关闭后 `hostTestExit=0`、无残留进程。仅一次运行，非多轮冷/暖矩阵。

## 2. 环境与操作入口
- H1.89.13（`1.89.13+17b4a2a4…`；GTBox.exe 74,706,427B SHA `A1A962CD…DC79`、CLI 76,561,321B SHA `0C1FD3B6…5C32`）；隔离游戏副本 `new-engines2\games\rux`（原样本只读）；数据目录 `new-engines2\data\rux-h18725-r429-18913c`（隔离，已清理）；`GTBOX_RGSS_INJECT=1`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`。
- 操作入口：**GTBox 覆盖层窗口 `GTBox 覆盖层` → “修改”页**；所有按钮由 `run-host-test`/`rux_embed_overlay_hmac_audit.py` 用 UIA 查找与坐标真实点击（`ov-*.png` + `ov-*-uia.json` 留证）；导航为真实按键（UP/ENTER/确认点击）进入 Scene_Map，mapReady=true，未使用夹具/脚本替代作弊入口。
- 注入证据：probe 模块 `GTBoxRgssProbe32-0550FE354F4B.dll`、base `240,451,584`（`0x0E550000`）；RGSS 注入桥 HMAC-SHA256 会话 **`0aa95e38056173a2`**；日志“注入桥：探针已附加（gameHwnd=0x780A54，RGSS300/301 双库探针，HMAC-SHA256 会话 0aa95e38056173a2）”“注入桥已加载（F8 修改器 + 实时地图，未修改游戏文件）”；外部旧 `GTBoxRgssRun` 调用 rc **-2013**（AuthReady 后拒绝旧入口）；`legacyRun.wait=0`。
- 游戏进程：**PID 43216**（隔离副本）；live-map 快照 `live-map/f1017ad9dee8dc1ef7fe26fe8d533d65.json`（mapId=3 冒険者ギルド，玩家 (20,9)）；`hostRestored=true`、`injectionLoaded=true`、`hostTestExit=0`、`elapsedSec=242.9`。

## 3. 按钮→桥→真实状态读回（8/8）
| # | 操作入口（悬浮层按钮） | UI 点击后状态文本读回（关键字段） | stateDigest（审计） | 独立重算 |
|---|---|---|---|---|
| 初始 | —（“修改”页） | 金币 0 / 无敌 关 / 穿墙 关 / 不遇敌 关 / 移速 1× / 地图3 (20,9) / 已修改0 | — | — |
| 1 | 金钱+10000 | gold=10000、god=false、wall=false、noenc=false、speed=1、map=3、player=(20,9)、modified=0 | `gold_add_10000` → `c5050201…e456b1ed3` | True |
| 2 | 无敌 | gold=10000、god=true、wall=false、noenc=false、speed=1、modified=1 | `toggle_god` → `81d43493…c7664539` | True |
| 3 | 穿墙 | gold=10000、god=true、wall=true、noenc=false、speed=1、modified=2 | `toggle_wall` → `7f9f9f12…f9d2fe0` | True |
| 4 | 全部恢复默认 | gold=10000（保留）、god=false、wall=false、noenc=false、speed=1、modified=0 | `restore_all` → `c5050201…e456b1ed3` | True |
| 5 | 不遇敌 | gold=10000、god=false、wall=false、noenc=true、speed=1、modified=1 | `toggle_no_encounter` → `8463f8ea…f4c35dd` | True |
| 6 | 移速 2× | gold=10000、noenc=true、speed=2、modified=2 | `speed_set:2` → `7f5d0607…16479d8` | True |
| 7 | 移速 4× | gold=10000、noenc=true、speed=4、modified=2 | `speed_set:4` → `20a86b07…8255dd9` | True |
| 8 | 全部恢复默认 | gold=10000、god=false、wall=false、noenc=false、speed=1、modified=0 | `restore_all` → `c5050201…e456b1ed3` | True |
- 8 次点击的 `ev('… done', ok=True)` 全部为真；`rux-hmac-overlay-result.json` 的 03-gold/04-god/05-wall/06-restore/07-noenc/08-speed2/09-speed4/10-restore 均 `ok=true`。
- 宿主动作日志 8 条均为“悬浮层修改器：… 已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）”。
- `bridge-audit.jsonl` 10 行：attach（`initiator=auto:attach`，pid43216）+ 8 action（`initiator=overlay:modifier:button`，action/result=ok/evalRc=0/各 stateDigest）+ `disable_skip`（result=target_exited）；同一 sessionId `0aa95e38056173a2`、transport `remote-thread-hmac-sha256`；无密钥/HMAC/脚本正文。`verify_digests.py` 独立重算 **8/8 dispatch digest_match=True**、`ALL_MATCH True`。

## 4. 审计 harness 说明（非产品问题）
- 第1次 r429-18913：Windows PowerShell 5.1 报 `Get-FileHash` 不可用；在 r429 副本中改用 .NET SHA256 辅助函数（不改产品/原 r408 脚本）。
- 第2次 r429-18913b：重写 r429 脚本时丢失 UTF-8 BOM，PS5.1 按 ANSI 解析中文报语法错误；恢复 UTF-8 BOM 后重试。
- 第3次 r429-18913c：成功（242.9s）。失败日志保留 `run-fail1/2.out.txt`、`host-run-fail1/2.out.txt`。
- 清理：r429 副本使用 tag `r429-18913c`；`new-engines2/data|evidence|home/rux-h18725-r429-18913*` 已清理（仅本轮创建）；无残留进程；真实 APPDATA 最新写入仍 2026-12-30 17:55；原游戏副本只读未改。

## 5. 边界与产物
- 仅 rux 一个样本一次运行（上一轮 r408 为 H1.89.7 第二轮；本次是 H1.89.13 新版本回归）；未做 sayoko/多轮冷热/强杀矩阵；stateDigest 是状态字段 SHA-256 交叉校验，非 HMAC/签名；RGSS 数据面仍远程线程 HMAC-SHA256，**未接 G1 命名管道**（Stage2 未做）；未做字体/缺字验收。
- 产物：`r429/rux-hmac-overlay-result.json`、`bridge-audit.jsonl`、`digest-verification.txt`、`host-data-log.txt`、`ov-01..10-{before,after}.png/uia.json`、`live-map/`、`runner-evidence/`、`verify_digests.py`、`summary.json`、manifest 67 文件；孤立副本运行目录已清理；未推送/未 Release/未签名（领先5，Round335节点）。
