# R119/R119b 最终验证补记（H1.87.87 / 6bffec5cf079ab6ff58e78d70e1e9af55239f3d0，本地构建安装）

## UI运行改名 + 对比度
- H1.87.87 真实UIA：RunModeButton名称=`运行`；弹窗标题=`运行 · Sunmeadow Ranch-win32-x64`；内部6个关键Aid名称：嵌入模式(禁用)、启动游戏后附加运行、仅打开游戏（无注入）、附加到已打开的游戏…、取消、以所选方式运行；旧可见名“运行方式”0命中。release-ui-smoke 97/97、6/6 PASS（规则已改“运行”）。
- RunModeDialog真机根因：旧默认RadioButton内容被Theme隐式TextBlock设#E9EDF5→纸底1.12:1；新自绘纸底黑边模板前后实测：选项1 1.12→8.68、选项2 1.12→16.66、选项3 1.12→17.50；禁用圆点1.59→6.14；15/15 UIA Text≥4.5最低4.87；OCR修后清晰识别；按键↓空格↑Tab Esc/悬停正常。详见runmode-rename-contrast-r119。
- 其它窗口：审计window-contrast-audit-r119发现LegacyMigrationDialog P0 1.16、TranslationProjectChoice共享、ClipboardTranslateWindow FlatButton/Opacity风险；修复并真机隔离fixture验证LegacyMigration按钮：立即迁移白/红5.62（前1.16），暂不迁移纸底黑字14.82（悬停11.61），96×36；点击暂不保留旧工程，立即迁移落盘校验成功+重启主窗正常；TranslationProjectChoice共用代码但未真机到达；Clipboard窗口静态结构8/8与色值≥4.5，未按全局热键真实开窗。详见window-contrast-fix-r119b。

## 真实H1.87.87 Sunmeadow（隔离真实存档副本，CDP60386）
- 真实存档副本（C:\Users\Administrator\AppData\Roaming\Sunmeadow Ranch\Local Storage复制到audit；真实原件未改）经H1.87.87附加启动，projects显示16845/16845。
- 进入桌面后真实晨报多行逐字对话（`_say`文案，底层原文在span.lu-c单字）：
  - 页面真实DOM可见原文仍为英文（walk不能改单字符span）；
  - **Shadow `#__gtbox_type_overlay` display=block 实读中文**：
    ```
    早上好!Tue · Spring 2。
    2份畜产品正等待收取:巢箱里的蛋,以及动物身上的奶和羊毛。
    下雨了——庄稼已经浇过水了，但动物们还是得喂！
    明日天气预报:晴朗。
    ```
  - stats：`installed=true enabled=true hits=87 templateHits=6 typewriterHits=1`（随后按I交互后hits91 typewriterHits1 templateHits8）；证明R119多行overlay/统一翻译链在真实Sunmeadow动态晨报中生效。
- 真实按I打开快速背包（受控隔离存档有6物品）：真实`lu-ranch-bag`文本`背包 6/10 100 G ... 鸡蛋 ×1 · 售价5G 可烹饪、赠送或出售`→**Egg→鸡蛋 生效、物品名/售价/描述复合中文**；未用`_bag()`空路径此轮（存档非空）；空背包三行由Node R119 41/41验证：`背包（0/10 种）· 风车饲料：5 袋，0 捆 / 种子：芜菁 ×6, 土豆 ×4 / 你的背包是空的。`（模板+Seeds/列表+dict）。
- H1.87.87 selftest 1613/1613、UIA 97/97 6/6、CLI info 16845/16845全译；extractor23/23、Node41/41、Core/App0错；测试后自有PID13828/10760已清理，无残留。

## 仍未闭环（目标继续active）
- HUD截断`…`目标文本（canvas measure/dom）仍无法匹配完整模板；例如`▶ Introduce yourself: shopkeepers, the ma…`（实际H1.87.86记录；H1.87.87未再验该句）；`Seeds`空路径真机未重测；`下一级:0%` ASCII冒号/空格润色。
- 人物当面对话ask选项/NPC特定进度分支未全面到达；R119受控17条P1未自动恢复（Water HUD/Buy/Missing/种子/Cooked等）；132→130嵌套跳过；真实4.7? Electron其它游戏/WebGL纹理未测；其它引擎未全量回归。
- 本地1.87.87未push/Release；GitHub公开最新仍1.87.84。
