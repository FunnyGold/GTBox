# GTBox 1.88.66 发布说明（Round99，本地，未推送/未 Release/未签名）

日期：2026-12-29
性质：**注入主线**（T1 真实目标暖轮/超时回滚收口 + T2 RGSS 探针 v3：RGSS300/301 双库与真实游戏直接注入验证）
上次 GitHub 推送：Round95（`dd6ae963`）；下次推送节点：Round105。

## 变更

### 1. T1 真实 `sayoko` 补证（无产品改动，H 1.88.65 CLI 实测）
- 暖轮：`inject-g1 --bridge --bridge-args h-sayoko-warm` → PID 28688、`echo:h-sayoko-warm`、审计 4 条 ok、窗口正常、`WM_CLOSE` exit0、1.16s、无残留。
- 超时回滚：不握手 payload（locale hook x86）+ `--timeout 2` → PID 47492、`HandshakeTimeout`、`rolledBack=true`、`terminated`、target exit -1、exit code 1、无残留；运行后 sayoko 完整清单 4086 文件/450,027,368 字节与基线一致。
- T1 v1 判据对照完成（详见证据文档 §A.3）：注入可观测、认证 IPC、受控桥命令、失败回滚（自测+真实目标）、干净退出、x64/x86 自测、真实非保护目标（sayoko x86）、未写脚本；边界：x64 真实目标未测、无 detach/unload、引擎级 Hook 属 T2/T6。

### 2. T2 RGSS 探针 v3（`experimental/RgssEvalProbe/GTBoxRgssProbe32.lpr`）
- 支持 `RGSS301.dll` / `RGSS300.dll` / `RGSS302.dll`（修复鲁克斯利亚遗迹 RGSS300 必返回 -1004 的问题）。
- `FindGameWindow` 同时检查顶层窗口自身与子窗口：支持独立直启（RGSS Player 顶层）与 GTBox 嵌入（子窗口）；修复直启返回 -1001。
- 移除 `GTBoxAgentProcess` 硬编码旧 `_archive-20261229\...\rgss_eval.txt` 文件读取，仅用 `GTBOX_RGSS_EVAL` 环境变量。
- FPC 3.2.2 i386 重建：39,424B，SHA-256 `14151faa49d5d7ad6a483ce342d4b025f895b7d683a935029140468cc491ea8e`，导出 `GTBoxRgssRun`/`GTBoxAgentProcess`；替换 `src/GTBox.App/Assets/rgss/GTBoxRgssProbe32.dll`。
- 新增 selftest 断言（x86 PE/双库/双导出/无旧归档路径）；Debug **1776→1777/1777 PASS**。

## 真实游戏直接注入审计（探针 v3，隔离 APPDATA，不写游戏文件）

| 样本 | PID | RGSS 库 | 探针基址 | `GTBoxRgssRun` | 标记文件 | 画面亮度（注入前→注入后→Eval后→6s后） | 关闭 |
|---|---|---|---|---|---|---|---|
| sayoko（x86 VX Ace） | 33052 | RGSS301 | 0xDD30000 | 0（成功） | `rgss=1.9.2 graphics=544x416` | 238.9→181.02→192.9→190.49 | WM_CLOSE exit0，无残留 |
| 鲁克斯利亚遗迹（x86 VX Ace） | 44412 | RGSS300 | 0xE540000 | 0（成功） | `rgss=1.9.2 graphics=640x480` | 119.92→120.88→120.69→120.85 | WM_CLOSE exit0，无残留 |

- 两游戏运行后完整目录清单与基线逐文件一致（sayoko 4086/450,027,368B；rux 1965/518,701,725B；same=true）；隔离 APPDATA/LOCALAPPDATA 0 文件。
- **黑屏根因未复现**：直启到稳定亮帧后再注入探针 v3，rux 未黑屏（~120 亮度）。历史黑屏在 GTBox 嵌入路径（嵌入后 4s 注入、再 30s Eval）且偶发；更可能来自嵌入/宿主流程或注入时机，而非探针加载本身；下一轮在嵌入路径复现并加看门狗/回滚。
- H 安装 `1.88.66+0526a33fb14ed10c010b244ba014de023e894368`（GTBox/CLI 一致）；H release selftest **1776/1776 PASS**（`r242-t2-rgss-probe\h-selftest\logs\selftest-20261229-124157.log`，新增探针断言通过）；H CLI bridge 烟测 PID 43248/`echo:h-r99`/exit0/298ms。
- E 镜像 dist 移除 1.88.61、保留 1.88.62–1.88.66 五版；G/E 已同步；未 push（Round99 非节点轮）。

## 边界

- T1 真实目标仅 x86 `sayoko`；x64 真实目标未测；无 detach/unload；`g1.echo` 为受控桥命令非引擎 Hook。
- T2 探针仍未接入统一 G1 桥/IPC；`RgssInjectionClient` 仍为 App 私有远程线程注入、仅 WOW64、无卸载；`NativeHostWindow` 嵌入路径尚未用探针 v3 复测；HeNTeRia 加密包尚未在探针 v3 下验收。
- 未 Release、未签名、未推送（Round99 非节点轮；main 仍 `dd6ae963`）。
