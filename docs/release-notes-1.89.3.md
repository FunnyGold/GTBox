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
- 发布/H：源码提交 `c520d11feae61e69244e9f3d3d53247dd2e43d12`；`publish.ps1 -Version 1.89.3` exit0，zip `dist\GTBox-1.89.3-win-x64.zip` **112,875,140B** SHA-256 `64F7832752994EA7E0A506E9FB2DA37B857FA8B4D596D1DF80CF88815E0F77CC`；`build_setup.ps1` exit0，`dist\GTBox-1.89.3-Setup.exe` **100,607,438B** SHA-256 `99D5F53A2BAAEB7D1834A22BBC573EC7E4DE00E0DF57830D4803373B1263D84B`。
- H 安装 `1.89.3+c520d11feae61e69244e9f3d3d53247dd2e43d12`；H 自测 **1798/1798 全部通过**；Debug 1799/1799。
- **H 1.89.3 FORCE_DARK 存活目标**：看门狗中止（游戏 PID 27956 存活、`injectionLoaded=false`）后宿主日志 `INFO RGSS 探针已软禁用（AuthDisabled/密钥清零；DLL 驻留至游戏退出）`；外部调用目标探针 `GTBoxRgssProbe32-0550FE354F4B.dll`（base 191823872）：`GTBoxRgssAuthInit=-2019`、`GTBoxRgssRunAuth=-2019`、`GTBoxRgssRun=-2013`；无残留。
- **H 1.89.3 正常关闭**（sayoko runner WaitSec70，无 UI 动作）：探针附加 HMAC 会话 `fdd5ff8f86163b06`；关闭时日志 `INFO …等待期间宿主关闭/游戏退出，放弃后续 Ruby 执行` + `INFO RGSS 探针软禁用跳过：目标进程已退出（探针随进程消失）`；**无软禁用 WARN**、无残留。
- 1.89.2 的失败记录：H 1.89.2 FORCE_DARK 中止时因“先查退出码”跳过了 Disable，日志 `INFO 软禁用跳过`，但外部探针仍返回 AuthInit -2010/RunAuth -2016/Run -2013（目标仍短暂存活、探针仍可用）；已撤回 1.89.2 并从 G dist 删除其产物、E dist 未收录。详见 `docs/evidence/round387-t2-rgss-dispose-quiet-1.89.3-2026-12-31.md`。

## 边界
- 仅 Dispose 调用顺序/日志优化；探针 DLL/Ruby aliases 仍驻留至游戏退出；不提供热卸载；无 G1 命名管道统一审计；HMAC 无 nonce/重放绑定。
- 仅本地构建/安装/验证；未 Release/tag/签名；1.89.3 已随 Round295 推送至 GitHub main（`5413afb9..c4e1b2f6`；远端 main `c4e1b2f65112b01007563cc30dda92e7771f1d2d`）；未 Release/tag/签名。
