# GTBox 1.85.20 更新说明

- 自动更新并发收口：跨进程 update.lock 独占文件锁，两个 GTBox 同时更新只有一个能进入下载/安装，另一个提示稍候；锁进程退出自动释放；更新窗口内自动检查跳过、手动检查/立即更新提示等待。
- 每次更新独立 attempts/<guid> 目录保存 Setup/cmd/vbs/result；pending.json 增加 AttemptDir/ResultPath 并兼容旧格式/旧固定路径；成功/失败报告后清理对应 attempt，取消/失败只清理本次自己的目录。
- 新增锁/升级窗口/新旧pending/清理边界34项自测；Debug 0错、selftest 1057/1057；包含1.85.19 Busy租约/覆盖令牌及全部此前改进。
