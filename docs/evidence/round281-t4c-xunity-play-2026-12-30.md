# Round137 证据（注入主线，T4-C 余项）：`xunity --play` 一键启动中文化真机通过（1.88.87）

日期：2026-12-30 12:4x–13:0x（Asia/Shanghai）
轮次：Round 137（goal round 140；承接 Round136；非推送节点，下一节点 **Round145**）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r281-t4c-xunity-play`
产品：**1.88.87**（`37afd7826b24dbb8f0b8606c4d54b2ad7f98b0b3`）；H 安装 `1.88.87+37afd7826b24dbb8f0b8606c4d54b2ad7f98b0b3`
性质：**注入主线（T4-C 余项）**：新增 `xunity --play`——一键本地后端 + 启动游戏 + 命中/未命中日志 + 游戏退出自动停后端；补完“一键准备 → 一键游玩”链路（仍需先 `--prepare`）。

## 1. 实现（`37afd782`，1.88.87）
- `XUnityCommand.cs`：`HasInstalledXUnity(gameRoot)`；`Play(game, project, options)`：
  - 非 Unity 拒绝；未装 BepInEx/XUnity → `✗ 还没装好 BepInEx/XUnity：先运行 xunity --prepare --game "<root>" … 再 xunity --play。` return 1。
  - 端口：`XUnityBackendServer.ReadConfiguredPort(game.RootDir)`（优先 [Google] ServiceUrl、其次 [Custom] Url，只接受回环）→ 默认 8731；`--port` 显式覆盖；与配置不一致时打印注意。
  - `using var server = new XUnityBackendServer { MissStatus = 200 }; server.Load(project); server.Start(port)`；失败提示换端口 return 1。
  - `Process.Start(new ProcessStartInfo { FileName = game.ExePath, WorkingDirectory = game.RootDir, UseShellExecute = false })`；打印 PID 与“游戏退出后自动停止后端。Ctrl+C 只停止监控/后端，不杀游戏。”
  - 500ms 轮询 Drain（`TryTakeHit/TryTakeMiss`，`命中 … → … [H/M]`、`未命中 …`、`未命中累计 N`）；游戏退出后最终排空并打印 `游戏已退出（exit N）；后端已停止。命中 H 次，未命中 M 次。`，返回游戏退出码；`Console.CancelKeyPress` 取消 → 停后端、不杀游戏；`finally` Dispose 后端。`Shorten` 截断 44/28 字。
  - 帮助新增 `xunity --play`；`--play` 在项目加载后、export/import/sync 之后处理。
- `SelfTest.XUnity.cs` 新断言：`[PASS] XUnity --play 就绪判断与端口解析：缺 Doorstop 为 false、DLL 齐全为 true、读回本地 Url 端口 18791 — before=False noDoorstop=False after=True port=18791`。

## 2. 真机验证（Bastion 工作副本 `work\game`；H 1.88.87 CLI；`GTBOX_DATA_DIR`/APPDATA/LOCALAPPDATA/TEMP/USERPROFILE 隔离；离线源 `gtbox-compat-20261221\other\offline\xunity-bepinex5`；audit 26.6s）
1. `xunity --prepare --game work\game --force --from <离线源> --port 18791 --tmp-cjk-font none` → **exit 0（3.76s）**：备份 `_gtbox_backup\xunity-20261230-125446-585`；导出16条；health `体检结果：基础组件齐全`；`一键准备完成：组件齐全、译文已导出…`。
2. 审计启动 `gtbox-cli.exe xunity --play --game work\game`（**不传 `--port`**，期望读配置 18791）：play pid **45592**；输出（`evidence\play.out.txt`）：
   - `项目：bastion-run（226 条，可用译文 16 条）`
   - `XUnity 后端已启动：http://127.0.0.1:18791/`
   - `启动游戏：G:\AI\DeepSeek\gtbox-audit-20261224\r281-t4c-xunity-play\work\game\Bastion.exe`
   - `游戏 PID=43872；游戏退出后自动停止后端。Ctrl+C 只停止监控/后端，不杀游戏。`
   - （中间混入游戏自身 stdout：`[UnityMemory] Configuration Parameters …` 多行，无功能影响，记录为边界）
   - `命中 High Scores  →  高分榜   [3/2]`
   - `命中 Gallery  →  画廊   [3/2]`
   - `命中 Quit  →  退出   [3/2]`
   - `未命中 The looming shape of the Bastion is finally …`
   - `未命中 v6d`
   - `未命中累计 2`
   - `游戏已退出（exit 0）；后端已停止。命中 3 次，未命中 2 次。`
