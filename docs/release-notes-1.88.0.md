# GTBox 1.88.0 更新说明（Round137；本地构建，未 push/未 Release）

## G2.2 MV 原 exe CDP 路线实测结论（保持关闭，修正提示）
- 在已有播种狂魔 MV 审计副本上只读核验：`StorageManager.isLocalMode()=Utils.isNwjs()`→文件存档到`www/save`，不依赖浏览器配置目录（存档不是失败原因）。产品`--electronhosttest`实测旧版NW.js不开放`--remote-debugging-port`，等待`/json/list`约90s超时并自行清理本次进程；手动隔离端口亦无监听。MV LaunchAttach继续禁用，禁用原因改为真实原因（文件模式已核验，旧版NW未开放调试端口，待版本化loader/native后备）；Embed/OpenOnly/MZ路径不变。测试新建真实LOCALAPPDATA空Crashpad缓存已清理恢复；无存档/原件改动。
- `SelfTest.RunMode`更新断言；Debug selftest **1687/1687**；H release selftest见最终补记。报告`docs/evidence/g22-mv-cdp-negative-2026-12-27.md`。未push/未签名。

## 最终门禁/安装补记
- 版本号修正：1.88.00为publish.ps1禁止前导零的非法版本号，已改1.88.0（提交cd735ae6）；从干净HEAD cd735ae6重建publish+setup成功；H安装`1.88.0+cd735ae66c205c4fc68e5766187c8ba8e094fbde`；H release selftest **1686/1686 PASS**；Debug selftest **1687/1687**；H/镜像dist同步为1.88.0；未push/Release/签名。
