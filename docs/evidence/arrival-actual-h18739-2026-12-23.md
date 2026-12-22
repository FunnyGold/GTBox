# 真实 Arrival 直接自愈验证（H1.87.39 实际安装版，2026-12-23 Round24）

> 用户新规则：直接对 `E:\Other\Game` 的真实游戏做变更，不创建隔离副本、不额外备份。本轮未复制游戏、未还原坏状态；真实 LocalLow 由 H1.87.39 产品自愈自然修复。

- **真实游戏**：`E:\Other\Game\合集\NTRMAN合集\Arrival of the Goddess v1.05\ArrivaloftheGoddess.exe`（未修改游戏目录文件）。
- **GTBox**：`H:\Game\Other\GTBox\GTBox.exe`，1.87.39+7601412e…，实际 PID28236，SHA256 `4C925E0F…C9EA2`；独立 GTBox 数据 `H:\File\DeepSeek\gtbox-audit-20261223\data\arrival-h18737-actual-h18739`；经真实 UI「注入运行」→NativeEmbedSession。脚本 `tools\compat-arrival\run-host-arrival-actual.ps1`（由旧H1.87.37 runner改真实游戏根/新audit根，无复制/无LocalLow恢复代码）；日志 `r24-arrival-actual-h18739.log` 与 GTBox日志拷贝于 `tools\compat-arrival\evidence\actual-h18739\`。
- **真实 LocalLow 自愈**：原 `C:\Users\Administrator\AppData\LocalLow\NTRMAN\ArrivaloftheGoddess\NaninovelData\Saves\Settings.json` 0字节；GTBox日志 `[06:53:44] [Naninovel自愈] 检测到0字节设置…已可逆备份为…`；实际生成 `Settings.json.gtbox-empty-bak-20261223-065344-300`（0B，保留原0B内容/mtime2026-12-15 05:18:13）。游戏自身重建 `Settings.json` **1051B**（mtime06:54:00），无NRE，到标题。**测试后不再恢复坏0字节状态**：当前真实LocalLow已是游戏重建的合法Settings，用户之后可直接启动。
- **保持不动**：`GlobalSave.nson` 2103B，SHA256 `852E5728131FFD49F4FB36E8FF639270962B42A4829633CBAEC697054D531B8B`（原哈希不变）。
- **画面/OCR**（子窗 UnityWndClass title ArrivaloftheGoddess rect1264×711 winAspect1.7778）：t10/t16 luma0.19/std3.53/7色暗过渡；**t24 luma79.25/std42.63/colors628** OCR含`Build v1.05 / Arrival [of the] Goddess / ©2024-2025 NTRMAN`；t32 **luma80.74/std43.88/colors629**；**t38 luma80.43/std43.48/colors674**，子窗OCR `Press or Click anywhere to Start / Arrival Goddesg / Build v1.05 / ©2024-2025 NTRMAN`（OCR把Goddess误识Goddesg属识别误差）。
- **关闭/残留**：`gameGoneMs=hostGoneMs=mainForegroundMs=1004ms`、returnedToMain=True、前景为GTBox ownPid、residualGamePids=[]、未强杀游戏；测试 GTBox28236由脚本finally清理，无残留进程。
- **未验**：未点击 Start/进入主菜单/正文/翻译/存档/缩放；未测外置默认 `LaunchGame` 真机（当前UI卡片只暴露注入运行/开始翻译）；未测日区启动；仅Arrival真实样本。历史H1.87.37/H1.87.38复验与坏状态还原记录保留在旧文档；本轮结果是真实用户环境已自愈可启动标题。
