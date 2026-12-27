# GTBox 1.88.6 更新说明（Round152；本地构建，未 push/未 Release）

## G7：Ren'Py overlay 增加可选 emoji/符号备用字体
- `RenpyTranslationOverlay`可选复制本机Windows `seguiemj.ttf`→`game/gtbox_emoji_font.ttf`、`seguisym.ttf`→`game/gtbox_symbol_font.ttf`（不打包字体，失败不影响原CJK/ExtB）；FontGroup在CJK/ExtB块后新增独立fail-open `0x1F000–0x1FAFF`(emoji)与`0x2600–0x27BF`(symbol)区段；trace注释；Remove清理两文件。
- 新增3断言（复制/PlanForProject块/Remove）；最小Ren'Py8.4.1合成工程真机试验：😀🎮✔显示为彩色字形（彩色像素5799，区域不同、无错误/traceback），验证Segoe Emoji/Symbol在FontGroup生效。
- Debug selftest **1705/1705**；H release selftest见最终补记。未push/未签名。

## 最终门禁/安装补记
- 从干净HEAD 195e0fda重建publish+setup成功；H安装`1.88.6+195e0fda467b394ecb90b06ebd565685161ddf22`；H release selftest **1704/1704 PASS**；Debug selftest **1705/1705**；H/镜像dist同步为1.88.6；未push/Release/签名。
