# GTBox 1.85.10 更新说明

- 修复 gtbox-cli.exe 发布后缺少匹配版本 GTBox.Core 程序集导致无法启动：Core 项目显式固定 Version/FileVersion。
- 修复 ABA 防护边界：旧租约在恢复备份后若内容等于旧基线，必须先按修订/租约判冲突，不再走“无变化跳过”而被误记为当前版本。
- 包含 1.85.9：封面缓存有界、缓存 tmp 跨进程锁、ContinueLastHost/Audit/Server 同步 Load 旁路收口、CLI 关键保存命令冲突非零退出；以及 1.85.8 Revision/租约等全部此前改进。
