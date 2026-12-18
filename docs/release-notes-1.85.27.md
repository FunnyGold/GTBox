# GTBox 1.85.27 更新说明

- 恢复结果一次性显示：新增 restore-pending.flag，仅本次恢复/升级结果在首次启动展示一次，之后不再重复显示旧成功/失败；不删除 restore-result.txt 供证据读取；恢复脚本所有结果出口刷新 marker。
- 修复 RestoreBackup 在备份Revision=long.MaxValue溢出前误新增/轮转备份的问题；溢出前完成校验，不改变当前文件/备份。
- 随机化保存协议测试293 PASS/0 FAIL/FINDINGS=0；selftest 1180/1180；包含1.85.26及全部此前改进。
