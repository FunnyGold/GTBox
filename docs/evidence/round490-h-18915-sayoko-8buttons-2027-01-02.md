# Round392 证据：H 1.89.15 sayoko 8 按钮“修改”页真机抽检（r521 漏点一次 / r522 干净通过 8/8 + ALL_MATCH）

- 日期：2027-01-02；轮次：Round392（goal round 391 自动轮）；H 为 1.89.15+1146ff12dd8cbcc3cf7c07b359024f9365c07b31。
- 操作入口：GTBox 覆盖层“修改”页 8 按钮（UIA 查找+真实点击）→ RgssInjectionClient.Eval → 真实状态读回；注入桥 HMAC-SHA256（legacy -2013）。
- r521（fail1）：03/04/05 ok、10 ok；06-restore 点击未被系统命中（host 日志只有 7 条修改器动作，缺 06），导致 07–09 在旧 god/wall=true 状态上执行而断言不符、digest ALL_MATCH False；为审计点击漏点，非产品逻辑回归；`hostTestExit=0`、elapsed 176.4s、无残留。
- r522（干净，manifest 40）：8/8 按钮全部 ok（gold/god/wall/restore/noenc/speed2/speed4/restore）；`verify_digests.py` 独立重算 **ALL_MATCH True**；host PID 69010?/game PID 69088（创建见 summary）、`hostTestExit=0`、elapsed 175.5s、无残留；无 .cmd/无脚本。
- 结论：H 1.89.15 的 8 按钮修改器工作正常（8/8 + digest ALL_MATCH）。未完成：gtbox-update.json 更新/Release（上传需授权）；未 Release/签名；推送节点 Round395。
