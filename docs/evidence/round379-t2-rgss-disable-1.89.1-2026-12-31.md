# Round284 证据：GTBox 1.89.1——RGSS 探针软禁用 `GTBoxRgssDisable` + 宿主 Dispose 清钥/短超时调用（H 真机）

日期：2026-12-31 09:4x–10:1x；轮次：Round284；产品 **1.89.1**（源码提交 `337ba06ec891c8a97697bdef4541fc39cdc73a53`）；H 安装 `1.89.1+337ba06ec891c8a97697bdef4541fc39cdc73a53`；**注入主线 T2 RGSS 收尾**。

## 1. 实现
### 1.1 探针（`experimental/RgssEvalProbe/GTBoxRgssProbe32.lpr`）
- 新增 `AuthDisabled: Boolean = False` 与导出 `GTBoxRgssDisable(): LongInt; stdcall`：幂等；`AuthDisabled=True`、`AuthReady=False`、`FillChar(AuthKey/HmacInner/HmacOuter,0)`、`AuthEvalCount=0`。
- `GTBoxRgssAuthInit`/`GTBoxRgssRunAuth`：禁用后返回 **-2019**；`GTBoxRgssRun`：`AuthDisabled or AuthReady` 返回 **-2013**；`GTBoxAgentProcess`：`AuthDisabled or AuthReady` 时 `Result2=100009`。
- 新 DLL（FPC 3.2.2 i386，`-Mdelphi -Twin32 -O2 -Xs -XX`）：40,960B，SHA-256 **`0550FE354F4B341FF0499427E5AFD3382133FFE5FFF084A3255859CF8A0DA909`**；导出 5 项（AgentProcess/AuthInit/Disable/Run/RunAuth）；替换 `src/GTBox.App/Assets/rgss/GTBoxRgssProbe32.dll`（旧 `833FCD38…`）。
- 构建踩坑：GNU `ar.exe` 在 G: 构建目录报 Permission denied；将 FPC 安装复制到 ASCII `E:\LinShi\AI\.gtbox-audit-tmp\fpc`、在 `E:\LinShi\AI\.gtbox-audit-tmp\r379-build` 编译成功（产物复制回 G 审计/仓库；E 临时目录已清理）。

### 1.2 宿主（`src/GTBox.App/RgssInjectionClient.cs`）
- `TryAttach` 解析并保存 `GTBoxRgssDisable` 地址（`_disableAddr`）。
- `Dispose`：置 `_disposed` → 若句柄有效，创建远程线程调用 `GTBoxRgssDisable`（2s 超时；失败/超时/exit≠0 仅 `Log.Warn`，不抛）→ `CryptographicOperations.ZeroMemory(_sessionKey)`+置空 → 清 `_exportAddr`/`_disableAddr` → CloseHandle；**不远程 FreeLibrary**。
- `SelfTest.RgssProbe` 增加 `GTBoxRgssDisable` 字符串检查；`NativeHostWindow` 看门狗注释更新为 Dispose 软禁用/清钥/关句柄。

### 1.3 版本
- 1.89.1（三个 csproj、publish.ps1、GTBox.iss、README release notes 链接）；新增 `docs/release-notes-1.89.1.md`。

## 2. Debug/探针语义验证（提交前）
- Debug 构建（修复 `code` 未赋值 CS0165 后）App/Cli 0 错误；Debug 自测 **1799/1799 全部通过**；RGSS 探针断言 PASS：`machine=0x14C size=40960 rgss300=True rgss301=True archivePath=False`（含 Disable）；日志 `selftest-debug-1799.log`。
- FPC 32 位独立语义测试 `probe_disable_check.exe`（加载新 DLL，不注入游戏）：exports 均 True；`init1=0`、`init2_after_ready=-2010`、`disable1=0`、`init_after_disable=-2019`、`runauth_after_disable=-2019`、`legacy_run_after_disable=-2013`、`disable2_idempotent=0`、**PROBE_DISABLE_CHECK PASS**（`build/probe-disable-check.out.txt`）。

## 3. 发布 / H 安装
- 源码提交 `337ba06e…`（干净）；`publish.ps1 -Version 1.89.1` exit0：zip **112,861,016B** SHA `A6AD73C9BE361D63752E9B7F377D7D65D8E77499E3674D5937ED9E17749FED6B`；`build_setup.ps1` exit0：Setup **100,605,035B** SHA `115407D1CBDAFA7755362D427C525D11D53F43221B21CD9634072D140C315A45`。
- H 静默安装 exit0：H `GTBox.exe`/`gtbox-cli.exe` 均 `1.89.1+337ba06ec891c8a97697bdef4541fc39cdc73a53`，build-info version1.89.1/sourceTreeClean true；H 自测 **1798/1798 全部通过**（`selftest-h-1798.log`；探针断言含 Disable）。
- E dist 同步 1.89.1 并保留 5 版：移除最旧 1.88.96，现 **1.88.97–1.89.1**；Setup/zip G/E SHA 一致。

