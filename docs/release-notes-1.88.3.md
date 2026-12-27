# GTBox 1.88.3 更新说明（Round141；本地构建，未 push/未 Release）

## G7：Ren'Py overlay 增加可选 ExtB 备用字体
- `RenpyTranslationOverlay`在生成overlay时从本机Windows Fonts可选复制`simsunb.ttf`/`mingliub.ttc`为`game/gtbox_extb_font.ttf`；不打包字体，失败/缺字体不影响现有CJK回退。
- 生成的FontGroup对ExtB区段`U+20000–U+2A6DF`追加`gtbox_extb_font.ttf`，局部try/except fail-open；保留原CJK安全范围；Remove一并清理extb字体；trace注释记录。
- 新增3断言（复制/PlanForProject FontGroup块+fail-open/Remove）并更新组合断言；Debug selftest **1700/1700**；H release selftest见最终补记。
- **边界**：仅ExtB，不含emoji/符号/ExtC-G；未启动Ren'Py真实游戏验证FontGroup>FFFF渲染；Windows系统字体仅本机运行时复制，不承诺可分发；未push/未签名。

## 最终门禁/安装补记
- 从干净HEAD d97c85a1重建publish+setup成功；H安装`1.88.3+d97c85a11745dc7994f09bd78463381560f08790`；H release selftest **1699/1699 PASS**；Debug selftest **1700/1700**；H/镜像dist同步为1.88.3；未push/Release/签名。
