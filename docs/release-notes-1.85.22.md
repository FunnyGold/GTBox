# GTBox 1.85.22 更新说明

- 更新清单源安全：默认只允许 HTTPS/回环HTTP；HTTP 自定义源手动检查前明确不安全警告确认，自动检查跳过并提示，安装包下载始终只允许HTTPS/回环；关闭自动重定向并逐跳校验防降级。
- RuntimeHostView 旧启停竞态：generation/CTS/AttemptState 隔离，过期初始化不提交字段/不污染新会话（无生产入口，静态加固）。
- 更新/恢复脚本等待改为 PID + 同目录 ExecutablePath 过滤，不再被其他目录 GTBox 实例阻塞；更新等待超时写 FAIL_TIMEOUT 标记；PowerShell/CIM 降级仅等当前PID。
- Busy 租约/Progress 保护新增41项自测；更新平台限制与引擎样本覆盖文档；包含1.85.21及全部此前改进。
