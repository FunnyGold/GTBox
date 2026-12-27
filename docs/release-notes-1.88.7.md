# GTBox 1.88.7 更新说明（Round156；本地构建，未 push/未 Release）

## Ren'Py overlay 卸载提示修正
- 生成overlay成功文案由仅提示删除`gtbox_cjk_font.ttf`改为推荐`renpyoverlay --remove`或删除overlay/.rpyc及本工具`gtbox_*.ttf`（CJK/ExtB/Emoji/Symbol四类备用字体），与1.88.3–1.88.6自动复制的字体一致；无行为逻辑变化。
- 真实BrokenSky审计副本执行H1.88.7 `renpyoverlay --remove`验证四字体+overlay/.rpyc清理干净（见报告/补记）。Debug/H selftest见最终补记。未push/未签名。
