# GTBox 1.87.96 更新说明（Round133；本地构建，未 push/未 Release）

## G1 合成桥纯托管地基（内部/未接产品注入）
- 新增`src/GTBox.Core/Injection/BridgeProtocol.cs`、`ProcessIdentity.cs`、`SelfTest.G1Bridge.cs`：ABI v1/HMAC-SHA256首帧认证/32字节token/30秒窗口/有界重放缓存/操作白名单ping-capabilities-shutdown/严格JSON/GTB1帧编解码；只读所有权身份`(PID, CreationFileTimeUtc, ImagePath, SessionId)`；新增25条纯断言（不联网、不注入、不杀进程）。**尚未实现网络/命名管道服务器、DLL注入、真实引擎桥或产品接线，G1未完成**；详见`docs/evidence/g1-bridge-prototype-2026-12-27.md`。
## H1.87.95 TMP CJK fallback实际安装版闭环验证（文档/证据补充）
- H1.87.95安装版`xunity --install --port 18791 --tmp-cjk-font auto`部署成功→Bastion真实加载Noto TMP fallback：missingChars=0/fallbackCharacters=9，Player.log Chelsea缺字0；主菜单OCR读到`显示模式：`/`全屏窗口`+新游戏/高分榜/画廊/制作人员/退出，xunity-serve命中3条。测试后LocalLow/注册表/INI/副本基线全部恢复校验一致；见`docs/evidence/g7-tmp-product-verify-2026-12-27.md`。未改原件；未push/未签名。

## 最终门禁/安装补记
- 从干净HEAD 9874bb1b重建publish+setup成功；H安装`1.87.96+9874bb1be7aec1cb0e39b6797cdce804344dc52d`；H release selftest **1665/1665 PASS**；Debug selftest **1666/1666 PASS**；H/镜像dist同步为1.87.96；未push/Release/签名。
