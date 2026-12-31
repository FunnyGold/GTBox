# Round292 证据：GTBox 1.89.3——修正 1.89.2 Dispose 提前跳过竞态（始终先 Disable；退出目标 INFO 跳过无 WARN；H 双真机）

日期：2026-12-31 11:1x–11:3x；轮次：Round292；产品 **1.89.3**（源码 `c520d11feae61e69244e9f3d3d53247dd2e43d12`）；H 安装 `1.89.3+c520d11feae61e69244e9f3d3d53247dd2e43d12`；注入主线 T2 RGSS 收尾修正；审计 `r387-t2-rgss-dispose-quiet-1.89.2`（目录名沿用起始版本，最终 1.89.3）。

## 1. 1.89.2 的问题与撤回
- 1.89.2 改动：Dispose 先 `GetExitCodeProcess` 检查，若 `!= StillActive` 则 INFO 跳过 Disable。
- H 1.89.2 FORCE_DARK 真机（11:17:10）：看门狗中止后日志 `INFO RGSS 探针软禁用跳过：目标进程已退出`，但外部 0.8s 后查询：游戏进程仍存活、探针 `GTBoxRgssProbe32-0550FE354F4B.dll` 仍加载（base246939648）；外部调用 `AuthInit=-2010`（仍已认证）、`RunAuth=-2016`、`Run=-2013`——**Disable 未执行**，探针仍可用。原因：目标“退出码已置但进程/探针仍短暂可调用”，提前跳过属竞态缺陷。
- 处理：1.89.2 标记为未推送/被修正的本地中间版本；删除 G dist 中 1.89.2 目录/zip/Setup；E dist 未收录。

## 2. 1.89.3 修正
- `RgssInjectionClient.Dispose`：**始终先尝试**远程调用 `GTBoxRgssDisable`；成功（线程退出码0）→ INFO `RGSS 探针已软禁用（AuthDisabled/密钥清零；DLL 驻留至游戏退出）`；创建线程失败或调用超时/非0时再查 `GetExitCodeProcess`——目标已退出 → INFO `RGSS 探针软禁用跳过：目标进程已退出（探针随进程消失）`；存活 → 仍 WARN；随后清零 `_sessionKey`、清地址、CloseHandle；不 FreeLibrary。
- 版本六文件 1.89.3；`release-notes-1.89.2.md` 加撤回说明；新增 `release-notes-1.89.3.md`。

## 3. 构建/发布/H
- Debug 构建 0 错误；Debug 自测 **1799/1799**（`selftest-debug3-1799.log`）；H 自测 **1798/1798**（`selftest-h3-1798.log`）。
- 源码提交 `c520d11f…`（干净）；`publish.ps1 -Version 1.89.3` exit0：zip **112,875,140B** SHA `64F7832752994EA7E0A506E9FB2DA37B857FA8B4D596D1DF80CF88815E0F77CC`；`build_setup.ps1` exit0：Setup **100,607,438B** SHA `99D5F53A2BAAEB7D1834A22BBC573EC7E4DE00E0DF57830D4803373B1263D84B`。
- H 静默安装 exit0：H `GTBox.exe`/`gtbox-cli.exe` 均 `1.89.3+c520d11feae61e69244e9f3d3d53247dd2e43d12`。
- E dist：同步 1.89.3（目录/zip/Setup），移除最旧 1.88.97；现 **1.88.98、1.88.99、1.89.0、1.89.1、1.89.3**（1.89.2 撤回不收录）；Setup/zip G/E 哈希一致。

## 4. H 1.89.3 真机验证
### 4.1 FORCE_DARK 存活目标（run-watchdog，`watchdog-1893.out.txt`、`watchdog-result.json`、`host-data-log-1893.txt`）
- host+game found pid **27956**；11:31:15 探针已附加（HMAC 会话 `76bec49f31168424`）；11:31:20 `WARN …注入后画面连续近黑（luma=0.0，streak=5，连续5秒），中止 Ruby 执行并回滚注入客户端`；`injectionLoaded=false`、`process_alive=true`。
- 宿主日志 **11:31:20 `INFO  RGSS 探针已软禁用（AuthDisabled/密钥清零；DLL 驻留至游戏退出）`**（无跳过/无 WARN）。
- 外部查询目标探针 `GTBoxRgssProbe32-0550FE354F4B.dll` base **191823872**：`GTBoxRgssAuthInit rc=-2019`、`GTBoxRgssRunAuth rc=-2019`、`GTBoxRgssRun rc=-2013`（wait均0）。证明 Dispose 始终先调用 Disable 的修正有效。
- 无残留进程。

### 4.2 正常关闭目标已退出（run-normalclose，`result.txt`、`host-data-log.txt`、`host-run.out.txt`）
- sayoko runner WaitSec70（无 UI 动作，`GTBOX_RGSS_INJECT=1`）：11:33:40 探针已附加（gameHwnd=0xD0BF6，HMAC 会话 `fdd5ff8f86163b06`）；11:34:11 日志 `INFO …等待期间宿主关闭/游戏退出，放弃后续 Ruby 执行` + **`INFO RGSS 探针软禁用跳过：目标进程已退出（探针随进程消失）`**；无软禁用 WARN；无残留。
- 该路径未执行注入完成（关闭发生于30s等待期），只验证“目标退出时 Dispose 跳过并 INFO、不 WARN”。

## 5. 数据保护与边界
- H runner 使用隔离 data/home；真实 `%APPDATA%\Godot` 未触碰（最新写入仍 2026/12/30 17:55）；本次 `r387-*` 与 `r379-forcedark` 测试 data/home 已清理；无残留进程；未改原样本。
- 边界：仅 Dispose 顺序/日志优化；探针 DLL/Ruby aliases 仍驻留至游戏退出、不 FreeLibrary；无热卸载；无 G1 命名管道统一审计；HMAC 无 nonce/重放；真实探针黑屏未复现；1.89.3 未 push（记录提交后本地领先10，下一节点 Round295）。
