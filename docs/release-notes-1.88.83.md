# GTBox 1.88.83 发布说明（Round131，本地，未推送/未 Release/未签名）

日期：2026-12-30
性质：**注入主线（T4-C 产品化）**：新增单命令 **`xunity --prepare --game <游戏目录> [--from <BepInEx目录>] [--port 8731] [--tmp-cjk-font auto|none|<路径>]`**——一键准备：**①事务化安装/配置**（复用 `--install` 的备份/失败自动回滚、`--force/--from/--port/--font/--tmp-font/--tmp-cjk-font/--no-backup/--il2cpp-auto` 等选项均可透传）→ **②导出项目译文**到游戏 `BepInEx\Translation\<语言>\Text`（`--export auto`）→ **③健康检查摘要**（Doorstop 代理/目标、BepInEx.dll 版本、XUnity 插件、TMP fallback、最近备份、体检结果）；仅支持 Unity 引擎（非 Unity 明确拒绝且不写盘）；不启动游戏/不启长驻后端。
产品提交：`0582b2e6897951e84b0d93b60bccea7bf92fb23d`（1.88.83）；H 安装 `1.88.83+0582b2e6897951e84b0d93b60bccea7bf92fb23d`。
上次 GitHub 推送：Round125（`bb9d1ff7`）；下次推送节点：工作轮 Round135。

## 变更（1.88.83）

- `XUnityInstallCommand.RunPrepare(args)`：`ResolveGameRoot` → `EngineDetector.Detect` 非 unity → 打印 `“一键准备”仅支持 Unity 游戏（识别为 <EngineName>/<EngineId>）；其它引擎请用对应方式。` 并 return 1（不写盘）；否则：
  - `① 安装/配置（事务化，失败自动回滚）`：调用 `Run(args)`（与 `xunity --install` 相同流程：备份到游戏文件夹内 `_gtbox_backup\xunity-<时间戳>`，成功继续/失败自动回滚并中止，return 非0）；
  - `② 导出译文到游戏 BepInEx\Translation`：以 `--game <root> --export auto` 调 `XUnityCommand.Run`（项目不存在/0 译文时打印提示并继续到体检，不视为崩溃）；
  - `③ 健康检查`：调 `RunHealth(args)` 输出构建类型、Doorstop 代理、doorstop_config enabled/target 与目标存在、BepInEx.dll 版本、XUnity 插件、TMP fallback、最近备份；返回体检退出码（0 基础组件齐全/3 缺组件）。
- `XUnityCommand.cs`：分发 `--prepare`（在参数检查/项目加载前）+ 帮助文本新增 `xunity --prepare` 说明。
- 版本号 bump 到 1.88.83（六文件）；Debug selftest **1784/1784**、H selftest **1783/1783**（计数不变）。

## 真机验收（`r275-t4c-unity-prepare`；H 1.88.83 CLI；隔离 GTBOX_DATA_DIR/APPDATA/TEMP/USERPROFILE；Bastion 工作副本=复制 `r127-unity\copies\bastion-run`；离线源 `gtbox-compat-20261221\other\offline\xunity-bepinex5`）

- `gtbox-cli.exe xunity --prepare --game work\game --force --from <离线源> --port 18791 --tmp-cjk-font none` → **exit 0**；输出（`prepare.out.txt`）：
  - `== ① 安装/配置（事务化，失败自动回滚） ==`：`备份：已把将变更项…备份到游戏文件夹内：…\work\game\_gtbox_backup\xunity-20261230-103714-246`；`BepInEx：从本地复制 4 项`；`XUnity：已按 --force 重新安装/复制`；字体 Microsoft YaHei；TMP 已关闭；配置已更新；
  - `== ② 导出译文到游戏 BepInEx\Translation ==`：`已导出 16 条译文 → …\BepInEx\Translation\zh\Text\GTBox.txt`（782B，sha `17ed5785…`；导出前 782B sha `b46013f8…`）；
  - `== ③ 健康检查 ==`：Mono；winhttp.dll（存在）；doorstop_config enabled=True target=BepInEx\core\BepInEx.Preloader.dll 目标存在=True；BepInEx.dll 5.4.23.2；XUnity 3 插件；TMP 未部署；最近备份 `…103714-246`；`体检结果：基础组件齐全`；`一键准备完成：组件齐全、译文已导出。接下来用 GTBox 运行该游戏（或手动启动 + xunity-serve 后端）。`
- 结果核对（`prepare-result.json`）：prepare exit 0；backups=`[xunity-20261230-103714-246]`；`BepInEx.dll`/`winhttp.dll` 存在；译文 782B 已更新。
- **非 Unity 拒绝（只读）**：`xunity --prepare --game "E:\Other\Game\F95Zon\完结\Going Flat"`（Godot）→ **exit 1**：`“一键准备”仅支持 Unity 游戏（识别为 Godot/godot）；其它引擎请用对应方式。`；`bepCreated=false`、`backupCreated=false`（未写盘；`prepare-nonunity.out.txt`）。
- 工作副本运行后删除；原 `bastion-run` 副本未动；无残留进程。

## 门禁与状态
- Debug selftest **1784/1784**（`r275-t4c-unity-prepare\selftest-debug\logs\selftest-20261230-103041.log`）；H selftest **1783/1783**（`verify\h-selftest\logs\selftest-20261230-104015.log`）；CLI bridge PID 42684 / `echo:h-r131` / exit 0 / 314ms。
- 三游戏清单一致：sayoko 4086/450,027,368B、rux 1965/518,701,725B、hent 292/274,799,599B。
- H 安装 `1.88.83+0582b2e6897951e84b0d93b60bccea7bf92fb23d`；E dist 保留 **1.88.79–1.88.83** 五版（移除 1.88.78）；G/E 同步 clean；未 push（远端 main `bb9d1ff7…`，下次 Round135）。

## 边界
- `--prepare` 覆盖“安装/配置+导出+健康检查”一键准备，**不启动游戏/不启动 xunity-serve 后端**（运行/后端仍走 GTBox 运行或手动/脚本编排；Round130 端到端已由脚本验证 install→export→serve→launch→OCR，本轮 `--prepare` 与 Round130 的分步 install+export+health 等效，只是打包为单命令）；`--prepare` 未接入 GUI 按钮。
- 下载 zip 哈希校验未做（`--from` 离线源不校验源文件哈希）；TMP fallback 默认未部署；IL2CPP 未验证；非 Unity 拒绝仅以 Godot 样本验证。
- 未 Release/未签名/未推送（Round135 节点）。
