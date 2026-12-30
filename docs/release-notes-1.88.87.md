# GTBox 1.88.87 发布说明（Round137，本地，未推送/未 Release/未签名）

日期：2026-12-30
性质：**注入主线（T4-C 余项）**：新增 **`xunity --play --game <游戏目录> [--port 8731]`** 一键启动中文化——校验 BepInEx/XUnity 已就绪（否则提示先 `xunity --prepare`）→ 读游戏 `AutoTranslatorConfig.ini` 的本地 Url 端口（缺省 8731；`--port` 可覆盖并提示与配置不一致）→ 进程内启动 `XUnityBackendServer` → 启动游戏主 exe → 轮询打印命中/未命中日志 → 游戏退出后自动停止后端并输出统计（Ctrl+C 只停监控/后端，不杀游戏）。这样“一键准备（`--prepare`）+ 一键游玩（`--play`）”覆盖 T4-C 的安装/导出/后端/启动/命中日志链路；`--play` 不自动重装，需先 `--prepare`/`--install`。
产品提交：`37afd7826b24dbb8f0b8606c4d54b2ad7f98b0b3`（1.88.87）；H 安装 `1.88.87+37afd7826b24dbb8f0b8606c4d54b2ad7f98b0b3`。
上次 GitHub 推送：Round135（`57380a42`）；下次推送节点：工作轮 Round145。

## 变更（1.88.87）
- `src/GTBox.Core/CommandLine/XUnityCommand.cs`：
  - `HasInstalledXUnity(gameRoot)`：BepInEx 目录 + Doorstop 代理（winhttp.dll 或 version.dll）+ `BepInEx\core\BepInEx.Preloader.dll` + `BepInEx\plugins\**\*XUnity*` 均存在才 true。
  - `Play(game, project, options)`：非 Unity 拒绝；未安装提示 `xunity --prepare`；端口取 `XUnityBackendServer.ReadConfiguredPort(game.RootDir)`（优先 [Google] ServiceUrl / 其次 [Custom] Url，只接受回环），否则 8731；`--port` 显式覆盖并打印不一致注意；`XUnityBackendServer`（MissStatus=200）`Load(project)` + `Start(port)`（失败提示换端口）；`Process.Start` 启动 `game.ExePath`（WorkingDirectory=游戏根，UseShellExecute=false）；500ms 轮询 `TryTakeHit`/`TryTakeMiss` 打印 `命中 … → … [H/M]`、`未命中 …`、`未命中累计 N`；游戏退出后最终排空并打印 `游戏已退出（exit N）；后端已停止。命中 H 次，未命中 M 次。` 返回游戏退出码；`Console.CancelKeyPress` 取消 → 停监控/后端、不杀游戏；`finally` 释放后端。`Shorten` 辅助（截断 44/28 字）。
  - 帮助新增 `xunity --play` 行；`--play` 分支在项目加载后、`--export/--import` 等之后。复用 `XUnityBackendServer.ReadConfiguredPort`（既有）与 `XUnityCommand.ResolveGameTranslationDir`。
- `src/GTBox.App/SelfTest.XUnity.cs`：新增断言 `[PASS] XUnity --play 就绪判断与端口解析：缺 Doorstop 为 false、DLL 齐全为 true、读回本地 Url 端口 18791 — before=False noDoorstop=False after=True port=18791`（Debug 1788/1788，H 1787/1787）。
- 版本 1.88.87（六文件）。

## 验证与边界
- 真机（`r281-t4c-xunity-play`，Bastion 工作副本，H 1.88.87 CLI，隔离 data/home，离线源）：`xunity --prepare --game work\game --force --from 离线源 --port 18791 --tmp-cjk-font none` exit0（备份 `_gtbox_backup\xunity-20261230-125446-585`；导出16条；health 基础组件齐全）→ `xunity --play --game work\game`（不传 --port，从配置读 18791）：项目 226/可用译文16；`XUnity 后端已启动：http://127.0.0.1:18791/`；`启动游戏：…\Bastion.exe`；`游戏 PID=43872`；主窗口 `Bastion`/`UnityWndClass`/1920×1080 hwnd 55250168；XUnity 初始化（Chainloader/Loaded XUnity.AutoTranslator）；OCR `新 游 戏 … 退 出 画 廊 高 分 榜 制 作 人 员 v6d`；后端日志 `命中 High Scores → 高分榜 [3/2]`、`命中 Gallery → 画廊 [3/2]`、`命中 Quit → 退出 [3/2]`、`未命中 剧情长句`、`未命中 v6d`、`未命中累计 2`；WM_CLOSE 关游戏后 `游戏已退出（exit 0）；后端已停止。命中 3 次，未命中 2 次。`；`--play` 进程 exit 0；端口 18791 已关闭；残留0；LocalLow 快照还原 `same=True`；原 bastion-run 未动（315/157,302,130B、无 backup）。
- 边界：需先 `--prepare`/`--install`；未做 `--play` 自动安装；Ctrl+C 真实按键未真机测试（代码路径）；`--port` 与配置不一致的警告、非 Unity/未安装拒绝仅 selftest/代码覆盖；游戏 stdout（UnityMemory 配置行）会混入 `--play` 输出（无功能影响）；单样本 Bastion，未多轮暖启。
- 证据：`docs/evidence/round281-t4c-xunity-play-2026-12-30.md`。
