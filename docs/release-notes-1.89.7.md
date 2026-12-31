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
- 发布/H、真机 rux 8 按钮 `stateDigest` 验证待本轮后续填写。
