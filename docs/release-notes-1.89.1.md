# GTBox 1.89.1 发布说明（Round284，本地，未推送/未 Release/未签名）

日期：2026-12-31
性质：**注入主线 T2 RGSS 收尾**：探针新增软禁用导出 `GTBoxRgssDisable`；宿主 `RgssInjectionClient.Dispose` 先短超时调用软禁用（清零探针 `AuthKey`/HMAC 缓冲并拒绝后续 Init/RunAuth/Run），再清零托管会话密钥并关闭句柄。**不做远程 FreeLibrary**（探针 DLL/Ruby aliases 仍驻留至游戏进程退出，属软卸载边界）。

## 变更（1.89.1）
- `experimental/RgssEvalProbe/GTBoxRgssProbe32.lpr`：新增 `AuthDisabled: Boolean=False` 与导出 `GTBoxRgssDisable(): LongInt; stdcall`（幂等；置 AuthDisabled、AuthReady=False、清零 AuthKey/HmacInner/HmacOuter/AuthEvalCount）；`GTBoxRgssAuthInit`/`GTBoxRgssRunAuth` 在禁用后返回 **-2019**；`GTBoxRgssRun` 在 AuthDisabled 或 AuthReady 时返回 **-2013**；`GTBoxAgentProcess` 在 AuthDisabled 或 AuthReady 时 Result2=**100009**。
- 探针重建（FPC 3.2.2 i386，`-Mdelphi -Twin32 -O2 -Xs -XX`）：`GTBoxRgssProbe32.dll` 40,960B，SHA-256 **`0550FE354F4B341FF0499427E5AFD3382133FFE5FFF084A3255859CF8A0DA909`**，导出 5 项（AuthInit/RunAuth/Disable/Run/AgentProcess）；已替换 `src/GTBox.App/Assets/rgss/GTBoxRgssProbe32.dll`（旧 `833FCD38…`）。
- `src/GTBox.App/RgssInjectionClient.cs`：TryAttach 解析并保存 `GTBoxRgssDisable` 地址；`Dispose` 置 `_disposed` 后对有效句柄创建远程线程调用 Disable（2s 超时，失败/超时/exit≠0 仅 Log.Warn，不抛），随后 `CryptographicOperations.ZeroMemory(_sessionKey)`+置空、清 `_exportAddr`/`_disableAddr`、CloseHandle；不远程 FreeLibrary。
- `src/GTBox.App/SelfTest.RgssProbe.cs`：内嵌 DLL 检查增加 `GTBoxRgssDisable` 字符串/导出断言；`NativeHostWindow` 看门狗注释更新为“Dispose 软禁用探针/清钥/关句柄”。
- 版本六文件 1.89.1；README release notes 链接更新。

## 验证（源码提交前）
- Debug 构建 App/Cli 0 错误；Debug 自测（隔离 `GTBOX_DATA_DIR`）：**1799/1799 全部通过**；RGSS 探针断言 PASS：`machine=0x14C size=40960 rgss300=True rgss301=True archivePath=False`（含 `GTBoxRgssDisable`）；日志 `r379-t2-rgss-disable\data-debug\logs\selftest-20261231-094136.log`。
- 32 位 FPC 独立语义测试 `probe_disable_check.exe`（加载新 DLL，不注入游戏）：exports init/runauth/run/disable 均 True；`init1=0`、`init2_after_ready=-2010`、`disable1=0`、`init_after_disable=-2019`、`runauth_after_disable=-2019`、`legacy_run_after_disable=-2013`、`disable2_idempotent=0`、`PROBE_DISABLE_CHECK PASS`。
- 构建踩坑：GNU `ar.exe` 在 G:/中文相关路径报 Permission denied；将 FPC 安装复制到 ASCII `E:\LinShi\AI\.gtbox-audit-tmp\fpc` 并在 `E:\LinShi\AI\.gtbox-audit-tmp\r379-build` 编译成功（产物随后复制回 G 审计/仓库）。
- 发布构建：源码提交 `337ba06ec891c8a97697bdef4541fc39cdc73a53`；`publish.ps1 -Version 1.89.1` exit0，zip `dist\GTBox-1.89.1-win-x64.zip` **112,861,016B** SHA-256 `A6AD73C9BE361D63752E9B7F377D7D65D8E77499E3674D5937ED9E17749FED6B`；`build_setup.ps1` exit0，`dist\GTBox-1.89.1-Setup.exe` **100,605,035B** SHA-256 `115407D1CBDAFA7755362D427C525D11D53F43221B21CD9634072D140C315A45`。
- H 静默安装 exit0：H `GTBox.exe`/`gtbox-cli.exe` 均 `1.89.1+337ba06ec891c8a97697bdef4541fc39cdc73a53`，build-info clean；H 自测 **1798/1798 全部通过**，探针资源断言含 `GTBoxRgssDisable`。
- H 1.89.1 sayoko 真机（GTBOX_RGSS_INJECT=1，隔离 runner/data/home）：探针 HMAC-SHA256 会话 `f28d9da99f25a1ac` 附加→注入桥已加载→悬浮层“修改”页真实点击（金钱+10000：金币0→10,000；无敌：关→开/已修改1；全部恢复默认：无敌关/已修改0/金币保留10,000），3 条“悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0”日志；负向测试 legacy_run=-2013、reinit=-2010、wrong_mac=-2012；hostTestExit=0、无残留。
- 正常关闭时游戏进程已先/同时退出，日志出现 `WARN RGSS 探针软禁用线程创建失败`（目标已不存在，探针随进程消失）；该路径不作为软禁用成功证据。**存活目标路径**：`GTBOX_RGSS_WATCHDOG_FORCE_DARK=1` 使注入后连续5秒近黑，10:11:49 中止 Ruby 并 Dispose（游戏 PID 7420 仍存活、`injectionLoaded=false`）；随后外部调用存活探针模块 `GTBoxRgssProbe32-0550FE354F4B.dll`：`GTBoxRgssAuthInit=-2019`、`GTBoxRgssRunAuth=-2019`、`GTBoxRgssRun=-2013`，证明 Dispose 已软禁用探针并清除密钥。详见 `docs/evidence/round379-t2-rgss-disable-1.89.1-2026-12-31.md`。

## 边界
- 软禁用只保证探针不再接受新 Eval（`GTBoxRgssDisable` 后 Init/RunAuth -2019、旧 Run -2013、AgentProcess 100009），**不卸载 DLL/Ruby aliases/hooks**；已进入 RGSSEval 的调用不受追溯；探针/宿主内存仍受同用户调试权限影响；无热卸载、无 G1 命名管道统一审计。
- 未做远程 FreeLibrary；看门狗仍仅注入后 30s 窗口；真实探针导致黑屏未复现；需 H 新版本 sayoko/rux 悬浮层真机回归确认（见证据文档）。
- 本地构建/安装/验证；1.89.0/1.89.1 已随 Round285 推送至 GitHub main（`5413afb999ea98efbb84782438ae9724307b65fa`）；未 Release、未 tag、未签名。
