# GTBox 1.85.19 更新说明

- CLI 安全显式覆盖：`--overwrite-external <revision>:<64位hash>` 一次性期望版本令牌；ProjectStore.LoadExactVersion 精确绑定当前磁盘修订/哈希，不匹配/损坏/错格式拒绝且不写盘；接入 extract/translate/import/clean/project/xunity 写命令，保存失败给出当前 r{rev}:{hash} 与重试提示；后续外部再变仍冲突。
- Busy 多所有者租约：AcquireBusy(owner) 令牌计数、同owner重入独立、旧式直接赋值深度计数不相互清零；更新检查/下载安装、21个 MainViewModel 方法及后台项目加载改用租约；最后持有者释放统一清 BusyText/进度。
- 新增租约测试与 --overwrite-external 正反向 selftest；Debug 构建0错、selftest 1023/1023；包含1.85.18更新页UI/统一租约Seq/异步宿主及全部此前改进。
