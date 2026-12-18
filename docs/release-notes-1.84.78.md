GTBox 1.84.78

本版修复新覆盖层全局热键注册。

修复
1. Alt+G 等覆盖层全局热键不生效
   - ConstructivistHostOverlayWindow.RegisterOverlayHotkey 中 MOD_NOREPEAT 常量误写为 0x400，正确值为 0x4000。
   - 非法修饰符导致 RegisterHotKey 失败、热键根本没有注册。已改为 0x4000 并补注释。
   - 真实鼠标/键盘在 --new-overlay-runtime-preview 上复测：点击按钮打开面板 → Alt+G 收起 → 拖动吸附 → 移动后再次点击可打开；按钮位置跨进程保存/恢复同步验证。

验证
- Debug 构建 0 错误；tools/newfrontend-regression.ps1 5 页全部 PASS、BIND=0。
- 真实 Win32 鼠标/键盘事件证据 docs\evidence\p0-overlay-pointer-hotkeyfix-1.84.77.txt。
- 未在安装数据目录运行 selftest。