## 4. H 1.89.1 sayoko 悬浮层作弊 UI 真机回归
- 条件：H 1.89.1 runner（隔离 data/home，`GTBOX_RGSS_INJECT=1`、`GTBOX_NEW_OVERLAY_SKIP_GUIDE=1`），真实 UE 点击/UIA 悬浮层“修改”页按钮；无游戏内 F8/脚本安装。
- 时间线/证据（`run-sayoko\hmac-overlay-result.json`、`host-run.out.txt`、`host-data-log.txt`）：
  - 10:03:45 嵌入；10:04:03 首帧等待完成 15065ms luma=205.5；10:04:08 探针已附加（gameHwnd=0x24083C，HMAC-SHA256 会话 **`f28d9da99f25a1ac`**）；10:04:39 30s 稳定等待完成 luma=205.8、注入桥已加载。
  - 负向认证：legacy_run=-2013、reinit=-2010、wrong_mac=-2012。
  - 操作入口/真实读回：
    - 点击“金钱 +10000”（1199.5,355.5）→ 状态 `金币 10,000 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 96 D 标题 (1,0) · 已修改 0 项`；
    - 点击“无敌”（1263.0,368.5）→ `金币 10,000 · 无敌 开 … · 已修改 1 项`；
    - 点击“全部恢复默认”（1199.0,398.5）→ `金币 10,000 · 无敌 关 · 穿墙 关 · 不遇敌 关 · 移速 1× · 地图 96 D 标题 (1,0) · 已修改 0 项`。
  - 日志 3 条：`悬浮层修改器：金钱 +10000 / 无敌开关 / 全部恢复默认…已执行（悬浮层按钮→RgssInjectionClient.Eval→RGSSEval=0；未写脚本）`；hostTestExit=0、wmClose=true、elapsed 156.9s、无残留。
- **正常关闭边界**：脚本 WM_CLOSE 后 10:04:58 日志 `WARN RGSS 探针软禁用线程创建失败；已关闭客户端句柄（探针可能驻留至游戏退出）`——此时游戏进程已先/同时退出，句柄失效，探针随进程消失；该 WARN 不作为软禁用成功证据（软禁用只在目标仍存活时才有意义）。

## 5. FORCE_DARK 看门狗中止→存活目标 Dispose 软禁用验证
- 条件：H 1.89.1 sayoko runner，`GTBOX_RGSS_INJECT=1` + 诊断 `GTBOX_RGSS_WATCHDOG_FORCE_DARK=1`（隔离 data/home，waitSec=70）；外部脚本 `run-watchdog\watchdog_probe_disable.py` 在观测到中止日志后查询目标探针。
- 时间线（`run-watchdog\watchdog-result.json`、`watchdog2.out.txt`、`host-run.out.txt`、`host-data-log.txt`）：
  - host+game found（pid **7420**）；10:11:43 探针已附加（gameHwnd=0x80BFC，HMAC 会话 `577e70dcef28eb31`）；
  - 10:11:49 `WARN RGSS: 注入桥：注入后画面连续近黑（luma=0.0，streak=5，连续5秒），中止 Ruby 执行并回滚注入客户端…`；`injectionLoaded=false`（未执行 Ruby/hook）；游戏进程仍存活 `process_alive=true`；
  - 中止后 0.4s 查询：探针模块 `GTBoxRgssProbe32-0550FE354F4B.dll` base **246939648** 仍加载；外部远程调用：
    - `GTBoxRgssAuthInit` → **-2019**（wait=0）
    - `GTBoxRgssRunAuth` → **-2019**（wait=0）
    - `GTBoxRgssRun` → **-2013**（wait=0）
  - 该次日志无“软禁用线程创建失败”WARN；证明宿主 Dispose 在目标存活时成功调用 `GTBoxRgssDisable` 并清零探针密钥。
- 性质：看门狗故障注入（非真实渲染黑屏、非作弊 UI 验收）；不夸大真实探针黑屏已复现。

## 6. 数据保护与边界
- H runner 使用隔离 data/home；真实 `%APPDATA%\Godot` 未触碰（最新写入仍 2026/12/30 17:55）；本次测试 data/home 标签 `r379-*` 已清理；无 GTBox/sayoko/Game 残留进程；未改原样本/未写脚本。
- 边界：软禁用仅阻止后续 `AuthInit/RunAuth/Run`，不卸载 DLL/Ruby aliases/hooks；已进入的 RGSSEval 不追溯；无 G1 命名管道统一审计；HMAC 无 nonce/重放绑定；正常关闭时目标先退出会导致 WARN（可后续以进程存活检查静默）；看门狗仅 30s 窗口；真实探针黑屏未复现。
- 未 push（记录提交后本地领先12，下一节点 Round285）。
