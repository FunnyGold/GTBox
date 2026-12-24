# Round94 H1.87.69 真机：Electron Sunmeadow 附加运行中游戏后运行时翻译真实生效（DOM可见中文测试译文/前缀，非缺失）；断开附加本轮脚本未触发确认（未验），H退出后Electron仍同PIDs存活；自有残0

## 0. 结论（核心翻译验收 PASS：不是未生效；不冒充断开已验）

- **结论1：附加运行中 Sunmeadow 后，运行时翻译真实生效并实际替换了可见DOM正文**，不是“只 hits/dict 不显示”。H1.87.69真机两轮一致：附加后约3.4s overlay从`尚未就绪`→`运行时翻译：开（点击关闭）`，CDP `installed=true enabled=true hits=12 sentenceHits=4 uiHits=4 looked=846 dictSize=12`；**DOM `document.body.innerText` before 为纯英文控制说明/标题（因游戏加载进度，before抓到的是控制说明页），after 为中文测试译文**，包含`【GT测试】阳光牧场标题`、`【GT测试】阳光牧场`、`【GT测试】春春丸开发`等实际可见文本；**counts：`【GT测试】`=10、`阳光牧场`=2、`春春丸`=1；`containsPrefix=true`；HTML含`【GT测试】`**。
- **结论2：仍存在“部分/覆盖范围”而非全量**：`document.title`仍为`Sunmeadow Ranch`（原生窗口标题未译）；after正文中仍有个别未在61条非空种子译文内的串（如`08:00`、`Morning`、`N`、`www.patreon.com/...`、部分原英文夹在译文）仍原文；种子项目共12998 segments但只有**61条Translated非空**，属于种子译条目覆盖有限（不是附加注入机制缺失）；可见的已译条目全部实际应用。
- **结论3：断开附加次项本轮未验（脚本UI点击问题，不判产品bug）**：两轮脚本都成功真实点击overlay`断开附加`按钮但未找到确认弹框（mb空/overlay未关，overlayGone 8315/8144ms为等待超时）；随后脚本正常关闭/停止H（不是断开成功），**H退出后原Electron仍alive同PIDs、窗口可见**（H退出保活通过）；自有清理后当前GTBox=0/Sunmeadow=0。不能声称本轮`断开附加→是→overlayGone`已验证；R66/R67旧版本已验，本轮H1.87.69脚本按钮点击未触发确认，原因可能与脚本UIA坐标/时序或新版本UI有关，未定论非产品bug。
- **被测H1.87.69**：FileVersion **1.87.69.0**，Product **1.87.69+fb2a9fd1ed81ec4167949f7f3c50b838da24f99a**，SHA `92F0E7E360FEB51D2098C434696AEE405D33EBE93E8EE33D5147D25D6EB0D1B5`；真实安装H+真实Sunmeadow exe；不改源码/未commit/push；独立audit data/APPDATA/userData保护H真实数据；只清自有H/Electron。

## 1. 方法/实测（两轮一致）

- **种子**：`H:\File\DeepSeek\GTBox\tools\compat-electron-sunmeadow\seed-title-translations.project.json`复制到audit data项目；共12998段，**61条非空真实测试译文**，关键对（完整`seed-pairs.txt`）：
  - `Sunmeadow Ranch` → **`【GT测试】阳光牧场`**
  - `SUNMEADOW RANCH` → **`【GT测试】阳光牧场标题`**
  - `Chunchunmaru Dev` → **`【GT测试】春春丸开发`**
  - `Your farm` → **`【GT测试】你的农场`**等。
- **环境**：独立audit `r94-electron-attach-translation\work\{data,home,userdata-9444}`；H `GTBOX_DATA_DIR`/APPDATA/LOCALAPPDATA/TEMP/USERPROFILE隔离；预启动Sunmeadow带`--remote-debugging-port=9444 --user-data-dir=<audit userdata-9444>`，移除`ELECTRON_RUN_AS_NODE`；只读CDP/DOM探针（`CdpProbe.Cdp2`+`Runtime.evaluate`），不改游戏。
- **第二轮（最终证据，21:35:41–21:36:28）**：
  - H PID30008 main0x21B02F4；预启动Sunmeadow root **PID34144**（最终pids `[10192,25020,27688,34144]`），window title`Sunmeadow Ranch`可见。
  - H真实点击`附加运行…`→确认框列`PID 34144 · 端口 9444 · 页面 app://game/game.html?campaign=sunmeadow-ranch · Sunmeadow Ranch`→`确定=True`。
  - overlay出现：`显式附加已运行 Electron · CDP 注入（不嵌入/不启动/不改游戏文件） | … | 运行时翻译：尚未就绪 | 运行时统计 | 截图 | 断开附加 | 关闭工具栏…`。
  - **t=1355ms**：`运行时翻译：尚未就绪`，CDP未注入（installed空/dict0/prefixFalse）。
  - **t=3418ms**：**`运行时翻译：开（点击关闭）`**，CDP `installed=true enabled=true hits=12 sentenceHits=4 uiHits=4 looked=846 dictSize=12 prefix=True`。
  - **DOM before（t≈start）**：`body.innerText`纯英文 `SUNMEADOW RANCH\nBuilding the village\n…\nCONTROLS\nWASD\nMove…`（bodyLen256；counts0；htmlContainsTranslation=false；docTitle=`Sunmeadow Ranch`）。
  - **DOM after（实际可见正文）**：bodyLen249，原文摘录：
    `【GT测试】阳光牧场标题\n【GT测试】你的农场\n08:00\nMorning\nN\n【GT测试】春春丸开发 · v0.38.2版\n【GT测试】阳光牧场标题\n【GT测试】感谢游玩\n【GT测试】Sunmeadow Ranch 由独立开发者制作。【GT测试】每次更新、每个场景、每个新功能都在业余时间完成。\n【GT测试】在 Patreon 关注开发…\n【GT测试】赞助开发者\n【GT测试】继续游戏\nwww.patreon.com/c/ChunchunmaruDev`
    - **counts `【GT测试】`=10，`阳光牧场`=2，`春春丸`=1**；`containsPrefix=true`；`htmlContainsTranslation=true`；`document.title`仍`Sunmeadow Ranch`。
  - **Electron窗口 PrintWindow 截图 OCR（298,562B，外部audit保留）**：中文OCR在Electron窗口中读到 `[测试] 春春丸开发 · 0.3.2版`、`[测试] 阳光牧场标题`、`感谢游玩`、`由独立开发者制作`、`[GT测试]…`、`赞助开发者`、`继续游戏`等（OCR对`【GT测试】`近似为`[测试]/[GT测试]`）；英文OCR仅零星`Sunmeadow Ranch`/`www.patreon.com`，说明画面真实显示中文测试译文。
  - **overlay日志tab**（第一轮曾点开读取）：`uia-overlay-log.txt`仅有overlay自身头/底部（因tab切换时序），未提供完整注入日志；核心证据=真实UIA状态开+CDP实际DOM文本+窗口OCR。
