# GTBox 1.87.95 更新说明（Round132；本地构建，未 push/未 Release）

## G7：Unity TMP 中文字体 fallback 产品化（自动部署）
- `xunity --install` 默认按`auto`部署TMP CJK fallback插件：优先有效`GTBOX_TMP_CJK_FONT`，否则Windows已装Noto Sans CJK/Source Han/Source Han SC OTF；只写`BepInEx\plugins\GtboxTmpCjkPoc2\GtboxTmpCjkPoc2.dll`+`font-path.txt`（绝对路径），不复制字体进游戏/安装包，不改游戏原件。可用`--tmp-cjk-font <path|auto|none>`指定或关闭。
- 操作静默失败有边界：auto无字体只提示不失败；显式字体非法/插件部署失败返回2并说明；IL2CPP不部署；none会移除安装器受管插件文件；`xunity --check`显示TMP字体fallback状态。
- 自测新增17条（资源SHA/自动选字体/env/显式/拒绝/回退/幂等/none/IL2CPP/失败），Debug selftest **1641/1641**；产品Debug CLI真实`xunity --install --tmp-cjk-font auto`在Bastion审计副本exit0部署Noto（DLL15,360B/SHA 9eef8cf8…、font-path已核对）。
- 真机验证（既有POC同DLL+同font path在Bastion主菜单，H1.87.94）：[TmpCjkPoc2] font accepted/Harmony patched/CreateFontAsset ok/fallback registered；after text update missingChars=0 fallbackCharacters=9；Player.log原`[Chelsea SDF]`缺字警告9→0；RapidOCR原缺的`显示模式：`/`全屏窗口`已正确显示，新游戏/高分榜/画廊/制作人员/退出中文正常。仅Unity2021.3/TMP1.4.0实测，其它版本按设计fail-open；未进独立设置页/New Game剧情。报告`docs/evidence/round132-tmp-productization-2026-12-27.md`、`g7-tmp-fallback-runtime-2026-12-27.md`。LocalLow/注册表/INI已恢复hash一致；未改原件；未push/未签名。
