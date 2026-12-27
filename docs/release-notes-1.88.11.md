# GTBox 1.88.11 更新说明（Round166；本地构建，未 push/未 Release）

## G2.3/G0：pck --list 增加只读过滤
- `pck --file <pck/exe> --list`新增`--filter <子串>`（路径不区分大小写包含）与`--all`；默认仍最多显示200条并报告过滤命中数/是否截断；便于在大型/加密判定前的Godot PCK里定位字体、主题、脚本等条目。
- 实测GoingFlat PCK（11663条）：font23条/theme7条；发现其出厂自带NotoSansSC.fontdata13.3MB、NotoColorEmoji.fontdata10.3MB、NotoSansJP等已导入字体及OFL.txt、ui/theme/going_flat.tres.remap → A1字体覆盖有真实CJK资源候选（仍需实机验证override）。
- Debug/H selftest见最终补记；未push/未签名。
