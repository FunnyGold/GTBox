# GTBox 1.88.65 发布说明（Round98，本地，未推送/未 Release/未签名）

日期：2026-12-29
性质：**注入主线**（G1 真实桥命令 g1.echo + 真实非保护目标 sayoko 注入/握手/只读校验/干净退出）
上次 GitHub 推送：Round95（`dd6ae963`）；下次推送节点：Round105。

## 变更

### 1. 可选真实桥命令 `command(g1.echo)`
- 原生 bootstrap：`GTBOX_G1_BRIDGE_CMD=1` 时握手为 `ping(1)→capabilities(2)→command(3, {"name":"g1.echo","args":"<args>"})→shutdown(4)`；校验响应 payload 必须为 `echo:<args>`；状态增加 `command`/`commandPayload`。默认关闭保持旧 3 步与 Round96/97 审计兼容。
- 宿主 `G1Session`：`BridgeSessionGate` 注册 allowlist `g1.echo`/`g1.host_info` + `commandHandler`（`g1.echo`→`echo:<args>`）；新增 `G1SessionOptions.EnableBridgeCommand`（默认 false）/`BridgeCommandArgs`；`G1HandshakeInfo` 增加 `CommandOk/CommandSkipped/CommandPayload`；握手成功判据在启用桥时要求 command ok。
- CLI `inject-g1`：新增 `--bridge`、`--bridge-args <参数>`；JSON/文本输出 command 字段；帮助更新（子命令仍 47）。
- 安全：仅白名单命令、无任意 eval/内存读写；响应仍由会话 HMAC 保护；状态文件不含密钥。

### 2. 真实非保护目标验证（VX Ace `sayoko` x86）
- `E:\Other\Game\F95Zon\玩一半\sayoko\Game.exe` 经 `G1Session` 注入：PID 31020、moduleBase `0x5A1B0000`、injectionThreadId 19280、注入 95ms；进程模块可见 `gtbox_g1_bootstrap.dll`；真实窗口 `Sayoko ~ The Summer we Wished Upon the Stars ~`；审计 4 条 ok（ping/capabilities/command `echo:sayoko-round98`/shutdown）；`WM_CLOSE` 后 exit 0、无残留；27/27 检查 PASS。
- 运行前后完整目录清单逐文件 SHA-256 对比：4086 文件/450,027,368 字节完全一致（0 新增/删除/改动；`Game.ini`/`Scripts.rvdata2`/`Game.exe` 哈希不变）；隔离 APPDATA/LOCALAPPDATA 0 文件；未写游戏文件/脚本。

### 3. 自测与回归
- 自测目标 `--bridge --wait-exit`：冷 x64 PID 48252/384ms、x86 PID 25628/363ms；暖 x64 PID 41916/335ms、x86 PID 35604/298ms；command 返回 `echo:round98-echo`/`echo:round98-warm`，审计 4 条 ok，exit 0。
- Round96 握手 harness（默认 3 步）四场景 `ALL_SCENARIOS_PASS`；Round97 生命周期 harness（x64/x86 优雅退出 + 超时回滚）`ALL_SCENARIOS_PASS`。

## 验证摘要

- 真实目标：`G1RealTargetProbe` 27/27 PASS；`sayoko-manifest-compare.json` `same=true`。
- Debug selftest：**1776/1776 PASS**（无新增断言）。
- H 安装 `1.88.65+43350a8901fd14a8aac6be616955b3368a46616d`（GTBox/CLI 一致）；H release selftest **1775/1775 PASS**（`r241-g1-real-bridge\h-selftest\logs\selftest-20261229-115432.log`）。
- 安装版 H CLI `--bridge --wait-exit`：x64 PID 40780/3156ms、x86 PID 5652/3063ms，`echo:h-round98`、审计 4 ok、exit0；H CLI 真实 sayoko（H 随包 x86 bootstrap）：PID 26480、`echo:h-sayoko-round98`、4 审计 ok、窗口正常、`WM_CLOSE` exit0、无残留；运行后目录清单再次 `same=true`、隔离 APPDATA 0 文件。
- E 镜像 dist 保留 1.88.61–1.88.65 五版（移除 1.88.60）；G/E 已同步；未 push（Round98 非节点轮）。

## 边界

- 真实目标为 x86 VX Ace `sayoko` 单轮；x64 真实目标未测；真实目标失败回滚未验证（回滚仍为自测目标）。
- `g1.echo` 是受控桥命令往返，不是引擎文本/Font Hook；真实目标无 detach/unload，`shutdown` 只结束会话，游戏继续运行并由 `WM_CLOSE` 正常退出。
- 未 Release、未签名、未推送（Round98 非节点轮；main 仍 `dd6ae963`）。
