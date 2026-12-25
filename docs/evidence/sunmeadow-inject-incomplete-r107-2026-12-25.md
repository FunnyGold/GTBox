# Round107 H1.87.74真实Sunmeadow注入后译文不完整复现：title全中文/字典4142生效；点`继续`进玩法首个未译旁白`The farm looks just like I remember.`仍英文（说话人`伊森`已中文）；整句在当前15695条.gtbproj Originals/Translations中HITS=0（未收录）

## 0. 结论（用户反馈复现到最早未译点；原因证据：项目未包含该旁白，不是字典已有译文未替换；其余玩法全文未采完，如实）

- **被测真实安装H1.87.74**：`H:\Game\Other\GTBox\GTBox.exe`，Product **`1.87.74+cf1717863cbe61dbf0101f00535bb93bd985d51e`** / File `1.87.74.0` / SHA256 `FDC2DBCB87A7A07F723B71283860CE7E41B9ECBEA64293C70CE281F2C8E134D0`（本轮实际安装值，不是旧Debug）。
- **真实游戏目录（只读）**：`E:\Other\Game\F95Zon\玩一半\Sunmeadow Ranch-win32-x64`
  - `Sunmeadow Ranch-win32-x64.zh-CN.gtbproj`：9,232,871B，SHA256 `E077BA3CB46874F61EED7A7C9446AABBECFAEEED363351CDBFB457F63DAF341B`，Format=gtbox-translation V1，GameId `b07ed42e5377222ebb25b98a418a035c`，Source=en→zh-CN，**15695段全译0失败；kind message=12957、runtime=2738**。
  - `Sunmeadow Ranch-win32-x64.gtboxpatch`：376,652B保留；`Sunmeadow Ranch.exe` 188,784,640B；原写回app.asar保留。
  - 测试前后真实目录：`.gtbproj` SHA与mtime（11:37:19）未变，**无新建 `.gtbox`**，旧patch/exe/resources/resource.pak未动。
- **独立audit隔离**：`H:\File\DeepSeek\gtbox-audit-20261224\r107-sunmeadow-inject-bug\`：`data\library.json` 从真实H库只读过滤仅 Sunmeadow 真实条目（Id=b07ed42e…，RootDir真实游戏目录、ExePath真实exe）；**data无project副本**，让H读真实游戏根唯一`.gtbproj`；settings基于audit副本复制并设`CacheStorageMode=appdata`,`TmStorageMode=appdata`,`BackupStorageMode=off`，避免H写真实游戏目录；APPDATA/LOCALAPPDATA/TEMP/USERPROFILE=audit `home`；Provider echo/不联网/不自动cover备份。未用/未写H真实data/APPDATA。

## 1. 实测时间线（H1.87.74 + 真实Sunmeadow self-launch注入）

| 时刻/项 | 真实观察 |
|---|---|
| 11:49:49 | H PID40200 main`0xAF0954`；真实UIA点游戏条目 `Sunmeadow Ranch-win32-x64` rect662,434,245×21 |
| 11:49:56.349 | 主状态UIA **`LibraryTranslationFileStatusText=自动读取：Sunmeadow Ranch-win32-x64.zh-CN.gtbproj · 15695/15695`**（唯一.gtbproj自动读取，Done15695/Total15695） |
| 11:49:56.368 | UIA真点 `注入运行` rect695,651,80×36 |
| 11:49:57.558 | overlay出现 compact `[GT]` rect1842,54,64×44 |
| 11:49:58.158 | H自启游戏：`"…\Sunmeadow Ranch.exe" --remote-debugging-port=55191`，PID22056；overlay/PID/port记录`state.json` |
| 11:49:58–11:50:13 | CDP Runtime.evaluate轮询注入：t=2263ms `installed=true enabled=true hits=4 looked=8 dictKeys=4142 cn=6` → t=5718ms hits=72 looked=568 cn=65 → t=8635ms hits=134 looked=1363 cn=87 → t=14136ms **installed=true enabled=true hits=144 looked=2005 dictKeys=4142 cn=138 latin=8 bodyLen247**；期间t=11383一次CDP no response，下次恢复 |
- **Title屏DOM（`dom-title.json`，CDP Runtime.evaluate returnByValue实际body）全中文**：
  `暖阳草甸牧场\n准备就绪\n暖阳草甸牧场\n你的农场\n08:00\n早晨\nN\nCHUNCHUNMARU DEV 出品 · v0.38.2\n暖阳草甸牧场\n感谢游玩！\n《阳光草甸牧场》由一位独立开发者制作。…\n在 Patreon 上支持\n继续\nwww.patreon.com/c/ChunchunmaruDev`
  - `document.title=暖阳草甸牧场`，`readyState=complete`；**无主提示/Ready/Morning/Continue英文残留**。
  - 可见按钮（真实DOM rect）：`BUTTON 在 Patreon 上支持`(734,583,232×52)、`BUTTON 继续`(915,583,102×52)；页面有主画布 `canvas.luminati-canvas` 1584×861及大量像素小canvas（`px g lu-*` HUD）。
  - 注意：本轮**只读CDP统计**读到的字典实际键数来自`Object.keys(window.__gtboxDict).length = 4142`；`window.__gtbox.dictSize`本身为undefined/空（输出`dictRaw=`），文档/用户说的dictSize~4142与此实际键数一致。`hits`随页面加载增长4→72→134→144，`looked`8→568→1363→2005；`sentenceHits=0/uiHits=9`（title最终快照；`uiHits`字段统计口径未深究，正文实际全中文）。
- **真实点进玩法**：11:53:43 CDP定位可见`BUTTON 继续`(x=915,y=583,w=102,h=52,cls空)；11:53:48 发送真实CDP `Input.dispatchMouseEvent` mouseMoved/mousePressed/mouseReleased left click；等待后游戏进入玩法（窗口title随后显示`暖阳草甸牧场`，进程Responding=True）。
- **最早未译文本（关键复现）**：点击继续后，11:55:?? 成功的Runtime.evaluate小查询返回：
  `{"id":9,"result":{"result":{"type":"string","value":"complete|暖阳草甸牧场|...The farm looks just like I remember.\n伊森"}}}`
  即 `readyState=complete | document.title=暖阳草甸牧场 | body文本片段="…The farm looks just like I remember.\n伊森"`。
  - **英文原句 `The farm looks just like I remember.` 在进入玩法后的DOM可见正文中仍是英文原文**；紧邻的说话人名已译中文 **`伊森`**（原文Ethan）。
  - 这是本轮最早抓到的未译/半中半英现象：**同一对话块/相邻文本中，说话人名中文，旁白整句英文**。截图见外部audit `library\desktop-after-click.png`（3,489,568B，CDP后续快照连接异常前抓的桌面屏；OCR对此图中文识别差，仅作存在证据，不以OCR为主）。
- **项目对照（真实.gtbproj只读，`project-lookup-early.txt`）**：
  - `QUERY='The farm looks just like I remember.'`（Original+Translated精确包含搜索）**HITS=0** → 该整句在15695条工程中**没有被提取/翻译条目**（原句无任何条目包含；非仅译文空）。
  - `QUERY='Ethan'` / `QUERY='伊森'` HITS=213（例：`What Ethan has noticed…`→`伊森的所见所闻…`；`Go, Ethan! You can do it!`→`加油，伊森！你一定行！`；`Ethan, you're amazing!`→`伊森，你太棒了！`）→人名`伊森`在运行字典中已中文，与DOM中`伊森`一致。
  - `Start→开始`、`Talk / Confirm→交谈 / 确认`、`Talk / Examine→交谈 / 检查`、`Bag→背包`、`Save / Load→保存 / 读取`、`Continue→继续`、`Thank you for playing!→感谢游玩！`、`Click the start point, then the end point.→先点击起点，再点击终点。` 等均在项目中已译。
  - **判断**：最早未译旁白 `The farm looks just like I remember.` **并非runtime dictionary已有译文却未替换**（项目本身HITS0，dict由项目产生无从替换）；它是**项目翻译覆盖缺口/未抽取（或运行时动态拼装的句子未被提取为整句）**。具体是提取遗漏还是动态拼接需后续chona/提取侧定位；本轮直接证据=工程无该句+页面DOM仍英文+同块人名已中文。
