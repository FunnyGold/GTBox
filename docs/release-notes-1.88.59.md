# GTBox 1.88.59 更新说明（Round89；本地构建，未 push/未 Release）

## G3.3：RGSS 作弊桥硬化（重复安装幂等 / 缺标记拒绝 / 字节级 Game.ini）
- `RgssCheats.Install`：
  - 已安装且标记匹配 → 幂等返回 `(true, "RGSS 作弊脚本已安装（未重复写入；如需更改选项请先卸载后重装）。")`，**不再**把 `Scripts.gtbox.*` 当原始脚本再追加一个 `GTBoxCheats` 段。
  - `Game.ini` 已指向 `Scripts.gtbox.*` 但标记缺失/不匹配 → 拒绝并提示“请先卸载后再重新安装”。
  - 松散脚本与加密包共用该保护；原有“重复安装后卸载仍能还原”加密包回归继续通过。
- `RgssCheats.HasResidual(GameEntry)`：检测输出脚本残留或 `Game.ini` 仍指向 GTBox 扩展脚本；`CheatCommand` 的 `cheat --check` 在未安装但存在残留时显示“检测到 GTBox 作弊脚本残留/标记缺失（请执行 --remove 恢复）”。
- 字节级 `Game.ini`：
  - 新增共享 `RgssIni`（从 `RgssFontFix` 抽出 `Scripts=` 行 ASCII 字节级读写），`RgssFontFix` 改用它。
  - `RgssCheats.Install`（松散/加密包）与 `Uninstall` 的“缺标记兜底改回标准脚本”均改为字节级只替换 `Scripts=` 值，保留 BOM、缩进、其它行、编码字节与 CRLF/LF 换行风格。
  - 兜底卸载不再用 `Encoding.UTF8` 重写整份 `Game.ini`，因此数据目录/标记丢失时也能逐字节还原原 `Game.ini`（真实 `sayoko` 为无 BOM/CRLF）。
- 自测：
  - 新增“RGSS 作弊：重复安装幂等（不追加第二个GTBoxCheats段/不改写脚本）”。
  - 新增“RGSS 作弊：标记缺失时拒绝重复安装（不追加脚本）且卸载逐字节恢复Game.ini”（覆盖 `HasResidual` 由真变假、卸载后字节相等）。
  - Debug **1768/1768 PASS**（原 1766 + 2）。

## 真实 `sayoko` 真机验证与最终门禁
- 从干净 HEAD 5563faec 重建 publish+setup 成功；H 安装 `1.88.59+5563faec5c7597cdb93a3493a93fef96ea5e91af`；H release selftest **1767/1767 PASS**（Debug **1768/1768**）。
- 安装版 H CLI 真实 `sayoko` 验收：
  - 首次安装 `Scripts.gtbox.rvdata2` 256,046B / 183 段 / `Game.ini` `DDBE7E5D…`；第二次安装幂等（消息“未重复写入”，脚本哈希、`Game.ini`、183 段均不变）。
  - 启动窗口正常（PID 40212），字体日志读到 `font_default_name=VL Gothic,Microsoft YaHei,Noto Sans SC,SimHei,SimSun,Segoe UI Emoji`，WM_CLOSE exit0。
  - 删除隔离标记后：`--check` 提示“残留/标记缺失（请执行 --remove 恢复）”；再次 `--apply` 被拒（exit1，标记缺失/不匹配），脚本/`Game.ini`/183 段不变。
  - `--remove` 无标记兜底：exit0 `Game.ini 已改回标准脚本`；`Game.ini` 回到原 SHA-256 `952EAADB…` 逐字节一致；原 `Scripts.rvdata2` 不变、输出删除、4086 文件、41 存档哈希一致。
  - 再走正常安装→卸载：`Game.ini 已从备份还原`，最终状态/文件/存档哈希仍一致；存档 mtime 保持 2026-12-21 12:44:38；隔离 APPDATA 0 文件。
- 本地镜像/dist 同步 1.88.59；GitHub 保持 `6a68b715`（新提交未 push）；未 Release/签名。

## 边界
- “缺标记”恢复仅改 `Scripts=` 回标准脚本并删除 GTBox 输出；若用户原本使用自定义 `Scripts=` 路径，兜底会回到标准 `Data\Scripts.<ext>`（与旧行为一致，不再保留原自定义路径）。
- 已安装状态下更改作弊选项仍需先卸载再安装（幂等返回不会重写选项）；加密包真实游戏未验证；仅单机离线自有游戏；`sayoko` 测试后恢复原状。
- 1.88.59 H 安装/selftest/真机复验/镜像同步待补记。
