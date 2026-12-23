# 真实库样本 Round34：Oxygen Not Included（Steam）静态安全门 → 按规则跳过未启动（task-200，2026-12-23）

## 0. 结论

- **决定：SKIPPED_STATIC_NO_LAUNCH——未启动 OxygenNotIncluded.exe、未启动 H/GTBox、未启动 Steam、未登录/未联网/未下载、未创建 `run-actual-generic21.ps1`、未复制/未备份/未清缓存/未编辑任何游戏或存档。** 无本轮GUI、无本轮进程残留（系统Steam进程0）。
- **依据**：静态只读检查显示该 Steam 合法安装的 Oxygen Not Included 是 Unity/Klei Mono 游戏，**启动/认证路径接入 Steamworks.NET 与 Steam API，并含 Klei Steam 账号/登录集成**；而当前 Steam/steamwebhelper 进程数=**0**。按任务规则“若明显需要Steam客户端登录/DRM且当前未运行，则不启动，报告安全跳过（不要启动steam.exe）”，本代理选择不冒险启动——未实际运行验证其离线行为，也不冒称游戏绝对无法离线运行；如未来 Steam 在线/用户明确授权登录后测试，可再作候选。
- **H环境仅核对未运行**：安装版 `H:\Game\Other\GTBox\GTBox.exe`，FileVersion `1.87.49.0`，ProductVersion `1.87.49+309eb4d5dd54d9193e699e3f44c0f673c937c04b`，SHA256 `99BB7A8FE4DFF5B338BA38CCD0BAD808415F41922E688EEBCC18E9859A159CCF`（工作根HEAD `8b58774c`）。未改产品/版本、未commit/push/Release/签名、未联网。

## 1. 静态只读检查（15:41–15:43）

| 项 | 观察 |
|---|---|
| 目标真实exe | `H:\Game\Steam\steamapps\common\OxygenNotIncluded\OxygenNotIncluded.exe`，666,624B，mtime2024-12-02 18:37:30（未启动） |
| 安装目录 | `H:\Game\Steam\steamapps\common\OxygenNotIncluded`：867文件 / **3,063,014,907B**；含 `MonoBleedingEdge/`、`OxygenNotIncluded_Data/`、`UnityPlayer.dll`30,824,360B、`UnityCrashHandler64.exe`1,184,960B、`Restarter.exe`4,314,112B |
| 引擎/app.info | `OxygenNotIncluded_Data\app.info`：`Klei` / `Oxygen Not Included`；Unity Mono Managed程序集；UnityPlayer.dll；`ONI_LICENSE.txt`；`RuntimeInitializeOnLoads.json`/`ScriptingAssemblies.json` |
| Steamworks.NET说明 | `OxygenNotIncluded_Data\Plugins\Steamworks.NET.txt`：`Steamworks.NET Version: 20.1.0`、`Steamworks SDK Version: 1.53a`、`Steam API DLL Version: 06.91.21.57`、`Steam API64 DLL Size: 295336` |
| Steam API二进制 | `OxygenNotIncluded_Data\Plugins\x86_64\steam_api64.dll` **295,336B**（与说明的API64 DLL大小一致）；无 `steam_appid.txt`（安装深度≤3未见） |
| Steamworks托管库 | `OxygenNotIncluded_Data\Managed\com.rlabrecque.steamworks.net.dll`400,384B；`Assembly-CSharp-firstpass.dll`2,752,512B；`Assembly-CSharp.dll`12,775,936B |
| 关键字符串（只读静态） | `Assembly-CSharp-firstpass.dll`含UTF-16字符串 `SteamManager`、`SteamDistributionPlatform`、`KleiAccountSteam`、`/login/LoginViaSteam`、`SteamTicket`、`SteamAppTicket`、`Steam not initialized in time.`、`SteamAPI_Init() failed.`、`[Steamworks.NET] ... steam_api ...`；`Assembly-CSharp.dll`含 `SteamManager`、`Steamworks`、`SteamUGCService`、`SteamAchievementService`、`SteamRemoteStorage` 等（其余命中为游戏内蒸汽/Steam Deck字段，非全部启动依赖） |
| 当前Steam状态 | `Get-Process` 匹配 `^steam*` 计数 **0**（Steam/steamwebhelper未运行）；本任务未启动任何Steam/登录 |
| 静态判定 | Steamworks API + SteamManager + KleiAccountSteam `/login/LoginViaSteam` + SteamTicket/AppTicket + 未初始化/失败错误串 → 启动/账号认证路径与 Steam 客户端/服务紧密相关；在 Steam 未运行、禁止启动Steam/登录/下载的任务约束下，**按保守安全门跳过不启动**。未通过运行验证是否可无Steam离线进入；结论为静态安全判定，不判游戏损坏/H缺陷。 |