- **为何其他玩法全文未采完（如实）**：点击`继续`后，后续多次`ElectronProbe.Cdp2.Exchange`在ReceiveAsync均报`The WebSocket is in an invalid state ('Aborted')`（包括小表达式）；但`/json/list`仍返回page `暖阳草甸牧场`、`app://game/game.html?campaign=sunmeadow-ranch`；游戏主进程PID22056 `Responding=True`；仅上述11:55那次小evaluate成功返回开头片段。未取得进入玩法后的完整DOM/多界面/对话菜单/canvas全文，因此**只列最早这一处确定复现，不推断其余未译范围/全部原因**（用户反馈“不完全显示”本轮已找到至少一处具体原文与项目HITS0对应）。
- **清理/只读**：结束只清本轮自有H PID40200/游戏PID22056树；当前GTBox=0、Sunmeadow=0；真实游戏目录`.gtbproj`SHA未变、无`.gtbox`；H真实data/APPDATA未改；未改源码/未commit/push/Release。

## 2. 证据/脚本

| 项 | 实际值 |
|---|---|
| 外部审计（含PNG） | `H:\File\DeepSeek\gtbox-audit-20261224\r107-sunmeadow-inject-bug\`：`library\`（dom-title.json、events.log、uia-main/after-select、step2-early-gameplay-evidence.txt、project-lookup-early.txt、desktop-title.png、desktop-after-click.png、OCR等）、`state.json`、`game-dir-baseline.json`、`console-*.txt`、`data/home`隔离 |
| 轻证据（repo，无PNG/work） | `tools\compat-electron-sunmeadow\evidence\library-r107\`：dom-title.json、events.log、uia-main.txt、uia-after-select.txt、step2-early-gameplay-evidence.txt、project-lookup-early.txt、ocr-desktop-after-click-*、console-launch/step*.txt、run-r107-launch.ps1、run-r107-cdp.ps1、game-dir-baseline.json、state.json |
| 真实.gtbproj | 9,232,871B SHA256 E077BA3CB46874F61EED7A7C9446AABBECFAEEED363351CDBFB457F63DAF341B；15695/15695，message12957/runtime2738；direct hash after同 |
| H/game | H1.87.74+cf1717863cbe61dbf0101f00535bb93bd985d51e FDC2DBCB…34D0；H PID40200；game PID22056 port55191；标题DOM统计hits144 looked2005 dictKeys4142 |

## 3. 未验/限制

- 仅进入玩法后的最早小段DOM（`...The farm looks just like I remember.\n伊森`）成功取得；后续完整玩法对话/菜单/操作提示/canvas全文/多文本节点/inline标签/字体方块/重绘覆盖等**未采完**；CDP Receive Aborted原因未定论（目标仍列出/游戏Responding）且不判游戏bug。
- 最早未译且项目HITS0的根因未进一步区分“提取漏句”vs“动态拼接未被抽取”；需提取侧/游戏源码确认；已确认不是字典存在译文而仅替换失败。
- 未验证title全中文是否在更多互动下持续、未测试键盘移动。未改产品/源码/真实H数据；真实游戏目录未写入。
