# Round391 证据：H 1.89.15 真机 UI HeNTeRia 地图页传送复核（r520，旧成功 Toast 消失、玩家仍 (10,13)）

- 日期：2027-01-02；轮次：Round391（goal round 390 自动轮）；H 为 1.89.15+1146ff12dd8cbcc3cf7c07b359024f9365c07b31。
- 操作入口：GTBox 覆盖层“地图”标签→滚轮 1 次→X/Y Edit 输入 12/12（UIA 值读回 12/12）→真实点击「传送到坐标」；runner 指 H 安装版；注入桥 RgssInjectionClient.Eval（legacy -2013）。
- 结果：toastHits/hit 仅“传送到坐标”按钮与 footer，**旧成功 Toast“已通过 RGSS 注入传送”未出现**；live-map/overlay 玩家 before/after 均 **(10,13,d2)**（map221 Skip Intro，25×25，可通行 0/625，EV001 自动事件）；movedTo_12_12=false；game PID 77600、hostTestExit=0、wmClose=true、elapsed 185.69s、无残留；无 .cmd、无脚本。
- 说明：本轮脚本在点击后 1.0s 与 4.0s 抓 UIA，未捕获新失败提示文案（轮询需约2.5s+，中途 toast 已过显示窗口）；但 H rux r518 已用时间线在同一 H 1.89.15 构建上捕获到新失败提示“RGSS 注入已执行，但未观察到玩家到达 (10,5)（当前 X 20, Y 9；可能在对话/事件中），请结束对话后再试”，宿主代码路径相同。
- 审计 r520 manifest 40；清理 r434-hent-18915-h 隔离目录/hent 缓存；真实 APPDATA 未写。
- 未完成：H 1.89.15 的 8 按钮修改器抽检、gtbox-update.json 更新/Release（上传需授权）；未 Release/签名；推送节点 Round395。
