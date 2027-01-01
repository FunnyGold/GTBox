# Round389 证据：H 1.89.15 隔离 selftest（1813/1813）+ H 真机 UI rux 失败提示复核（通过）

- 日期：2027-01-02；轮次：Round389（goal round 388 自动轮）；H 已由 Round388 的 Setup 安装为 **1.89.15+1146ff12dd8cbcc3cf7c07b359024f9365c07b31**（app 74,708,162B / CLI 76,562,345B）。
- **H 隔离 selftest**：`GTBOX_DATA_DIR=r516-h-selftest-1.89.15-data` 运行 `H:\Game\Other\GTBox\GTBox.exe --selftest` → exitcode=0，日志 `r516-h-selftest-1.89.15.log`：3 项新增 T2 地图页传送校验 PASS；**1813 / 1813 全部通过**（H 基线 1810 +3；Debug 为 1811+3=1814）。
- **H 真机 UI rux 失败路径（r518，manifest 48）**：runner 指向 H 安装版（未用 Debug 代替 H 证据）；真实进入 rux map3 → 30 次 ENTER → 覆盖层“地图”标签 → 滚轮 6 次 → X/Y Edit 输入 10/5（UIA 值读回）→ 真实点击「传送到坐标」；点击后 1.5/3.0/4.5/6.0s UIA 时间线：**3.0s 捕获“RGSS 注入已执行，但未观察到玩家到达 (10,5)（当前 X 20, Y 9；可能在对话/事件中），请结束对话后再试”**，其余为空；旧成功 Toast 未出现；live-map 玩家 before/after 均 (20,9)；host PID 71996、game PID 73700（创建 2027-01-02 00:52:45）、会话 84aebacb8ec6cffb；`hostTestExit=0`、`wmClose=true`、elapsed 265.77s、无残留。
- 未完成：H 1.89.15 上的 sayoko 成功路径复核与 HeNTeRia 失败提示复核、8 按钮抽检；gtbox-update.json 更新/Release（真实上传需授权）；未 Release/签名；推送节点仍 Round395。
