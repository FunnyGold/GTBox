# GTBox 1.85.9 更新说明

- 封面缓存有界淘汰（最多256项），翻译缓存写入增加跨进程命名互斥锁。
- ContinueLastHost/Audit/Server 的同步项目读取改为先 Flush 队列再后台 Load，避免读取旧盘或阻塞 UI。
- CLI 的 project --touch、clean --apply、xunity --import、extract、import 遇到保存冲突/失败返回退出码2并明确提示，不打印成功。
- 包含 1.85.8 Revision/租约/ABA 等全部此前改进。
