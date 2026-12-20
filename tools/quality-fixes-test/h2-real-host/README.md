# H2 真实 WebView2 宿主端到端验证工具（task-53）

本目录是 2026-12-20 对 GTBox 真实 `RuntimeHostWindow`（WebView2）做的 H2 实时补译
端到端验证的**可复现脚本与脱敏证据**。所有隔离数据/游戏副本/假服务接口都只放在
`E:\Downloads\DeepSeek\gtbox-audit-20261220\h2-real-host\`，不在仓库内；仓库内只新增本目录、
`docs\evidence\p0-h2-real-host-1.87.9.md` 和截图 `docs\evidence\h2-real-host-mv-realtime-top.png`。

## 结论速览（详见报告）

- 真实 GTBox Debug（1.87.7+4b63c26，源码同 1.87.8 逻辑）的 `RuntimeHostWindow` 在真实
  WebView2 Runtime `159.0.4402.72` 中加载隔离的真实 RPG Maker MV 1.6.2 样本，运行到 `Scene_Title`；
  `__gtbox.installed === true`。
- 默认关闭：页面 `typeof window.__gtboxH2 === "undefined"`、`startMessage.__h2Wrapped` 不存在、
  假 Provider 无请求、`POST /h2/translate` → 404。
- 在真实设置页勾选「启用实时补译」后：宿主 `ExecuteScriptAsync` 注入成功（回执 `ok/enabled/wrapped=true`），
  页面内构造的真实 `new Window_Message(...)` 显示未命中原文 → 本机服务 → 假 Provider（同回环）→
  301ms 时 `_textState.text` 与 `__gtboxH2.cached(原文)` 变为 `【译】古い門は内側から施錠されている。`。
- 释放：关开关/停服务后页面 `__gtboxH2` 被删除、`wrapped=false`、外部 POST 404；重启服务后新 token
  生效、旧 token → 401；关宿主后外部 POST 404（服务仍 `/health` 200）。
- **CDP 未打通**：`WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=19222` 未出现在
  `msedgewebview2.exe` 命令行。观测改用「隔离 fixture 的 `index.html` 追加一行 `<script src="js/h2_probe.js">`」
  的页面探针，通过 `new Image().src` 回传状态到本机 `127.0.0.1:18990`；探针不记录 token 原文，只记录其 8 位 FNV 指纹。

## 文件

| 文件 | 作用 |
|---|---|
| `launch_gtbox.py` | 以 `GTBOX_DATA_DIR=<隔离 data>` 与 WebView2 附加参数环境变量启动 Debug exe（Detached） |
| `write_configs.py` | 生成隔离 `data\settings.json` / `library.json` / `projects\h2-mv-real.project.json`（ProviderId=openai，BaseUrl=127.0.0.1:18980，占位假 Key） |
| `patch_index.py` | 仅对隔离副本 `www\index.html` 在 `</body>` 前追加探针 `<script>`；原件保存在 `tools\index.html.orig` |
| `h2_probe.js` | 注入隔离样本的观测/触发脚本：轮询 `__gtboxH2`/`__gtboxH2LastReceipt`/`__gtboxH2.stats()`，被包装后自动调用真实 `Window_Message.startMessage()` 并回传 `_textState.text`；用页面内 fetch 复测旧 token，只上报 HTTP 状态 |
| `beacon_server.py` | 127.0.0.1:18990 记录探针 GET `/log?ev=&d=` 到 `logs\probe.jsonl` |
| `uia-dump.ps1` / `uia-act.ps1` | PowerShell UIAutomation：导出 PID 下 WPF 树；`nav`/`button`/`toggle` 真实点击设置导航、启动服务、注入运行、勾选框 |
| `win_close.py` | 按 PID+标题发送 WM_CLOSE，用于正常关闭宿主/主窗口 |
| `shot_window.ps1` | 置前并截取宿主窗口 PNG |
| `extract_probe.py` | 从完整 `probe.jsonl` 提取关键事件与状态跳变快照 |
| `evidence\` | `fake-openai.jsonl`、`probe.jsonl`、`probe-key-events.jsonl`、`gtbox-20261220.log`、各阶段 UIA 树、截图副本 |

## 复现步骤（与本次执行一致）

前置（一次性）：创建 `E:\Downloads\DeepSeek\gtbox-audit-20261220\h2-real-host\{data,games,tools,logs}`；
`robocopy <h2-realtime-spike\mv-sample> <root>\games\H2MvReal /E /XD audio movies`；
`dotnet build tools\ui-lifecycle-regression\fake-openai\FakeOpenAi.csproj -c Release -o <root>\tools\fake-openai-bin`；
`python <root>\tools\write_configs.py`；`python <root>\tools\patch_index.py`（需先把探针复制到隔离副本 `www\js\h2_probe.js`）。

1. 启动假 Provider：`FakeOpenAi.exe --port 18980 --delay 200 --log <root>\logs\fake-openai.jsonl --ready <root>\logs\fake-openai.ready`
2. 启动探针记录服务：`python <root>\tools\beacon_server.py 18990`
3. 启动 GTBox：`python <root>\tools\launch_gtbox.py`（日志在 `<root>\logs\gtbox-stdout.log`，PID 在 `gtbox.pid`）
4. `uia-act.ps1 -TargetPid <pid> -Action nav -Match 设置` → `-Action button -Match 本地服务` → `-Action button -Match 启动服务`
5. `-Action nav -Match 游戏库` → `-Action button -Match 注入运行`；等约 8 秒，看 `probe.jsonl`：
   `scene=Scene_Title, gt=true, h2=undefined, wrapped=false`（默认关闭）。
6. `-Action nav -Match 设置` → `-Action button -Match 本地服务` → `-Action toggle -Match *`（开启实时补译）。
   约 1 秒内 `trigger`/`msg` 出现，`msg dt=301` 文本已是 `【译】…`，`fake-openai.jsonl` 出现 request/response。
7. 释放：再次 `toggle`（关）→ 外部 `POST http://127.0.0.1:18971/h2/translate` 应 404；
   回到设置点「停止服务」→ `h2=undefined`、旧 token 页面内 fetch 为网络错误；点「启动服务」→ 新 `tokHash`、
   旧 token 页面内 fetch 返回 401 `{"ok":false,"error":"unauthorized"}`。
8. 正常关闭宿主（`win_close.py <pid> "GTBox ·" close`）→ 外部 POST 404、`/health` 仍 200；
   正常关闭主窗口（`win_close.py <pid> "游戏翻译工作台" close`），停止 FakeOpenAi 与 beacon_server。

> 说明：`write_configs.py` 中的 `r2` settings 路径仅为读取本机既有隔离基线的默认字段，
> 不读取真实用户数据；所有 Provider 外网 BaseUrl 均被置为 `http://127.0.0.1:9/disabled` 且 Enabled=false。
