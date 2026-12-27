# GTBox 1.88.7 更新说明（Round156；本地构建，未 push/未 Release）

## Ren'Py overlay 卸载提示修正
- 生成overlay成功文案由仅提示删除`gtbox_cjk_font.ttf`改为推荐`renpyoverlay --remove`或删除overlay/.rpyc及本工具`gtbox_*.ttf`（CJK/ExtB/Emoji/Symbol四类备用字体），与1.88.3–1.88.6自动复制的字体一致；无行为逻辑变化。
- 真实BrokenSky审计副本执行H1.88.7 `renpyoverlay --remove`验证四字体+overlay/.rpyc清理干净（见报告/补记）。Debug/H selftest见最终补记。未push/未签名。

## 最终门禁/安装/卸载补记
- 从干净HEAD 72d0e285重建publish+setup成功；H安装`1.88.7+72d0e285ccb2b01f6ecd07784f85d521a503f345`；H release selftest **1704/1704 PASS**；Debug selftest **1705/1705**；BrokenSky审计副本H1.88.7 `--remove` exit0删除6文件（rpy/rpyc/4字体），after无gtbox*残留；H/镜像dist为1.88.7；未push。
