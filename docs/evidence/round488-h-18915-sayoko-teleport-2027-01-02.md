# Round390 证据：H 1.89.15 真机 UI sayoko 成功路径保持（r519，通过）

- 日期：2027-01-02；轮次：Round390（goal round 389 自动轮）；H 为 1.89.15+1146ff12dd8cbcc3cf7c07b359024f9365c07b31。
- 操作入口：GTBox 覆盖层“地图”标签 → 滚轮 4 次 → X/Y Edit 输入 8/7 → 真实点击「传送到坐标」；注入桥 RgssInjectionClient.Eval（远程线程 HMAC-SHA256，legacy -2013）；runner 指 H 安装版。
- 真实读回：Toast/UIA“已通过 RGSS 注入传送”（成功文案不变）；live-map 玩家 (1,0,d2)→(8,7,d2)、movedTo_8_7=true；overlay UIA“地图：D 标题（#96）/ 尺寸 17×13 · 可通行 136/221 / 玩家：X 8, Y 7 · 朝向 下 / 事件 8 个可触发 8 个”；host PID 73336?/game PID 72380（以 runner-evidence 为准，game 创建见 summary）、`hostTestExit=0`、`wmClose=true`、elapsed 176.28s、无残留；无 .cmd、无脚本。
- 审计 `r519-t2-rgss-sayoko-map-teleport-18915-h` manifest 40；清理 r434-sayoko-18915-h 隔离目录与 sayoko 缓存。
- 未完成：H 1.89.15 的 HeNTeRia 失败提示复核、8 按钮修改器抽检、gtbox-update.json/Release（上传需授权）；未 Release/签名；推送节点 Round395。
