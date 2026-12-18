GTBox 1.84.79

本版把累计 token 预算升级为硬上限，并补回归测试基础设施。

变更
1. P1-6 累计 token 预算硬上限
   - Settings.UsageBudgetTokens 从“完成后提醒”升级为硬上限（0=不限）。
   - 翻译前预检：累计 token 已达/超过预算时阻止继续翻译，并提示到设置页提高预算或清零累计。
   - 单次/批量/队列翻译运行中：进度回调发现 累计+本轮 token ≥ 预算时取消，明确提示“已达 token 预算上限”；已完成部分保留。
   - 新 Shell 设置页文案改为“累计 token 预算上限（0=不限）”，补 Tooltip。
   - 说明：在途请求可能先完成才在下一检查点停止；仍为全局 token 累计，未按 provider/游戏分桶。
2. 回归脚本隔离 selftest 数据
   - tools/regression.ps1 的 selftest 改用独立空 GTBOX_DATA_DIR，避免 Debug 数据积累真实游戏项目后长时间不结束；结束后自动清理。
3. 测试基础设施
   - 新增测试用环境变量 GTBOX_HOSTTEST_WAIT_MS（NativeHostWindow 默认 9000ms 不变）与 GTBOX_HOSTTEST_POST_EVAL_MS（RuntimeHostWindow 默认不等待）。
   - 自测中已删除的旧 MainWindow.xaml 路径引用清理；旧 MainWindow/ElectronToolbarWindow/HostOverlayWindow 已删除；旧 Theme/Custom 主题仍被宿主/对话框使用故保留。

验证
- 隔离数据 --selftest：965 / 965 全部通过（含新增预算硬上限断言）。
- tools/regression.ps1：selftest + command palette 自动化 + 5 页 UI 1100×720 BIND=0 全 PASS。
- newfrontend-regression.ps1：5 页 BIND=0 PASS。
- 未在安装数据目录运行 selftest。
