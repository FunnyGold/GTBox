# GTBox 1.88.11 更新说明（Round166；本地构建，未 push/未 Release）

## G2.3/G0：pck --list 增加只读过滤
- `pck --file <pck/exe> --list`新增`--filter <子串>`（路径不区分大小写包含）与`--all`；默认仍最多显示200条并报告过滤命中数/是否截断；便于在大型/加密判定前的Godot PCK里定位字体、主题、脚本等条目。
- 实测GoingFlat PCK（11663条）：font23条/theme7条；发现其出厂自带NotoSansSC.fontdata13.3MB、NotoColorEmoji.fontdata10.3MB、NotoSansJP等已导入字体及OFL.txt、ui/theme/going_flat.tres.remap → A1字体覆盖有真实CJK资源候选（仍需实机验证override）。
- Debug/H selftest见最终补记；未push/未签名。

## 最终门禁/安装补记
- 从干净HEAD 3a05ad01重建publish+setup成功；H安装`1.88.11+3a05ad016f2aa37ab638a21ced81afcc6a710a2a`；H release selftest **1709/1709 PASS**；Debug selftest沿用1710（PckCommand无新自测/纯CLI选项）；安装版`gtbox-cli pck --file GoingFlat.exe --list --filter NotoSansSC`实测3条（fontdata13,290,728B、.import165B、OFL4388B）/exit0；H/镜像dist同步为1.88.11；未push/Release/签名。
