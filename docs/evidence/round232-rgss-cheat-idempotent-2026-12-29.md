# Round89 证据：RGSS 作弊桥硬化（重复安装幂等 / 缺标记拒绝 / 字节级 Game.ini）

日期：2026-12-29（Asia/Shanghai）
版本：1.88.59（本地构建，未 push/未 Release/未签名）
审计根：`H:\File\DeepSeek\gtbox-audit-20261224\r232-rgss-cheat-idempotent`

## 1. 问题
- `RgssCheats.Install` 原先只检查 `RgssFontFix.IsInstalled`，未检查自身是否已安装：
  - 同一数据目录重复 `Install`：`ReadScriptsValue(Game.ini)` 得到 `Scripts.gtbox.rvdata2`，会把它当“原始脚本”，再 `InsertBeforeMain` 追加第二个 `GTBoxCheats` 段（重复 alias/面板类定义）。
  - 数据目录更换/标记丢失：`IsInstalled` 为 false，但 `Game.ini` 仍指向 GTBox 脚本，重复安装同样会追加第二个段。
- `RgssCheats.Install`/缺标记兜底 `Uninstall` 原先用字符串重写整份 `Game.ini`（`Encoding.UTF8.GetBytes/WriteText` + `\r\n` 重组），对无 BOM/非 CRLF 的真实 `Game.ini` 可能引入 BOM 或换行变化，缺标记卸载后无法逐字节还原。

## 2. 代码改动（1.88.59）
- 新增 `src/GTBox.Core/Engines/RgssIni.cs`（internal static）：从 `RgssFontFix` 抽出 `AsciiEquals`/`HasUtf8Bom`/`ReadScriptsValue(byte[])`/`SetScriptsValue(byte[], string)`，只认行首空白后的 ASCII `Scripts=`，字节级只替换值，保留 BOM/其它行/换行风格；缺失时在 BOM 后插入一行。
- `src/GTBox.Core/Engines/RgssFontFix.cs`：改用 `RgssIni.*`，移除本地副本；行为不变（原有 6 条 RGSS 字体修复断言继续通过）。
- `src/GTBox.Core/Engines/RgssCheats.cs`：
  - `IsInstalled` 用 `RgssIni.ReadScriptsValue` 检查当前 `Game.ini`。
  - 新增 `HasResidual(g)`：输出脚本存在或 `Game.ini` 指向 `Scripts.gtbox.*`。
  - `Install` 顶部：`IsInstalled` → 幂等成功；`currentScripts.EndsWith(ScriptsOutName)` 但未安装 → 拒绝并提示标记缺失。
  - 松散安装写入 `RgssIni.SetScriptsValue(iniBytes, "Data\\" + ScriptsOutName)`；`InstallArchive` 接收 `byte[] iniBytes` 并同样字节级写入。
  - `Uninstall` 缺标记兜底：若 `RgssIni.ReadScriptsValue(iniBytes)` 指向 GTBox 输出，则 `RgssIni.SetScriptsValue(iniBytes, "Data\\" + ScriptsFileName)` 写回；不再 `Encoding.UTF8` 整份重写。
- `src/GTBox.Core/CommandLine/CheatCommand.cs`：`cheat --check` 区分已安装/残留（`HasResidual`）/未安装。
- `src/GTBox.App/SelfTest.RgssCheat.cs`：
  - 记录原始 `iniOrig = File.ReadAllBytes(iniPath)`。
  - 新增“重复安装幂等（不追加第二个GTBoxCheats段/不改写脚本）”：两次 Install 后 `GTBoxCheats` 段数均 1、脚本总段数相同、输出字节相同、第二次消息含“未重复写入”。
  - 新增“标记缺失时拒绝重复安装（不追加脚本）且卸载逐字节恢复Game.ini”：删除 `AppPaths.DataDir\cheats\<id>` 后 Install 返回 false + 消息含“标记缺失”、输出字节不变、`HasResidual` 为真；`Uninstall` 后 `HasResidual` 假、`Game.ini` 与 `iniOrig` 逐字节相等、输出删除。