- **第一轮（21:33:14–21:34:02）**：同样结果（H PID36212；root36488 pidsPre[23140,27756,36488,36496]；t=1344ms尚未就绪→t=3397ms开；CDP字典/命中/DOM完全一致；窗口OCR一致）。保留为`R94-Attempt1`；两轮均脚本断开附加未触发确认，非翻译结果差异。
- **断开/H退出保活（如实）**：
  - 第一轮/第二轮：在overlay运行tab状态`运行时翻译：开（点击关闭）`且names含`断开附加`时，脚本RealClick`断开附加`（第二轮点击前还真实点运行tab确认names含断开附加），但5秒内没有找到确认弹框（`disconnect-confirm.txt`空），overlay仍在；等待8s超时。**本轮未验证断开附加成功/overlayGone**，不冒充；是脚本UI操作/时序问题，未定论产品bug。
  - **H退出后保活通过**：两轮停止/关闭H后，Electron root及子进程仍alive同pids（第二轮 `otherElectron=[10192,25020,27688]` rootAlive=True windowVisible=True；第一轮类似），窗口`Sunmeadow Ranch`可见；最后只清自有Electron root树 → 当前GTBox=0/Sunmeadow=0。

## 2. 证据/限制

| 项 | 实际值 |
|---|---|
| H | 1.87.69.0 / prod1.87.69+fb2a9fd1ed81ec4167949f7f3c50b838da24f99a / SHA92F0E7E360FEB51D2098C434696AEE405D33EBE93E8EE33D5147D25D6EB0D1B5 |
| 样本/隔离 | 真实Sunmeadow；audit data/home/userdata-9444/projects种子；H真实data未动；APPDATA/HOME/TEMP隔离；无副本/未改游戏文件 |
| 脚本 | 外部`r94-electron-attach-translation\run-r94-attach-translation.ps1`（自写：隔离H→预启动Sunmeadow9444→H附加运行确认→overlay→轮询CDP/DOM实际文本+stats→PrintWindow窗口OCR→脚本尝试断开→关H验Electron仍活→只清自有）；repo副本`tools\compat-electron-sunmeadow\r94-run-attach-translation.ps1` |
| 轻证据（repo，25文件/76,937B，无PNG/work） | `tools\compat-electron-sunmeadow\evidence\library-r94\`：`R94-Final\`（confirm.txt、dom-before.json、dom-after.json、summary.json、events.log、uia-overlay-attached/after.txt、uia-overlay-log.txt、ocr-electron-window-en/zh、disconnect-confirm.txt空=0B）；`R94-Attempt1\`同套；根`seed-pairs.txt`、2份console、脚本 |
| 外部完整审计 | `H:\File\DeepSeek\gtbox-audit-20261224\r94-electron-attach-translation\`（含electron-window-after.png 298,562B、两attempt证据、work隔离data/userdata） |

## 3. 未验/限制（如实）

- **核心翻译已验证生效**：实际DOM可见正文（非仅CDP标志）+窗口OCR中文；`document.title`原生标题未译、种子未覆盖的字符串（时间/Morning/URL等）仍原文，属种子61条覆盖范围有限；未验证全部游戏页面/所有12998段。
- **断开附加本轮未验**：脚本两次RealClick断开附加未触发确认/overlay未关（非“断开成功”）；不冒充断开保活通过；H退出后Electron仍活已验证。可能是脚本UI操作/时序（新版本或tab/坐标）未定论产品bug；R66/R67旧版本曾验证断开成功。
- 本轮两轮均完成核心验证（证据取最终轮）；overlay日志tab读取未获得完整注入日志（脚本点击时序）；核心证据=CDP真实DOM before/after+UIA状态+窗口OCR；未点击游戏内“继续游戏”等后续页；未改产品/未commit/push/Release；当前自有残留0。