3. 游戏侧：`--play` 自动启动的 `Bastion.exe` PID **43872**；主窗口 `hwnd=55250168 / title=Bastion / cls=UnityWndClass / rect=[0,0,1920,1080]`；`Chainloader startup complete`、`Loaded XUnity.AutoTranslator` 均出现；截图 `evidence\bastion-play.png`（1920×1080，mean 25.0/std 39.8，HWND_TOPMOST 确保前台）；OCR（`bastion-play.ocr-zh-Hans-CN.txt`）：
   `新 游 戏 The looming shape Of the Bastion is finally in sight. TWO brothers sta n d ready tO unlock its many doors and unseal the mysteries Of this fO rg Otte n place... 退 出 画 廊 高 分 榜 制 作 人 员 v6d`
4. 收尾：审计 WM_CLOSE 关 Bastion → `--play` 进程 **exit 0**（最终输出见上）；`Get-NetTCPConnection -LocalPort 18791 -State Listen` → **closed**；`Bastion.exe`/`gtbox-cli.exe`/`UnityCrashHandler64.exe` 残留均 0；工作副本与 LocalLow 快照删除。
5. 防护：运行前快照真实 `C:\Users\Administrator\AppData\LocalLow\Impy\Bastion` 4 文件，结束后恢复并哈希比对 `localLowRestoredSame=True`（4/4 同 sha256/size）；原 `r127-unity\copies\bastion-run` 未动（315 文件/157,302,130B、无 `_gtbox_backup`）。

## 3. 边界 / 踩坑
- `--play` **不自动安装/导出**：需先 `xunity --prepare`（或 --install + --export）。未安装时提示先 `--prepare` 的分支由 `HasInstalledXUnity` 自测覆盖（缺 Doorstop=false、DLL 齐全=true），未另做无 BepInEx 目录真机。
- Ctrl+C“只停监控/后端不杀游戏”为代码路径，本轮未真实按键验证；`--port` 与配置不一致警告未触发（本轮 --play 不传 --port，读配置 18791，正好一致）；非 Unity 拒绝未真机。
- 游戏 stdout（UnityMemory 参数行）混入 `--play` 输出；不影响后端/日志；若需要可后续在 ProcessStartInfo 重定向输出并转发/丢弃。
- 单样本 Bastion、单次运行；未多轮暖启；`--play` 启动的游戏使用 CLI 继承的隔离 HOME 环境（真实 LocalLow 仍由快照/还原保护）。
- 本轮未动 XUnityBackendServer 本体/安装器/GUI。

## 4. 门禁与状态
- Debug selftest **1788/1788**（`selftest-debug\logs\selftest-20261230-124736.log`，含 `--play` 新断言）；H selftest **1787/1787**（`verify\h-selftest\logs\selftest-20261230-125756.log`）。
- H CLI bridge：PID 47964、`echo:h-r137`、exit 0、333ms（`verify\cli-bridge.out.txt`）。
- 三游戏清单一致（`verify\three-games.json`）：sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B（same=True）。
- H 安装 `1.88.87+37afd7826b24dbb8f0b8606c4d54b2ad7f98b0b3`；E dist **1.88.83–1.88.87**（移除 1.88.82）；G/E 提交同步后 clean；**未 push**（远端 main `57380a426a4e01a2e712f47a166017292abf0fc7`；提交后本地/E 领先 **5** 提交；下一引擎推送节点 **Round145**）；无残留进程；共享任务无 in_progress。
- 文档：本证据、`release-notes-1.88.87.md`、`计划-T4-UnityMono-2026-12-30.md` §14；README/交接/目标 §5.58/路线图/P0/主计划 §52。

## 5. 下一步（Round138）
- T4 收尾/补强：GUI“一键准备/一键启动”入口（当前为 CLI `--prepare` + `--play`）、`--play` Ctrl+C/端口冲突/未安装真机、其它 Unity Mono 样本矩阵、TMP 更多场景；或 T5 Godot 原生桥/字体规划起步。下一推送节点 **Round145**。
