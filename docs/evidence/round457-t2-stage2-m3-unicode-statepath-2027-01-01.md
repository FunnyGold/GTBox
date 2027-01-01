# Round357 T2 Stage2 M3.5：实验探针 StatePath Unicode/UTF-16 状态路径

- 日期：2027-01-01
- 轮次：文档 Round357（goal round 356 自动轮；审计 **r479**）
- 性质：**T2 Stage2 M3.5 状态路径 Unicode 加固（实验探针/实验宿主/协议预研）**；操作入口是 `RealGameHarness` 与实验测试，**不是 GTBox 悬浮层按钮/UIA，不计入作弊 UI 验收**；未改产品代码/产品探针/产品资产，H 仍 **1.89.14+ff21057889877b36eaf832db5615668f9bb4fb8c**。
- 审计目录：`G:\AI\DeepSeek\gtbox-audit-20261224\r479-t2-stage2-m3-unicode-statepath`（manifest **81** 文件全部一致；`src/` 22、`fixtures/` 8）

## 1. 本轮改动

### 1.1 实验探针：UTF-16 配置与宽 API

`experimental/RgssEvalProbe/GTBoxRgssProbe32M3Real.lpr` → **82,423B** SHA-256 `53bb0974cf3874445fa6a3c10c2caa42855561268f7bd1fe005dfd130bb17204`；DLL **243,200B** SHA-256 `379aa70e3c0a86c1608694283e45e9c692855f8186876d62f9860d7ab244c013`；产品资产仍 40,960B SHA `0550fe35…0909`。

- 配置 V2 的 `StatePath`（原本就是 UTF-16 字段）不再限制 ASCII：改为接受 Unicode 宽字符，仅拒绝控制符 `< U+0020`；长度仍 1–255 WideChar。
- 新增固定缓冲 `G1StatePathW[0..255]`（宽字符）与 `G1StatePathUtf8[0..1023]`（UTF-8），通过 `WideCharToMultiByte(CP_UTF8=65001)` 转换后写入生成的 Ruby 状态脚本（脚本首行已有 `# encoding: UTF-8`）。
- 探针侧文件存在/删除/读取从 ANSI API 改为宽 API：`GetFileAttributesW`、`DeleteFileW`、`CreateFileW`+`ReadFile`（固定 4096B 缓冲，读取后正确关闭句柄）；`G1ResetState`/`Disable` 同时清零并归零两套路径缓冲。
- ASCII 路径行为保持不变：假 RGSS 宿主（ASCII 状态路径）的队列/停止/Disable/initwait/nonce 全矩阵继续通过。

### 1.2 真实 harness 使用中文状态文件路径并显式断言

`experimental/RgssG1M3/RealGameHarness.cs` → **66,666B** SHA-256 `a6ce3b616dfb9464fe2924f3e61c9397ae3eae7a2f0a5b135d903e52597c112a`：

- 两个会话的状态文件由 `g1-state.json`/`g1-state-2.json` 改为 **`g1-状态-1.json` / `g1-状态-2.json`**（位于隔离临时目录，真实路径写入报告 `statePath`/`statePath2`）。
- 新增断言：状态路径含非 ASCII Unicode 段（`状态`）；首次 `state_read` 后宿主 `File.Exists(statePath)` 为真（证明文件确实落在 Unicode 路径）。
- `Program.cs` 未改：仍 28,469B SHA `297a602a…16ba3a9a`；探针测试钩子/命令白名单/能力/帧格式均未变；产品 `GTBox.Core`/`RgssInjectionClient`/`RgssAudit`/产品探针/资产未改。

## 2. 验证结果（r479）

- **真实 rux 默认模式 3×68 PASS**（PID 54024 / 56420 / 54308；19,857 / 19,696 / 19,630 ms；`wm_quit(1)` exit0）：每轮均通过“路径含非 ASCII 段”与“Unicode 路径上状态文件存在”；状态读取/慢 Eval unknown/busy/pending G1Stop/pending Disable 4/2/2ms→0/-2019 全部通过；状态路径为 `…\isolated-home\Temp\g1-状态-1.json` 与 `…g1-状态-2.json`。
- **真实 rux running-disable 3×71 PASS**（PID 51984 / 54988 / 59116；25,585 / 25,546 / 25,641 ms；`wm_quit(1)` exit0）：Unicode 路径断言通过；运行中 Disable -2106 耗时 1500/1502/1501ms、在途 EOF 6003/6003/6003ms、第二次 Disable 4/3/3ms→0、AuthInit/G1InitV2 -2019。
- 回归：nonce 配额/TTL **3×14**（39,527 / 39,079 / 39,080 ms；1021 次后 quota、窗口 5,979/5,975/6,007ms、TTL 后首次恢复、宿主 waited 37187/37156/37188ms）；initwait **3×7**、队列 **3×25**、停止/Disable **3×39**、假 RGSS **3×9**、C# **3×98**、stub **23**。
- 审计 `r479-t2-stage2-m3-unicode-statepath`，manifest **81** 项全部一致；真实 `%APPDATA%\Godot` 仍 2026-12-30 17:55（本地）；rux 目录未改、无 `Scripts.gtbox.rvdata2`、无残留进程。

## 3. 边界

- Unicode StatePath 只用中文 BMP 段“状态”验证；**未测**补充平面字符/代理对、emoji、接近 255 字符上限的长路径、UNC 长路径/混合大小写路径。仍为固定缓冲（255 WideChar / 1024 UTF-8）。
- 未验/未修：真实 rux running Eval <5s 完成前 Disable、`CancelIoEx` 取消完成无限等待、生命周期多线程压力、跨模块 bootstrap 旧 +77 共存、真实效果/F8/实时地图。
- 仍为实验探针/实验宿主/协议预研，**不是 GTBox UI 作弊验收**；未改产品代码/产品探针/资产；M4 默认 OFF 与真正 GTBox UI 按钮/UIA 验收尚未做；非推送节点（**下一推送节点 Round365**）。

## 4. 下一步

1. 继续 T2 收尾：`CancelIoEx` 有界完成、真实 rux running Eval <5s 完成前 Disable、生命周期多线程并发压力、跨模块 bootstrap 旧 +77 共存；再评估 `StatePath` 更长/代理对/UNC 边界。
2. 评估 G1 验签/审计/密钥清零提升到 `GTBox.Core`、`RgssInjectionClient` 卸载边界与 M4 默认 OFF。
3. 下一推送节点 **Round365**；最终必须以 GTBox 自身 UI 控件/UIA → 宿主注入桥 → 真实状态读回完成作弊验收。
