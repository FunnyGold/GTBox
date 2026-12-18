# GTBox 1.85.15 更新说明

- 边界清零B阶段第二批：FlushAsync空闲后不再被历史失败永久污染（只报告当次/在途失败）；备份轮转与恢复按时间戳+数值序号确定性排序（修复同毫秒-10/-2字典序误删）；TranslationService周期/最终保存失败抛ProjectSaveFailedException，CLI translate捕获返回退出码2，ExternalCommand虚拟项目不落盘。
- 包含1.85.14的端到端更新修复及全部此前改进。
