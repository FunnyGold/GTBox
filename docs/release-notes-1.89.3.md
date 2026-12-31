# GTBox 1.89.3 发布说明（Round292，本地，未推送/未 Release/未签名）

日期：2026-12-31
性质：**注入主线 T2 RGSS 收尾修正**：修正未推送中间版 1.89.2 的软禁用跳过竞态，并保留“正常关闭目标已退出不再打 WARN”的日志清理。

## 变更（1.89.3）
- `src/GTBox.App/RgssInjectionClient.cs` `Dispose`：
  - **始终先尝试** `CreateRemoteThread(GTBoxRgssDisable)`（不再在调用前用 `GetExitCodeProcess` 提前跳过——目标退出瞬间可能仍短暂可调用探针，提前跳过会让探针保持可用）；
  - 成功（线程退出码 0）→ `Log.Info("RGSS 探针已软禁用（AuthDisabled/密钥清零；DLL 驻留至游戏退出）")`；
  - 创建线程失败或调用超时/非0退出码时：检查 `GetExitCodeProcess`，若 `processState != StillActive(0x102)` → `Log.Info("RGSS 探针软禁用跳过：目标进程已退出（探针随进程消失）")`（不再 WARN）；否则保持 WARN；
  - 随后仍清零 `_sessionKey`、清地址、CloseHandle；不远程 FreeLibrary。
- 版本六文件 1.89.3；1.89.2 标记为未推送/被修正的本地中间版本。

## 验证（源码提交前）
- Debug 构建 0 错误；Debug 自测 **1799/1799**（见证据）。
- 真机：H 1.89.3 FORCE_DARK 存活目标中止后应为 INFO `RGSS 探针已软禁用`，且外部探针调用 AuthInit/RunAuth = **-2019**、Run=-2013；正常关闭（游戏先退出）应为 INFO `RGSS 探针软禁用跳过` 且无 WARN。详见 `docs/evidence/round387-t2-rgss-dispose-quiet-1.89.2-2026-12-31.md`（含 1.89.2 失败/hotfix 记录）。

## 边界
- 仅 Dispose 调用顺序/日志优化；探针 DLL/Ruby aliases 仍驻留至游戏退出；不提供热卸载；无 G1 命名管道统一审计；HMAC 无 nonce/重放绑定。
- 仅本地构建/安装/验证；未 Release/tag/签名；1.89.3 未 push（下一节点 Round295 再按节奏处理）。
