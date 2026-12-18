# GTBox 1.85.14 更新说明

- 修复安装器非零退出时失败标记写入：`echo FAIL %RC%>"%RESULT%"` 在 RC=5 时被 cmd 解析为句柄重定向导致 update-result.txt 0 字节；改为 `echo FAIL %RC% >"%RESULT%"`，重启后能立即读到 FAIL 5 并提示失败，不再被当成仍在升级窗口而静默/重复提示更新。
- 包含1.85.13的VBS UTF-16LE+BOM中文路径修复及全部此前改进。
