# Round129 证据（注入主线，T4-B）：Unity XUnity 安装事务化——备份/回滚/卸载/健康检查 + Bastion 工作副本真机验证（1.88.82）

日期：2026-12-30 09:5x–10:2x（Asia/Shanghai）
轮次：Round 129（goal round 132；承接 Round128；非推送节点，下次推送 Round135）
工作根：`G:\AI\DeepSeek`；仓库：`G:\AI\DeepSeek\GTBox`；审计：`G:\AI\DeepSeek\gtbox-audit-20261224\r273-t4b-unity-tx-install`
版本：**1.88.82**（产品提交 `5ff50f5338106ab5ff8318e5f5905bb7114f8370`；H 安装 `1.88.82+5ff50f5338106ab5ff8318e5f5905bb7114f8370`）
性质：**注入主线（T4-B）**：Unity Mono 安装事务化——安装前备份（游戏文件夹内）、失败自动回滚、`--rollback/--uninstall/--health`；真机验证在 Bastion 工作副本上完成（移动/拷贝仅限审计 work 目录；原副本/E 原版未触碰）。

## 1. 实现（`5ff50f53`，1.88.82）
- 新增 `src/GTBox.Core/CommandLine/XUnityTransaction.cs`：`ProtectedTopLevel={winhttp.dll,version.dll,doorstop_config.ini,.doorstop_version,BepInEx}`；`CreateBackup` → `<gameRoot>\_gtbox_backup\xunity-<yyyyMMdd-HHmmss-fff>\pre\` + `manifest.json`（existed 记录 kind/size/sha256）；`Rollback`（backupDir 必须在 `<gameRoot>\_gtbox_backup\` 下；删除/恢复受保护项；对原存在文件校验 sha256）；`FindLatestBackup`；`RemoveInstalled`；`Sha256File`。
- `XUnityInstallCommand.cs`：安装前默认 `CreateBackup`（`--no-backup` 跳过；备份失败拒绝写入并 return 2）；BepInEx/XUnity `!ok` 与 TMP CJK `Invalid/Failed` 失败路径自动 `Rollback` 并打印 `已自动回滚到安装前状态：…`（仍 return 2）；成功输出补 `回滚/卸载/健康检查` 命令与备份路径；新增 `RunRollback`（`--rollback [--backup latest|<目录>]`）、`RunUninstall`（有备份→回滚；无备份→RemoveInstalled）、`RunHealth`（只读：Mono/IL2CPP、Doorstop 代理、doorstop_config enabled/target 及目标存在、BepInEx.dll 版本、XUnity 插件、TMP fallback 状态、最近备份）。
- `XUnityCommand.cs`：`--rollback/--uninstall/--health` 分发（在项目加载/参数检查前）+ 帮助更新。
- `SelfTest.XUnity.cs`：新增断言（备份→破坏/新增→回滚→校验恢复/删除）；Debug selftest **1784/1784**、H selftest **1783/1783**。

## 2. 真机 A：有历史安装状态（`t4b-tx-result.json`；`health0/install1/health1/uninstall1/install2/rollback/install_fail.out.txt`）
- 工作副本（审计 `work\game`，从 `r127-unity\copies\bastion-run` 复制；54 项受保护文件）；离线源 `G:\AI\DeepSeek\gtbox-compat-20261221\other\offline\xunity-bepinex5`。
- `xunity --health`：exit 0（Mono；winhttp.dll 存在；doorstop_config enabled=True target=BepInEx\core\BepInEx.Preloader.dll 目标存在=True；BepInEx.dll 5.4.23.2；XUnity 3 插件；TMP fallback 未部署；无备份）。
- `xunity --install --game <副本> --force --from <离线源> --port 18791 --tmp-cjk-font none`：exit 0；`备份：…游戏文件夹内：…\_gtbox_backup\xunity-20261230-100638-998`；`BepInEx：从本地复制 4 项`；`XUnity：已按 --force 重新安装/复制`；`字体：Microsoft YaHei`；`TMP中文字体fallback：已关闭`；`配置：已更新`；`installedMatchesOffline`（winhttp.dll/BepInEx.dll/XUnity.AutoTranslator.Plugin.BepInEx.dll）全 True。
- `xunity --health` 安装后：exit 0，`体检结果：基础组件齐全`，列出最近备份 `…100638-998`。
- `xunity --uninstall --game <副本>`：exit 0 `找到安装备份，执行回滚：…xunity-20261230-100638-998`→`已回滚到安装前状态…`；受保护项 **54 文件哈希与基线一致**（diff_uninstall_vs_base.same=True）。
- 再安装（备份 `…100642-276`）→ `xunity --rollback --game <副本>` exit 0 → 受保护项 **54 文件哈希回到基线 same=True**。
- 失败自动回滚：`xunity --install … --force --from <离线源> --tmp-cjk-font C:\Windows\Fonts\__gtbox_no_such_font__.ttf` → **exit 2**（TMP 字体不可用/安装未完全成功）→ `已自动回滚到安装前状态：…（备份：…100644-886…）`→ 受保护项 **54 文件哈希回到基线 same=True**。
- 原 `r127-unity\copies\bastion-run` 未改动（origCopyUnchanged=True、无 `_gtbox_backup`）。

## 3. 真机 B：干净状态（`t4b-tx-clean-result.json`；`install_clean/rollback_clean/install_clean_fail/health_after_rollback.out.txt`）
- 工作副本移除受保护项模拟干净游戏（基线 0 项）：`xunity --install --force --from <离线源> --tmp-cjk-font none` exit 0 → 新增 **53 文件**（winhttp.dll、doorstop_config.ini、.doorstop_version、BepInEx/config/AutoTranslatorConfig.ini、BepInEx/core/…）；`xunity --rollback` exit 0 → 受保护项 **0 项（same=True）**（全部新增删除，`_gtbox_backup` 保留备份）。
- 干净状态失败（无效 TMP 字体）exit 2 → 自动回滚 → 0 项 same=True；`xunity --health` 随后 exit 3（正确报缺基础组件）并列出最近备份。
- 工作副本运行后删除；无残留进程。

## 4. 踩坑与清理
- 首个审计脚本以 stdin 方式运行，`HERE=Path(__file__).parent` 落到会话 cwd，导致测试副本/临时目录建在 `E:\LinShi\AI\work`（违反用户“不在 E 根目录留产物”偏好）；已把结果文件移入 r273 审计目录并删除 `E:\LinShi\AI\work`；随后测试改用绝对路径在 r273 `work2` 下进行（结束后删除副本）。E 根现仅原有 `.gtbox-audit-tmp`、`DSH`、`tools`。
- `git`/H 门禁：Debug selftest **1784/1784**（`selftest-debug\logs\selftest-20261230-095557.log`，含 `[PASS] XUnity 安装事务：…backup=True dirUnderGame=True rb=True restored=True`）；H selftest **1783/1783**（`verify\h-selftest\logs\selftest-20261230-101249.log`）；CLI bridge PID 38324 / `echo:h-r129` / exit 0 / 2933ms；三游戏清单一致。
- 状态：H `1.88.82+5ff50f53…`；E dist 1.88.78–82 五版；G/E 同步 clean；未 push（非节点，下次 **Round135**）；远端 main `bb9d1ff7`（Round125 推送；本地/E 领先若干提交）。

## 5. 边界与下一步（Round130）
- 本轮仅验证命令级事务（备份/回滚/卸载/健康检查）；未做“安装→启动 Bastion→BepInEx/XUnity 加载→主菜单中文 OCR”端到端（T4-C 范围）；未对下载 zip 做哈希校验（`--from` 离线源路径未校验源哈希，T4-B 余项）；未验证 TMP fallback 成功部署/IL2CPP 路径；异常断电/强杀不会自动回滚（备份保留可用 `--rollback --backup <目录>` 手动恢复）；`_gtbox_backup` 备份保留在游戏文件夹内不自动清理。
- Round130：T4-C（端到端一键中文化链路：安装→导出→起 xunity-serve→启动→健康检查→主菜单 OCR；在 Bastion 工作副本上）或 T4-B 余项（下载哈希校验、安装后自动健康检查输出、失败注入测试）；Round135 推送准备（本地/E 领先多个提交）。
