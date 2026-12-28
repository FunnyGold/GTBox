# GTBox 1.88.57 更新说明（Round87；本地构建，未 push/未 Release）

## G7/G3：RGSS 作弊脚本内置 fallback 诊断日志 + 真实 sayoko 运行时验证
- `RgssCheats.BuildRubyScript(CheatOptions, GameEntry?)`：
  - 生成的作弊 Ruby 脚本前内置 `Font.default_name` CJK/Emoji fallback。
  - 当传入 `GameEntry` 时，把 `RgssFontFix.DiagnosticLogPath(g)`（`data\log\logs\rgss-font-fix-<gameId>.log`）传给内嵌 fallback；真实运行时把实际 `Font.default_name` 追加写入该日志（日志写入失败被内层 `rescue Exception` 吞掉，不影响游戏）。
  - 因此**只安装 RGSS 作弊脚本、不单独安装字体修复**，也能获得字体 fallback 及诊断日志。
- 自测新增断言：作弊脚本内置 fallback 携带当前 `DiagnosticLogPath` 与 `font_default_name=` 写入逻辑（Debug **1765/1765 PASS**）。

## 真实 VX Ace `sayoko` 运行时验证（Debug 构建 CLI）
- 环境：`E:\Other\Game\F95Zon\玩一半\sayoko`；`GTBOX_DATA_DIR` / `APPDATA` / `LOCALAPPDATA` 全部隔离到审计目录 `gtbox-audit-20261224\r230-rgss-cheat-runtime`。
- 安装前：`Game.ini` SHA-256 `952EAADB7CC3BB787DD42C941F91A7AFE8E30D91419DFA7D04B95DCE7817FA3C`；`Data\Scripts.rvdata2` `4DD08CC02BAD4893F348D35729B5D2B90823CF5D73C2ADB60FDEF51C1798741C`；4086 文件；无 `Scripts.gtbox.rvdata2`。
- `cheat --game <sayoko> --apply --god`：exit 0；`Game.ini` 指向 `Scripts=Data\Scripts.gtbox.rvdata2`；`Scripts.gtbox.rvdata2` 255,895B；原 `Scripts.rvdata2` 哈希不变；`--check` 报“已安装 RGSS 作弊脚本（F8 面板）”。
- Python `Popen` 启动 `Game.exe`：PID 3124；窗口 `Sayoko ~ The Summer we Wished Upon the Stars ~`（550×445）；**未单独安装 `RgssFontFix`**。
- 运行时诊断日志 `rgss-font-fix-5a40c9f25950cfa0fbe0c312696b343d.log`（87B）：
  `font_default_name=VL Gothic,Microsoft YaHei,Noto Sans SC,SimHei,SimSun,Segoe UI Emoji`
  → 作弊脚本内置 fallback 在真实 RGSS 运行时执行，并把 CJK/Emoji fallback 追加到实际默认字体（原 `VL Gothic` 保留在前）。
- `PostMessageW(hwnd, WM_CLOSE)` 关闭后游戏 **exit 0**。
- `cheat --game <sayoko> --remove`：exit 0，输出 `Game.ini 已从备份还原`。
- 卸载后：`Game.ini` / 原 `Scripts.rvdata2` 哈希与安装前一致；`Scripts.gtbox.rvdata2` 已删除；4086 文件；文件列表（路径|大小）一致；`GTBOX_DATA_DIR\cheats` 下无 `<gameId>` 标记残留；隔离 APPDATA 0 文件；无 sayoko/GTBox 进程。`sayoko` 恢复原状（仅 `Game.ini` mtime 变化）。

## 边界与未验证
- 尚未做**字体像素/OCR 缺字对比**：日志证明 `Font.default_name` 值已追加 fallback，但未证明某个原本显示 ▯ 的文本被实际修复。
- 未验证**F8 面板交互**（未在游戏内触发面板）；只验证了启动、字体 fallback 日志、正常退出与卸载还原。
- 作弊脚本内置 fallback 只设置 `Font.default_name`；不打包字体，依赖系统字体；旧版已安装的 RGSS 作弊脚本需卸载后重装才有内嵌 fallback。
- 加密包 RGSS 作弊仍仅合成 v3 自测；真实加密包游戏未测试。
- RVData2 脚本本身为压缩格式，安装输出原始字节不含明文字符串；是否内置 fallback 由自测解压验证和真实运行时日志双证。
- 从干净 HEAD e2dd6185 重建 publish+setup 成功；H 安装 `1.88.57+e2dd6185af76d7f0d77b31cf3e77b04ffdddc611`；H release selftest **1764/1764 PASS**（`r230-rgss-cheat-runtime\\h-selftest\\logs\\selftest-20261229-001335.log`）。
- 安装版 H CLI 真实 `sayoko` 复验通过：作弊脚本 255,897B；启动 PID 41084、窗口 550×445；日志 87B 同一 fallback 列表；WM_CLOSE exit0；卸载后 `iniSame=True scriptsSame=True outExists=False files=4086 fileListSame=True`、APPDATA 0 文件。
- 本地镜像/dist 同步 1.88.57；GitHub 保持 `6a68b715`（新提交未 push）；未 Release/签名。