## 3. Debug 构建与 selftest
- `dotnet build src\GTBox.Cli\GTBox.Cli.csproj -c Debug` exit 0；`dotnet build src\GTBox.App\GTBox.App.csproj -c Debug` exit 0。
- Debug selftest：**1768/1768 PASS**（exit 0），日志 `r232-rgss-cheat-idempotent\selftest-debug\logs\selftest-20261229-013708.log`。
- 关键通过断言：
  - `RGSS 作弊：重复安装幂等（不追加第二个GTBoxCheats段/不改写脚本）`
  - `RGSS 作弊：标记缺失时拒绝重复安装（不追加脚本）且卸载逐字节恢复Game.ini`
  - `RGSS 作弊：重复安装后卸载仍能还原`（加密包）
  - 全部 RGSS 字体修复断言继续通过。

## 4. 真实 `sayoko` 真机验证与 H 门禁
- 从干净 HEAD 5563faec 重建 publish+setup 成功；H 安装 `1.88.59+5563faec5c7597cdb93a3493a93fef96ea5e91af`（GTBox/CLI 一致）；H release selftest **1767/1767 PASS**（`r232-rgss-cheat-idempotent\\h-selftest\\logs\\selftest-20261229-014548.log`，含 2 条新硬化断言）。
- 安装版 H CLI 真实 `sayoko` 验收（脚本 `r232-rgss-cheat-idempotent\\idempotent_sayoko.py`；隔离 `sayoko-data`/`sayoko-appdata`/`sayoko-localappdata`）：
  - 初始：`Game.ini` `952EAADB…`、`Scripts.rvdata2` `4DD08CC0…`、4086 文件、41 个存档哈希、最新存档 mtime `2026-12-21 12:44:38`、`Scripts.gtbox.rvdata2` 不存在。
  - 首次 `cheat --apply --god`：exit0；`Scripts.gtbox.rvdata2` **256,046B**、SHA-256 `3697953D…`；`scripts --list` 报 **183 段**；`Game.ini` SHA-256 `DDBE7E5D…`。
  - 第二次 `cheat --apply --god`：exit0，输出 `RGSS 作弊脚本已安装（未重复写入；如需更改选项请先卸载后重装）。`；输出脚本 SHA-256 不变、`Game.ini` 不变、仍 **183 段**（未追加第二个 `GTBoxCheats`）。
  - 启动验证：Popen PID 40212，窗口 `Sayoko ~ The Summer we Wished Upon the Stars ~`；日志 `font_default_name=VL Gothic,Microsoft YaHei,Noto Sans SC,SimHei,SimSun,Segoe UI Emoji`；`PostMessageW WM_CLOSE` → exit0。
  - 删除隔离 `sayoko-data\\cheats\\5a40c9f25950cfa0fbe0c312696b343d`（模拟数据目录/标记丢失）：`cheat --check` 输出 `当前：检测到 GTBox 作弊脚本残留/标记缺失（请执行 --remove 恢复）`。
  - 再次 `cheat --apply --god`：exit1，输出 `Game.ini 已指向 Scripts.gtbox.rvdata2 但安装标记缺失/不匹配；请先卸载后再重新安装。`；输出脚本 SHA-256/`Game.ini` 不变、仍 **183 段**。
  - `cheat --remove`（无标记）：exit0，输出 `Game.ini 已改回标准脚本`；之后 `iniSame=True scriptsSame=True outExists=False files=4086 fileListSame=True savesSame=True`，`Game.ini` 回到 `952EAADB…` **逐字节一致**（字节级兜底未引入 BOM/换行变化）；`cheat --check` 报 `当前：未安装`。
  - 再走一轮正常 `--apply` → `--remove`：exit0，`Game.ini 已从备份还原`；最终 `iniSame=True scriptsSame=True outExists=False files=4086 fileListSame=True savesSame=True`。
  - 全程最新存档 mtime 保持 `2026-12-21 12:44:38`（before/after same），隔离 APPDATA 0 文件。
- 本地镜像/dist 同步 1.88.59；GitHub 保持 `6a68b715`（新提交未 push）；未 Release/签名。
