# GTBox 1.84.89 更新说明



- RGSS VX Ace 默认启用运行时注入：F8 修改器面板与实时地图直接注入游戏内存，不写 Scripts.gtbox.rvdata2 / 不改 Game.ini（已装补丁或 GTBOX_RGSS_INJECT=0 时跳过）。

- RGSS 实时地图与条件摘要：MapProbe 读取事件页出现条件并在覆盖层事件列表显示；覆盖能力/作弊文案改为运行时注入优先、补丁脚本仅备选。

- RGSS 注入面板修复：开关标签刷新、方向键去抖、末尾“关闭”文字裁切。

- 新增 P2-5 原生内存工具箱「原生内存」页：内置 GTBoxAgent32.dll、只读定位、受控写入并自动 Undo、Ping/注入卸载、写入前确认框；`gtbox-cli native-memory` 产品命令。

- 已知问题：GTBox 原生宿主嵌入 sayoko 偶发黑屏（禁用注入同样可复现，根因未定位）；sayoko 无战斗，战斗向修改器仅验证面板状态。