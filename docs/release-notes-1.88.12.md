# GTBox 1.88.12 更新说明（Round172；本地构建，未 push/未 Release）

## G2.3/G0：`pck --get` 单条目只读提取
- `pck --file <pck/exe> --get <完整条目> --out <文件>`：只取一个条目写盘并打印大小/SHA256；缺条目/缺out exit1；拒绝out=源包；不改源包。无需--unpack全包。
- 实测GoingFlat NotoSansSC.fontdata 13,290,728B SHA256 DD714268A258…13CB提取成功；无条目exit1。Debug/H selftest见最终补记。未push/未签名。

## 最终门禁/安装补记
- 从干净HEAD 7f5dc6af重建publish+setup成功；H安装`1.88.12+7f5dc6afe1cc852fc33c3cec0497e6c5f008685e`；H release selftest **1709/1709 PASS**；Debug selftest沿用1710（纯CLI选项无新自测）；安装版`gtbox-cli pck --get`提取GoingFlat NotoSansSC.fontdata成功（13,290,728B SHA DD714268…/exit0/audit落盘）；H/镜像dist同步为1.88.12；未push/Release/签名。
