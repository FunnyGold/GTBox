# Round136 证据（注入主线，T4-B 余项）：XUnity 安装器下载源 SHA-256 校验（1.88.86）

日期：2026-12-30 12:2x–12:4x（Asia/Shanghai）
轮次：Round 136（goal round 139；承接 Round135 推送节点；非推送节点，下一推送节点 **Round145**）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r280-t4b-hash-verify`
产品：**1.88.86**（`dbbed72d0a8c13e2d3bb16c40076a5adefdb1f5c`）；H 安装 `1.88.86+dbbed72d0a8c13e2d3bb16c40076a5adefdb1f5c`
性质：**注入主线（T4-B 余项）**：补上“下载源哈希校验”缺口——官方 zip 下载后先校验 SHA-256 再解压；不匹配拒绝解压并走既有失败自动回滚。离线 `--from` 路径不变。

## 1. 官方资产哈希复核（`r280-t4b-hash-verify\downloads\`，2026-12-30 实际下载）
| 资产 | 大小 | SHA-256 | 说明 |
|---|---|---|---|
| `BepInEx_win_x64_5.4.23.2.zip` | 637,157 B | `f752ce4e838f4c305b9da1404b6745f2cff23b8bfd494f79f0c84d0a01f59b46` | BepInEx 5.4.23.2 官方 release |
| `XUnity.AutoTranslator-BepInEx-5.6.1.zip` | 757,920 B | `fbb7d1bbe2c7cc168da6dccbc500fb74786a85a548f52495c8a1592ac46407f5` | 与 GitHub API `digest` 一致 |
| `XUnity.AutoTranslator-BepInEx-IL2CPP-5.6.1.zip` | 760,878 B | `9d6b26e9d4957459bdb64b6d4852edb39cd5e8d31c28e0a157cefd6510ada811` | 与 GitHub API `digest` 一致 |
| `BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.793+dbc82f0.zip` | 34,339,235 B | `5b63d7d0e92a2448ccd13b738ff95ff1cc1026c6d718555d4df8e6c824953ac4` | builds.bepinex.dev build 793 |

- BepInEx 5.4.23.2 的 GitHub API `digest` 为 null，因此以实际下载文件计算并复核；XUnity 两项与 API 摘要一致；IL2CPP 两个源仅下载/计算哈希，未做安装。

## 2. 实现（`dbbed72d`，1.88.86）
- `XUnityInstallCommand.cs`：4 个 URL 改 `public const` + 4 个 SHA-256 常量 + `ExpectedSha256For(url)` + `VerifySha256(file, expectedHex, out actualHex, out error)`；`InstallZip` 在下载完成（取得 zip、`size`）后、`ZipFile.ExtractToDirectory` 之前校验：通过打印 `  <label>：SHA-256 校验通过（<actual>；<KB> KB）`；失败打印 `SHA-256 校验失败：<err>；已拒绝解压安装` 并 `return false`——外层 `ok=false` → 既有失败路径 + `XUnityTransaction.Rollback` 自动回滚；未知源打印 `该下载源未配置 SHA-256，跳过校验`（当前 4 个源均配置）。
- 帮助新增“从官方源下载的 zip 会校验 SHA-256；不匹配则拒绝解压安装（按已有备份自动回滚）”。
- `SelfTest.XUnity.cs` 新增断言：`[PASS] XUnity 下载包 SHA-256：已知源哈希常量齐全/匹配通过/不匹配拒绝/格式非法与缺失文件拒绝  — knownOk=True ok=True bad=False badFmt=False missing=False`。

## 3. 真机：官方源在线下载安装（Bastion 工作副本 `work\game`；H 1.88.86 CLI；`GTBOX_DATA_DIR`/APPDATA/LOCALAPPDATA/TEMP/USERPROFILE 隔离；**不传 `--from`**）
- `gtbox-cli.exe xunity --prepare --game work\game --force --port 18791 --tmp-cjk-font none` → **exit 0（5.41s）**（`evidence\prepare-download.out.txt`）：
  - `BepInEx 5：下载中… https://github.com/BepInEx/BepInEx/releases/download/v5.4.23.2/BepInEx_win_x64_5.4.23.2.zip`
  - `BepInEx 5：SHA-256 校验通过（f752ce4e838f4c305b9da1404b6745f2cff23b8bfd494f79f0c84d0a01f59b46；622 KB）` → `BepInEx 5：安装完成（622 KB）`
  - `XUnity.AutoTranslator：下载中… https://github.com/bbepis/XUnity.AutoTranslator/releases/download/v5.6.1/XUnity.AutoTranslator-BepInEx-5.6.1.zip`
  - `XUnity.AutoTranslator：SHA-256 校验通过（fbb7d1bbe2c7cc168da6dccbc500fb74786a85a548f52495c8a1592ac46407f5；740 KB）` → `XUnity.AutoTranslator：安装完成（740 KB）`
  - 备份在游戏文件夹内：`_gtbox_backup\xunity-20261230-123545-363`；导出 16 条译文；③ health `体检结果：基础组件齐全`；`一键准备完成：组件齐全、译文已导出…`。
