# GTBox 1.85.23 更新说明

- 孤儿 attempts 安全清理：启动/新更新前清理超过24小时且未被pending引用的旧attempt；保护最近/当前/keepDir、跳过ReparsePoint、只删attempts根直接旧目录，失败仅日志。
- 锁目录不可写不再静默降级：明确提示检查 %LOCALAPPDATA%\GTBox 写权限后重试，本次未开始下载；手动入口提前提示，自动检查不弹窗但下载仍阻断。
- 更新与关于页新增 KNOWN LIMITS 已知边界静态提示（MV同步Storage/MZ global-config/样本覆盖）。
- 新增孤儿GC/锁降级临时宿主18逻辑+6静态验证 PASS；Debug 0错、selftest 1133/1133；包含1.85.22及全部此前改进。
