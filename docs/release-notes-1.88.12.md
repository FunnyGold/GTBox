# GTBox 1.88.12 更新说明（Round172；本地构建，未 push/未 Release）

## G2.3/G0：`pck --get` 单条目只读提取
- `pck --file <pck/exe> --get <完整条目> --out <文件>`：只取一个条目写盘并打印大小/SHA256；缺条目/缺out exit1；拒绝out=源包；不改源包。无需--unpack全包。
- 实测GoingFlat NotoSansSC.fontdata 13,290,728B SHA256 DD714268A258…13CB提取成功；无条目exit1。Debug/H selftest见最终补记。未push/未签名。
