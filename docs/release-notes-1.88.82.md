# GTBox 1.88.82 发布说明（Round129，本地，未推送/未 Release/未签名）

日期：2026-12-30
性质：**注入主线（T4-B）**：Unity XUnity 安装**事务化**——`xunity --install` 默认安装前备份到游戏文件夹内 `_gtbox_backup\xunity-<时间戳>\`（`pre\` + `manifest.json` 记录 winhttp.dll/version.dll/doorstop_config.ini/.doorstop_version/BepInEx 目录的安装前状态与 sha256），安装失败（含 TMP fallback 失败）自动回滚；新增 `xunity --rollback`（按备份恢复并校验哈希）、`xunity --uninstall`（有备份回滚/无备份按安装项删除）、`xunity --health`（只读体检：Mono/IL2CPP、Doorstop 代理与 target、BepInEx.dll 版本、XUnity 插件、TMP fallback、最近备份）。
产品提交：`5ff50f5338106ab5ff8318e5f5905bb7114f8370`（1.88.82）；H 安装 `1.88.82+5ff50f5338106ab5ff8318e5f5905bb7114f8370`。
上次 GitHub 推送：Round125（`bb9d1ff7`）；下次推送节点：工作轮 Round135。

## 变更（1.88.82）

- 新增 `src/GTBox.Core/CommandLine/XUnityTransaction.cs`：`CreateBackup(gameRoot, out backupDir, out error)`（在 `<gameRoot>\_gtbox_backup\xunity-<yyyyMMdd-HHmmss-fff>\pre\` 备份受保护顶层项：winhttp.dll、version.dll、doorstop_config.ini、.doorstop_version、BepInEx 目录；`manifest.json` 记录 existed{kind,size,sha256}）；`Rollback(gameRoot, backupDir)`（校验 backupDir 必须在 `<gameRoot>\_gtbox_backup\` 下；删除/恢复受保护项；对安装前存在的文件校验 sha256）；`FindLatestBackup`；`RemoveInstalled`；`Sha256File`。
- `XUnityInstallCommand.cs`：
  - 安装前默认 `CreateBackup`（`--no-backup` 可显式跳过；备份失败则拒绝写入并返回 2）；打印“备份：已把将变更项…备份到游戏文件夹内：<dir>”。
  - BepInEx/XUnity 安装失败路径、TMP 中文字体 fallback `Invalid/Failed` 路径：若存在备份则自动 `Rollback` 并打印 `已自动回滚到安装前状态：…`，仍返回 2。
  - 成功输出追加 `回滚/卸载：xunity --rollback --game <游戏>；xunity --uninstall --game <游戏>；健康检查：xunity --health --game <游戏>` 与本次备份路径。
  - 新增 `RunRollback`（`--rollback [--backup latest|<目录>]`）、`RunUninstall`、`RunHealth`（只读：构建 Mono/IL2CPP、winhttp/version 代理、doorstop_config enabled/target 与目标存在、BepInEx.dll 版本、XUnity.AutoTranslator.Plugin.*.dll、`XUnityTmpCjkFont.DescribeStatus`、最近备份）。
- `XUnityCommand.cs`：参数分发新增 `--rollback/--uninstall/--health`（均在参数检查/项目加载前），帮助文本更新。
- `SelfTest.XUnity.cs`：新增断言 `XUnity 安装事务：备份到游戏目录内（_gtbox_backup）并回滚恢复原文件/删除新增项`（备份→破坏/新增→回滚→校验）。
- 版本号 bump 到 1.88.82（六文件）；Debug selftest **1784/1784**（+1 新断言）、H selftest **1783/1783**。

## 真机验收（Bastion 工作副本；H 1.88.82 CLI；隔离 GTBOX_DATA_DIR/APPDATA/TEMP/USERPROFILE；仅操作审计 work 目录内副本，原 `r127-unity\copies\bastion-run` 与 E 原版未触碰）

### A. 有历史安装状态（`t4b-tx-result.json`；`health0/install1/health1/uninstall1/install2/rollback/install_fail.out.txt`）
- 副本 = `r127-unity\copies\bastion-run`（已装 BepInEx/XUnity，54 项受保护文件）；离线源 `gtbox-compat-20261221\other\offline\xunity-bepinex5`。
- `xunity --health --game <副本>` → **exit 0**（Mono；Doorstop=winhttp.dll；doorstop_config enabled=True target=BepInEx\core\BepInEx.Preloader.dll 目标存在=True；BepInEx.dll 5.4.23.2；XUnity 插件 3 个；TMP fallback 未部署；无备份）。
- `xunity --install --game <副本> --force --from <离线源> --port 18791 --tmp-cjk-font none` → **exit 0**：`备份：已把将变更项…备份到游戏文件夹内：…\_gtbox_backup\xunity-20261230-100638-998`；`BepInEx：从本地复制 4 项`；`XUnity：已按 --force 重新安装/复制`；`字体：Microsoft YaHei`；`TMP中文字体fallback：已关闭`；`配置：已更新`；备份目录 `_gtbox_backup\xunity-20261230-100638-998` 存在；`winhttp.dll`/`BepInEx.dll`/`XUnity.AutoTranslator.Plugin.BepInEx.dll` 与离线源 sha256 一致（installedMatchesOffline 全 True）。
- `xunity --health` 安装后 → **exit 0**，`体检结果：基础组件齐全`，列出最近备份。
- `xunity --uninstall --game <副本>` → **exit 0**：`找到安装备份，执行回滚：…xunity-20261230-100638-998` → `已回滚到安装前状态…`；受保护项 **54 文件哈希与基线完全一致**（uninstall_vs_base same=True）。
- 再安装（备份 `…100642-276`）→ `xunity --rollback --game <副本>` **exit 0** → 受保护项 **54 文件哈希回到基线 same=True**。
- 失败自动回滚：`xunity --install --game <副本> --force --from <离线源> --port 18791 --tmp-cjk-font C:\Windows\Fonts\__gtbox_no_such_font__.ttf` → **exit 2**（`TMP中文字体fallback：未部署（字体不可用：文件不存在…）`、`安装未完全成功…`）→ `已自动回滚到安装前状态：已回滚到安装前状态（备份：…100644-886…）` → 受保护项 **54 文件哈希回到基线 same=True**。
- 原 `r127-unity\copies\bastion-run` 副本保持不变（origCopyUnchanged=True、无 `_gtbox_backup`）。

### B. 干净状态（`t4b-tx-clean-result.json`；`install_clean/rollback_clean/install_clean_fail/health_after_rollback.out.txt`）
- 工作副本移除受保护项模拟干净游戏（基线 0 项）；`xunity --install --force --from <离线源> --tmp-cjk-font none` **exit 0** → 新增 **53 文件**（winhttp.dll、doorstop_config.ini、.doorstop_version、BepInEx/config/AutoTranslatorConfig.ini、BepInEx/core/… 等）；`xunity --rollback` **exit 0** → 受保护项 **0 项（与干净基线一致 same=True）**（新增全部删除，`_gtbox_backup` 保留备份）。
- 干净状态失败路径（无效 TMP 字体）→ **exit 2** + 自动回滚 → 受保护项 **0 项 same=True**；`xunity --health` 随后 **exit 3** 正确报缺基础组件并列出最近备份。
- 测试副本运行后删除；无残留进程。

## 门禁与状态
- Debug selftest **1784/1784**（`r273-t4b-unity-tx-install\selftest-debug\logs\selftest-20261230-095557.log`，含新事务断言 PASS）；H selftest **1783/1783**（`verify\h-selftest\logs\selftest-20261230-101249.log`）；CLI bridge PID 38324 / `echo:h-r129` / exit 0 / 2933ms。
- 三游戏清单一致：sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B；原 bastion-run 副本未改动。
- H 安装 `1.88.82+5ff50f5338106ab5ff8318e5f5905bb7114f8370`；E dist 保留 **1.88.78–1.88.82** 五版（移除 1.88.77）；G/E 同步 clean；未 push（远端 main `bb9d1ff7…`，下次 Round135）。

## 边界
- 本轮验证限于安装事务/回滚/卸载/健康检查命令行；**未**在真机上做“安装→启动 Bastion→XUnity 加载→主菜单中文 OCR”的端到端运行（T4-C 范围），也未做下载 zip 的哈希校验（`--from` 离线源路径未校验源文件哈希；T4-B 后续可补）、TMP fallback 成功部署与 IL2CPP 路径。
- 异常中断（进程被杀/断电）时不会自动回滚，但备份已落盘可用 `--rollback --backup <目录>` 手动恢复；`_gtbox_backup` 备份保留在游戏文件夹内不自动清理（按约束不复制到 H/audit、不擅删）。
- 未 Release/未签名/未推送（Round135 节点）。