### 1.1 用户数据目录只读元数据（未复制/未读写内容/未修改）

| 路径 | 只读元数据 |
|---|---|
| `C:\Users\Administrator\Documents\Klei` 及 `…\OxygenNotIncluded` | ABSENT |
| `C:\Users\Administrator\AppData\LocalLow\Klei Entertainment` 及 `…\Oxygen Not Included` | ABSENT |
| `C:\Users\Administrator\AppData\Local\Klei\OxygenNotIncluded` | EXISTS，目录mtime **2024-10-09 12:11:19**；只读即时列举无条目（当时为空）；未打开/复制/修改任何潜在存档或配置 |

（该目录mtime说明机器过去可能有Klei/ONI痕迹，但不能证明H或用户近期运行；本任务未动任何文件。）

## 2. 执行/未执行清单（如实）

- **未执行**：`OxygenNotIncluded.exe` 启动；H1.87.49启动/UI点击；Steam/steamwebhelper启动或登录；`run-actual-generic21.ps1`创建（跳过后无需）；任何游戏/GTBox/Steam/steamwebhelper进程；任何窗口/OCR/luma采样（无运行帧）；任何截图/缓存/副本/备份。
- **未修改**：`run-actual-host*.ps1`、generic脚本、产品源码/版本/Release/签名、H真实库/用户数据、Steam安装、ONI目录/存档、注册表；未联网。
- **只读动作**：Get-Item/Get-ChildItem/Get-Process/Get-CimInstance枚举元数据；读取`Steamworks.NET.txt`、`app.info`、`ONI_LICENSE.txt`头部、目录文件大小/时间；对`Assembly-CSharp*.dll`/Steamworks.NET进行只读字节字符串检索（未执行程序集）；检查已知用户配置目录存在性（未打开文件）；写入本报告/轻量证据/audit静态日志。
- **新P0/P1**：无（未启动，不存在H运行证据；不把静态Steam依赖误报为H缺陷）。

## 3. 选样/后续建议

- `Oxygen Not Included` 在冷候选静态扫描（`cold-candidate-scan-2026-12-23.md`）曾标为“较干净Steam备选”是基于目录无可见crack/baselib/旧日志；深入只读检查发现其实际带完整 Steamworks.NET + KleiAccountSteam/login 接口与 fail 错误串，因此本轮按任务安全门**不硬试**，修正/补充前一静态候选印象。
- 若未来需要在 H 上测它：需在用户明确允许的 Steam 客户端已运行/已登录环境（或官方无DRM版本），并明确Steam云/存档风险；本代理不启动Steam/登录。若lead仍需“纯离线不需要Steam”的商业大型候选，前报告其它项（Civ VI可能2K账号/Steam；BG3 Steam/EULA；Kenshi/Taiwu Steamworks且旧日志）亦都需另行确认，不宜未授权强测。
- 未触碰E:\Other\Game其它样本，未启动BG3/CivVI/其它商业游戏。

## 4. 交付物/证据索引

| 项目 | 路径 |
|---|---|
| 本报告 | `H:\File\DeepSeek\GTBox\docs\evidence\library-actual-triage22-2026-12-23.md` |
| 轻量纯文本证据 | `H:\File\DeepSeek\GTBox\tools\compat-library-triage5\evidence\round22\{summary-round22.json, oni-static-evidence.txt}`（无PNG/缓存/副本；约数KB） |
| 外部audit日志（静态） | `H:\File\DeepSeek\gtbox-audit-20261223\logs\r22-static-oni.txt`（上文件副本；本轮无运行日志，因未启动） |
| 前报告 | `H:\File\DeepSeek\GTBox\docs\evidence\cold-candidate-scan-2026-12-23.md`、`library-actual-triage21-2026-12-23.md`；H1.87.49安装收尾见HEAD `8b58774c`（lead完成，本代理未push） |
