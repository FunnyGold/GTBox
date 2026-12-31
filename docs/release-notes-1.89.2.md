# GTBox 1.89.2 发布说明（Round292，本地中间版本，已被 1.89.3 修正；未推送/未 Release）

> **撤回说明**：1.89.2 为未推送的本地中间版本。其 Dispose 先查退出码再决定是否调用 Disable，在 FORCE_DARK 存活目标中止测试中出现“进程已标记退出但探针仍短暂可调用”，导致跳过软禁用（外部 AuthInit -2010/RunAuth -2016 仍可到达）；已由 **1.89.3** 修正为“始终先尝试 Disable，失败且进程退出才 INFO 跳过”。

日期：2026-12-31
性质：**注入主线 T2 RGSS 收尾小修**：`RgssInjectionClient.Dispose` 先查询目标进程退出码——若目标已退出则 INFO 跳过软禁用（不再误报 `WARN 探针软禁用线程创建失败`）；若目标存活，软禁用成功后记录 INFO `RGSS 探针已软禁用`。不改变探针/软禁用语义、不 FreeLibrary。

## 变更（1.89.2）
- `src/GTBox.App/RgssInjectionClient.cs`：新增 P/Invoke `GetExitCodeProcess`；`Dispose` 在调用 `GTBoxRgssDisable` 前检查 `processState != StillActive(0x102)`：
  - 已退出 → `Log.Info("RGSS 探针软禁用跳过：目标进程已退出（探针随进程消失）")`，不创建远程线程、不 WARN；
  - 存活或查询失败 → 既有短超时调用 Disable；成功 → `Log.Info("RGSS 探针已软禁用（AuthDisabled/密钥清零；DLL 驻留至游戏退出）")`；失败/超时仍 WARN；随后清零 `_sessionKey`、关句柄。
- 版本六文件 1.89.2（三个 csproj、publish.ps1、GTBox.iss、README release notes 链接）；新增本说明。

## 验证
- 源码提交前 Debug 构建 0 错误；Debug 自测 **1799/1799**（预期，实际见证据）；H 1.89.2 安装与真机结果记录在 `docs/evidence/round387-t2-rgss-dispose-quiet-1.89.2-2026-12-31.md`。
- 真机目标：H 1.89.2 正常关闭（游戏先退出）日志应为“软禁用跳过”INFO 且无 WARN；FORCE_DARK 存活目标中止后日志应为“RGSS 探针已软禁用”INFO，外部探针调用仍 -2019/-2019/-2013。

## 边界
- 仅 Dispose 日志/存活检查优化；探针 DLL/Ruby aliases 仍驻留到游戏退出；不提供热卸载；无 G1 命名管道统一审计；HMAC 无 nonce/重放绑定。
- 仅本地构建/安装/验证；未 Release/tag/签名；1.89.2 尚未 push（下一节点 Round295 再按节奏处理）。
