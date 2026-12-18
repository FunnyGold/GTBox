GTBox 1.84.80

本版补充新覆盖层地图事件交互。

变更
1. P1-3 地图事件点击联动
   - 新覆盖层地图页的事件标记现在可点击（手形光标）。
   - 点击事件标记：选中高亮（Signal 红）、自动填充 X/Y 坐标框、Toast 显示事件 id/名称/坐标/触发方式/是否可触发。
   - 事件列表顶部插入“已选”详情行；地图切换 MapId 时自动清除选中。
   - 重绘通过 Dispatcher Background 延后一拍，避免点击分发中清空 Canvas。

验证
- tools/newfrontend-regression.ps1：5 页全部 PASS、BIND=0。
- tools/regression.ps1（隔离 selftest 数据）：selftest + palette 自动化 + UI 回归 5 页 1100×720 BIND=0 全 PASS（exit 0）。
- 说明：尚未在真实可操作地图上做事件点击真机截图；MV 命名输入/RGSS live-map 前置仍未打通。
