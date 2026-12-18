# GTBox 1.85.13 更新说明

- 修复中文/非ASCII路径自动更新静默失败：apply-update.vbs 改为 UTF-16 LE + BOM 写入（WSH 不再按 GBK 误解码），VBS 内脚本路径与 Unicode 环境变量赋值恢复正常；cmd 保持纯 ASCII。
- 包含1.85.12及全部此前边界清零改动。
