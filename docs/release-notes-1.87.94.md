# GTBox 1.87.94 更新说明（Round131；本地构建，未 push/未 Release）

## G7：Ren'Py 8 默认优先覆盖更广的中文字体
- 当游戏自带 `renpy/vc_version.py` 主版本≥8 且本机存在 `NotoSansCJK-Regular.otf` / `SourceHanSansCN-Regular.otf` 时，Ren'Py覆盖层默认优先运行时复制 Noto/Source Han（不再默认SimHei），改善生僻/符号/半角假名等覆盖；本机没有时回退 SimHei 等原候选。
- Ren'Py7/无法识别版本保持SimHei/Deng/msyh/simsun/simfang优先，避免把未在本机验证过的OTF当默认；`GTBOX_CJK_FONT`环境变量仍最高优先；已有`game\gtbox_cjk_font.ttf`仍复用；不打包/复制系统字体二进制进repo/安装包。
- `SelfTest.RenpyOverlay`新增版本策略断言（8→true/7→false/无版本→false）；Debug selftest **1624/1624**。已有BrokenSky审计副本不设环境变量、删除旧字体后`renpyoverlay --build`自动选Noto：回执`NotoSansCJK-Regular.otf（本机系统字体候选）`、font 16,558,780B、覆盖层注释记录；上一轮同Noto副本启动OCR`破碎天空 / *重要通知*`已验证OTF/CFF FontGroup可用。
- 边界：Noto仍不含emoji/部分增补平面生僻字；Ren'Py7不自动换；其他引擎字体fallback后续；报告`docs/evidence/round131-renpy-wide-default-2026-12-27.md`。未push/未签名；未改原件。

## 最终门禁/安装补记
- 从干净HEAD 3355a0c7重建publish+setup成功；H安装`1.87.94+3355a0c7392cb580bb18a235d58cbc95b749c6f1`；H release selftest **1623/1623 PASS**；Debug selftest **1624/1624**（新增RenPy版本策略1条）；未push/Release/签名。
