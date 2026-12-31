# Round308 证据：T2 按钮 action 审计新增真实状态 stateDigest + H 1.89.7 rux 八按钮真机

日期：2026-12-31；轮次：Round308；产品/H **1.89.7**（源码 `88773870628b49ce55500ba49a763a15c01b86ba`）；注入主线 T2（宿主审计状态摘要；RGSS 数据面仍远程线程 HMAC，未接 G1 命名管道）；审计 `r406-t2-rgss-audit-statedigest-1897`、`r407-t2-rgss-statedigest-rux-1897`。**本轮含真实 UI 作弊验收**：操作入口=GTBox 悬浮层“修改”页按钮 → 宿主 `RgssInjectionClient.Eval` → RGSS 真实状态读回。

## 1. 实现（源码提交 `88773870`）
- `RgssAudit.StateDigest(RuntimeModifierState?)`：固定字段顺序规范化 `inGame/gold/god/wall/noEncounter/speed/mapId/mapName/playerX/playerY/modified` 后 SHA-256（64 hex 小写）；`Ok=false`/null 返回空串；仅哈希，不落盘游戏/存档原文。
- `NativeHostWindow.ExecuteRgssModifierAsync`：Eval 成功后调用 `ReadRgssModifierStateAsync()` 读取真实状态，再写 action 审计 `stateDigest`；失败/异常分支不变（不写摘要）。
- `SelfTest.RgssProbe.cs`：原 `TestRgssAudit` 增加 `stateDigest=deadbeef` 字段断言；新增 `TestRgssStateDigest`（同状态稳定、gold 变化摘要改变、Ok=false/null 为空）。
- 版本六文件升 **1.89.7**；新增 `docs/release-notes-1.89.7.md`。

## 2. 构建/自测/发布（`r406`）
- Debug 构建 0 错误（首次缺 `using GTBox.Core.Engines` 已修）；Debug 自测 **1804/1804**，H 自测 **1803/1803**；新断言 PASS：`len=64 stable=True changed=True emptyWhenNotOk=True`。
- `publish.ps1 -Version 1.89.7` exit0，commit `88773870628b49ce55500ba49a763a15c01b86ba`（sourceTreeClean=True）；zip `dist\GTBox-1.89.7-win-x64.zip` **112,921,268B** SHA `9464F5318FE94BD020971D2555FCD22CB2F12BFBCBE0A204A744F47951D7D635`；setup `dist\GTBox-1.89.7-Setup.exe` **100,634,891B** SHA `F934B7D710482AF44DC1E147143013053DBF949A41B110917E279658B497FF65`。
- H 静默安装 exit0：`1.89.7+88773870628b49ce55500ba49a763a15c01b86ba`；H `GTBox.exe` **74,701,971B** SHA `F5CCE003353AB64815245E6B7694C5969E52F190BCD0E144DF13FB36CA81A847`，`gtbox-cli.exe` **76,555,682B** SHA `1A211B1C32247091FA3212CAAC0FD59411BD0C8D79E3CF26C7D8FDDA33DAA064`；H-build-info sourceTreeClean=true；探针未改 40,960B SHA `0550FE35…A909`。

## 3. 真机作弊验收（`r407`，H 1.89.7，rux，WaitSec220）
- 入口：GTBox 悬浮层“修改”页 8 个按钮真实点击；宿主经 `RgssInjectionClient.Eval` 驱动游戏；状态由宿主 RGSS 状态读回。
- 运行：py_exit0、hostTestExit0、elapsed242.5s；game PID **25336**；injectionLoaded=true（79.01s）；legacyRun 负例 -2013；RGSS300 HMAC 会话 **`d5b676278d2a8276`**；map3 `冒険者ギルド (20,9)`；无残留。
- 按钮与真实状态读回（全部 ok=true）：
  1. 金钱+10000 → gold 0→10000，modified 0
  2. 无敌 → god false→true，modified 1
  3. 穿墙 → wall false→true，modified 2
  4. 全部恢复默认 → god/wall false，gold 保留 10000，modified 0
  5. 不遇敌 → noenc false→true，modified 1
  6. 移速 2× → speed 1→2，modified 2
  7. 移速 4× → speed 2→4，modified 2
  8. 全部恢复默认 → speed 1，god/wall/noenc false，gold 保留 10000，modified 0
- 宿主日志 8 条 `悬浮层修改器：…已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）`；关闭 INFO `RGSS 探针软禁用跳过：目标进程已退出（探针随进程消失）`、无 WARN。
- `bridge-audit.jsonl`（3,306B）10 行，同一 sessionId `d5b676278d2a8276`：1×attach(pid25336)→8×action(overlay:modifier:button, evalRc=0, ok, 每条含64hex `stateDigest`)→1×disable_skip(target_exited)。
- **独立重算**（`verify_digests.py`，从 result JSON 的 parsed 状态按同一规范化串算 SHA-256 并与审计逐条比对）：**8/8 ALL_MATCH=True**；摘要：gold `c5050201…6b1ed3`、god `81d43493…664539`、wall `7f9f9f12…9d2fe0`、restore `c505…6b1ed3`、noenc `8463f8ea…4c35dd`、speed2 `7f5d0607…6479d8`、speed4 `20a86b07…825dd9`、restore `c505…6b1ed3`（同状态摘要重复一致）。

## 4. 数据保护/清理/边界
- r406 隔离 selftest `data/h-data` 已清理；保留 Debug/H 日志、publish/setup 输出、H-build-info、artifacts-sha256、manifest（6 文件）。
- r407 runner tag `rux-h18725-r407h1897` 的 data/home/evidence 已清理；保留 bridge-audit.jsonl、host-data-log.txt、host-run.out、rux-hmac-overlay-result.json、run.out、verify_digests.py、digest-verification.txt、runner-evidence、manifest（61 文件）。
- 无残留进程；真实 `%APPDATA%\Godot` 最新写入仍 2026-12-30 17:55；原样本未改。
- **边界**：`stateDigest` 仅状态字段 SHA-256 摘要，用于交叉校验，不是 HMAC/签名或反篡改权威；状态读回失败/缺失时为空串（未做失败注入真机）；按钮动作后多一次状态 Eval 回读（耗时仍 242.5s 与 1.89.4 的 242.3s 相当）；未接入 G1 命名管道；Stage2 仍未做。未push（领先6，下一节点Round315）。
