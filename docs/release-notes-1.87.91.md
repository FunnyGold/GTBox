# GTBox 1.87.91 更新说明（Round128；本地构建，未 push/未 Release）

## G2.2 MZ 原 exe + CDP 注入（可选实验路径）
- 运行方式「启动游戏后附加运行」对 RPG Maker MZ 可用（默认仍嵌入，不改现有 WebView；Electron 逻辑/日区不变）。MV 暂未开放（存档兼容待验证）。
- MZ 启动参数：本机回环调试端口 + GTBox 数据目录下独立 `--user-data-dir`（实测 Chromium85 无配置目录会 FATAL，必须）；清除 ELECTRON_RUN_AS_NODE/NW_JS_AS_NODE；不默认 no-sandbox。页面/调试 WS 白名单校验；超时/失败只结束本次启动的进程树；关闭工具栏只断开不杀游戏。
- `InjectAsync` 对 MV/MZ 启用 `enginePatch:true`；覆盖层/诊断文案区分 MZ 原窗口与 Electron。
- 验收：Debug selftest 1622/1622；Direct Core 会话真机在 Kingdom 审计副本：StartAsync 1.59s，注入后 enginePatchRequested=true/enginePatched=true/bitmapPatched=true/messageWrapped=true/engineHits=3；截图 OCR `Kingdom / of / Collars / 新游戏 / 继续 / 选项 / TL:BlueLatex`；StopAsync(false) 原进程存活，DisposeAsync 后退出无残留。GUI点击/RunModeDialog/工具栏窗口真实UIA本轮未做，见报告边界。

## G7 Ren'Py 字体回退增强
- 新增 `GTBOX_CJK_FONT` 环境变量（绝对路径或 Windows Fonts 文件名）可指定 Noto Sans CJK / Source Han Sans 等更广字体；无效路径不崩，回执/覆盖层注释记录实际字体；默认仍 SimHei，不打包/复制系统字体进安装包。
- FontGroup 安全新增58段/164码点（标点/符号等三款字体均支持）并扩展常用样式至33项（原14项保留）；未把 emoji/ExtB 划给缺字字体。
- 实测 BrokenSky 审计副本：`GTBOX_CJK_FONT=NotoSansCJK-Regular.otf` 重新生成覆盖层后启动，窗口截图 OCR `破碎天空 / *重要通知*`，OTF/CFF FontGroup 正常；selftest新增5断言，总计1622/1622。

详见 `docs/evidence/round128-mz-cdp-product-g7-font-2026-12-27.md`；本地构建/安装H、未push/未Release/未签名；未改原件。

## 最终门禁/安装补记
- 从干净HEAD 5abef4d2重建publish+setup成功；H安装`1.87.91+5abef4d2d1fdd5b3c748dcc3a82bf189ef00c12c`；H release selftest **1621/1621 PASS**（Debug 1622含1条既有debug-only差异；新增6条断言）；未push/Release/签名。