- 安装后关键文件哈希与 bastion-run 历史安装一致（`t4b-hash-result.json`）：`winhttp.dll` `d3b62f4c9c3e2196…`、`BepInEx/core/BepInEx.dll` `c65b42034bc8ffb9…`、`XUnity.AutoTranslator.Plugin.BepInEx.dll` `638ccae87686da8b…`、`Plugin.Core.dll` `2494ecc74d32efbc…`、`doorstop_config.ini` `4d5c6dfa0f771c6a…`、`.doorstop_version` `2744735fee2ee237…`，均与副本原有文件相同。
- 独立 `xunity --health --game work\game` → **exit 0**（基础组件齐全）；`xunity --uninstall --game work\game` → **exit 0**：`找到安装备份，执行回滚…已回滚到安装前状态`（备份保留在游戏内 `_gtbox_backup`）；工作副本随后删除；原 `r127-unity\copies\bastion-run` 未动（315 文件/157,302,130B、无 `_gtbox_backup`）；无残留进程。
- `t4b-hash-result.json`：prepareExit=0、healthExit=0、uninstallExit=0、hashPassLines 两条、downloadLines 两条、backups=[`xunity-20261230-123545-363`]、origBastion 315/157,302,130B/hasBackup=false、residual 全空。

## 4. 边界 / 未做
- `VerifySha256` 的不匹配拒绝分支由 Debug/H selftest 覆盖（`bad=False` 且原因含“不匹配”）；未做真实“篡改网络包”的端到端攻击测试；失败自动回滚逻辑复用 Round129 真机验证（无效 TMP 字体路径触发）。
- IL2CPP 两个下载源只做了下载/哈希常量/自测，未执行 `--il2cpp-auto` 安装（仍不宣称 IL2CPP 一键）。
- `--from <本地目录>` 路径未变（目录无 zip 可校验）；如需离线源哈希校验可后续加“本地 zip/清单”模式。
- 本轮仅改安装器与自测，未动 GUI；未重新启动 Bastion 游戏（无必要；TMP/渲染未改）。

## 5. 门禁与状态
- Debug selftest **1787/1787**（`selftest-debug\logs\selftest-20261230-122920.log`，含新 SHA-256 断言）；H selftest **1786/1786**（`verify\h-selftest\logs\selftest-20261230-123822.log`）。
- H CLI bridge：PID 4596、`echo:h-r136`、exit 0、304ms（`verify\cli-bridge.out.txt`）。
- 三游戏清单一致（`verify\three-games.json`）：sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B（same=True）。
- H 安装 `1.88.86+dbbed72d0a8c13e2d3bb16c40076a5adefdb1f5c`；E dist 保留 **1.88.82–1.88.86** 五版（移除 1.88.81）；G/E 提交同步后 clean；**未 push**（远端 main 仍 `57380a426a4e01a2e712f47a166017292abf0fc7`，Round135 推送结果；提交后本地/E 领先 **3** 提交：1.88.86 代码 `dbbed72d` + 本轮文档 + 推送记录）；无残留进程；共享任务无 in_progress。
- 文档：本证据、`release-notes-1.88.86.md`、`计划-T4-UnityMono-2026-12-30.md` §13；README/交接/目标 §5.57/路线图/P0/主计划 §51。

## 6. 下一步（Round137）
- T4-B/T4-C 余项：GUI“一键准备/补漏同步”入口、`--from` 本地源哈希/清单、安装器下载失败回退真机、或 T4-E 其它 Unity Mono 样本矩阵（A Small Village/Adelaide 等）/TMP 更多场景；也可开始 T5 Godot 原生桥/字体规划。下一推送节点 **Round145**。
