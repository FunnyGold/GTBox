# GTBox 1.89.7 发布说明（Round308，本地，未推送/未 Release/未签名）

日期：2026-12-31
性质：**T2 审计 `stateDigest`**——悬浮层修改器按钮的 action 审计在 Eval 成功后回读真实状态并写入 `stateDigest`（SHA-256 摘要，不落盘原文），用于与 UI 状态读回交叉校验。数据面仍远程线程 HMAC-SHA256，未接入 G1 命名管道。

## 变更（1.89.7）
- `RgssAudit` 新增 `StateDigest(RuntimeModifierState?)`：固定字段顺序 `inGame/gold/god/wall/noEncounter/speed/mapId/mapName/playerX/playerY/modified` 规范化为字符串后 SHA-256（64 hex 小写）；`Ok=false`/null 返回空串。仅哈希，不记录游戏/存档原文。
- `NativeHostWindow.ExecuteRgssModifierAsync`：Eval 成功后调用 `ReadRgssModifierStateAsync()` 读取真实状态，再写 action 审计（`stateDigest` 字段）；失败/异常分支不变（不写摘要）。
- `SelfTest.RgssProbe.cs`：
  - `TestRgssAudit` 断言 JSONL 含 `stateDigest=deadbeef`；
  - 新增 `TestRgssStateDigest`：同状态稳定、gold 变化则摘要变化、`Ok=false`/null 为空。
- 版本六文件升 **1.89.7**；README 发布说明链接更新。

## 验证（源码提交前）
- Debug 构建 0 错误；Debug 自测 **1804/1804**（新断言 PASS：len=64 stable=True changed=True emptyWhenNotOk=True）。
- 发布：`publish.ps1 -Version 1.89.7` exit0，commit `88773870628b49ce55500ba49a763a15c01b86ba`（sourceTreeClean=True）；zip `dist\GTBox-1.89.7-win-x64.zip` **112,921,268B** SHA-256 `9464F5318FE94BD020971D2555FCD22CB2F12BFBCBE0A204A744F47951D7D635`；`build_setup.ps1` exit0，`dist\GTBox-1.89.7-Setup.exe` **100,634,891B** SHA-256 `F934B7D710482AF44DC1E147143013053DBF949A41B110917E279658B497FF65`。
- H：静默安装 exit0，`1.89.7+88773870628b49ce55500ba49a763a15c01b86ba`；H 自测 **1803/1803**（含 `TestRgssStateDigest` PASS）；H GTBox.exe 74,701,971B SHA-256 `F5CCE003…A847`，gtbox-cli.exe 76,555,682B SHA-256 `1A211B1C…A064`，build-info sourceTreeClean=true。
- 真机 `r407` H1.89.7 rux（WaitSec220，隔离 data/home）：悬浮层“修改”页 8 按钮真实点击全部 ok（gold 0→10000、god/wall、全部恢复默认且 gold 保留、不遇敌、移速 2×/4×、全部恢复默认）；game PID25336、HMAC 会话 `d5b676278d2a8276`、hostTestExit0、elapsed242.5s、8 条 `RGSSEval=0` 日志、关闭 INFO 跳过无 WARN；`bridge-audit.jsonl` 3,306B 10 行同 session：`attach`→8×`action`(evalRc=0,ok,每条含 `stateDigest`)→`disable_skip`；独立从 result JSON 真实状态重算 SHA-256 **8/8 匹配**（`digest-verification.txt` ALL_MATCH True）。
- 数据保护：r406 selftest data/h-data、r407 runner data/home/evidence 已清理；无残留；真实 `%APPDATA%\Godot` 最新写入仍 2026-12-30 17:55。
- **边界**：`stateDigest` 仅状态字段 SHA-256 交叉校验摘要，不是 HMAC/签名；状态读回失败/缺失时为空串（未真机注入失败）；按钮动作后多一次状态 Eval 回读；未接入 G1 命名管道。完整证据见 `docs/evidence/round406-t2-rgss-audit-statedigest-1.89.7-2026-12-31.md`。

## 推送状态（Round315）
- 已随 Round315 从 E 镜像推送 GitHub main（`04ce09e3..7a2e23d0`，13提交；远端 main `7a2e23d0d0052449d187c7d3b2719709fae49ef2`）；1.89.6/1.89.7/1.89.8 首次上 GitHub；未 Release/tag/签名。
