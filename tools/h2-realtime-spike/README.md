# tools/h2-realtime-spike —— H2 实时补译（默认关闭）技术验证 PoC

研究报告与实测记录：[`docs/evidence/p0-h2-realtime-spike.md`](../../docs/evidence/p0-h2-realtime-spike.md)。

## 目录
| 文件 | 作用 |
| --- | --- |
| `h2_bridge.js` | H2 注入桥（纯 JS，默认关闭）。在现有 `RuntimeInjection` 字典补丁外层包 `Window_Message.prototype.startMessage`：未命中→清洗控制码→仅回环带 token 的 POST→缓存/去重/限流/预算；译文到达且消息仍当前时重启消息窗回填。 |
| `../../src/GTBox.Core/Runtime/H2RealtimeBridge.cs` | 生产侧新文件（可选新类，不改 `RuntimeInjection.cs`）：`H2RealtimeOptions` + `H2RealtimeBridge.BuildScript()`，模板由 `sync_csharp.py` 从 `h2_bridge.js` 逐字生成。 |
| `sync_csharp.py` | 同步/校验 `h2_bridge.js` 与 C# 模板（`--check` 只比对）。 |
| `gen_h2_script/` | 小型 net10.0 控制台，把真实 `H2RealtimeBridge.BuildScript` 输出为 JS（验证 C# 可编译且产物可直接跑 harness）。 |
| `run_harness.py` | 无外网、仅 127.0.0.1：静态游戏页 origin + 独立端口 mock 翻译服务（token/CORS 预检/预算 429/服务端缓存/延迟失败注入）+ Edge headless CDP 驱动。另含 `--security-probe`。 |
| `harness.html` / `harness.js` / `engine_adapter.js` | 浏览器内测试场景；`real-mv` 模式加载仓库外隔离副本的真实 MV 1.6.2 `rpg_windows.js` 原型，只 stub 位图/窗口管理部分；`stub` 模式为不依赖样本的极简 MV 语义模拟器（额外测控制码清洗）。 |
| `evidence/` | 实测 JSON 证据（`run-real-mv.json`、`run-stub.json`、`run-real-mv-csharp-*.json`、`security-probe.json`、C# 生成的脚本）。 |

## 复现（无 Node，需要 Python 3 + websocket-client + 本机 Edge）
```powershell
cd E:\Downloads\DeepSeek\GTBox\tools\h2-realtime-spike
py -X utf8 run_harness.py --engine stub    --out evidence/run-stub.json
py -X utf8 run_harness.py --engine real-mv --out evidence/run-real-mv.json
py -X utf8 run_harness.py --security-probe --out evidence/security-probe.json

# C# 编译 + 用真实 BuildScript 产物直跑（输出可重定向到审计目录，避免在仓库留 bin/obj）
dotnet build gen_h2_script\GenH2Script.csproj -c Release --artifacts-path <审计目录> -p:NuGetAudit=false
& <审计目录>\bin\GenH2Script\release\GenH2Script.exe --mode lib --out evidence\h2_script_from_csharp_lib.js
py -X utf8 run_harness.py --engine real-mv --bridge evidence\h2_script_from_csharp_lib.js --out evidence\run-real-mv-csharp-lib.json
```
`real-mv` 默认从 `E:\Downloads\DeepSeek\gtbox-audit-20261220\h2-realtime-spike\mv-sample\www\js\rpg_windows.js` 读取隔离副本，可用 `--mv-js` 改路径；不读写原游戏目录，不调用真实 Provider/API Key。

## 安全边界
- 全部服务只绑定 `127.0.0.1` 随机端口；mock 译文为预置中文或 `【机翻】原文` 占位，不是真实翻译，不产生真实费用。
- H2 桥拒绝非回环 endpoint、弱 token；mock 对缺失/错误 token 返回 401、对非回环/缺失 Origin 返回 403，并校验 CORS 预检。
- 未修改 `RuntimeInjection.cs`、`LocalHttpServer.cs`、`LocalTranslationServer.cs`、XAML、版本号；不 commit/push/Release/签名。
