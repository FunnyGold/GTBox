# Godot 安全运行副本旁置文件修复证据（Byte - Desktop Pet 4.7.1 Mono）

- 被修复问题（task-87 new-godot-triage 实证）：旧版（H1.87.22）`godotoverlay --run-copy` 对 `F95Zon\未玩\Byte - Desktop Pet\0.7.0 LIVE\Byte.exe` 仅复制 Byte.exe+Byte.pck+meta；真启动弹 `.NET assemblies not found`（stderr GDExtension geqo.gdextension not found / .NET assemblies not found），WM_CLOSE 4s 仍存活；完整目录对照可正常到 DesktopPets 窗口。根因=未复制旁置 `geqo.windows.template_release.x86_64.dll` 与 `data_DesktopPets_windows_x86_64\` 等。
- 修复：`src\GTBox.Core\Engines\GodotRunCopy.cs` 在复制 exe+pck 后只读原游戏目录并复制旁置顶层非 pck/临时/覆盖层文件与子目录（保留符号链接跳过/.git跳过/存档随副本隔离）。
- 修复版复验（2026-12-21 17:08–17:13，Debug 1.87.22+未提交改动，隔离 GTBOX_DATA_DIR）：
  - `gtboxoverlay --game <Byte.exe> --run-copy` exit0，27.1s（隔离项目4622条已译4，Properties/launchSettings.json 4处；pck重打包1文件），副本目录含：`Byte.exe 109,462,736B`、`Byte.pck 555,538,032B`、`geqo.windows.template_release.x86_64.dll 1,044,688B`、`data_DesktopPets_windows_x86_64\`、`Mods\`、`Wallpapers\`、`Licenses\`、`gtbox-run-copy.json 13,887B`。
  - 真实启动副本 exe（独立APPDATA/LOCALAPPDATA/TEMP/USERPROFILE）：22s 后进程 MainWindowTitle=`EULA Menu`、Responding=True；stdout `Successfully Loaded Game Data / Successfully Loaded Spawnables`，无 `.NET assemblies not found`/`GDExtension not found` 错误框；CloseMainWindow 后 `alive_after_close=0` 自然退出。stderr 有非致命 ResourceCache 调用栈（不影响进入 EULA 菜单）。
  - 复验命令日志：`E:\Downloads\DeepSeek\gtbox-audit-20261218\round27-godot-byte-runcopy.log`；隔离数据 `round27-godot-byte-data\`；profile `round27-godot-byte-profile\`。
- 边界：只验证 Byte 的旧版失败→修复版进入EULA；GoingFlat i18n运行时不生效问题未在本修复内解决（见new-games-godot报告§4.1）；BDCC/PerfectPair等其余启动未验。
