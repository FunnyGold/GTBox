# GTBox 1.87.74 更新说明（Round106；ponytail；`.gtbproj` 游戏根目录权威工程 + 缓存/TM/备份默认随游戏 + 导出工程置顶）

按用户确认的设计（`docs/设计-2026-12-25-翻译文件外置-游戏目录权威源.md`）实施：翻译工程以游戏根目录第一层完整 `.gtbproj` 为唯一权威源；GTBox 只存设置/库/路径指针。

## 翻译工程 `.gtbproj` 与自动发现
- 新增专用 `.gtbproj`（UTF-8 JSON，含 Format=`gtbox-translation`、FormatVersion=1、语言、引擎、revision、段落原文/译文/定位/状态）；默认文件名 `<DisplayTitle>.<TargetLang>.gtbproj`。
- 自动扫描当前游戏 **RootDir 第一层**，只认 `.gtbproj`+文件内签名；排除游戏 JSON、`.gtboxpatch/.gtbpack/.tmp/.bak`。
- 唯一有效文件自动读取（真实H：`自动读取：Alpha.zh-CN.gtbproj · 2/3`）；多份有效文件弹窗（候选文件名/完整路径/修改时间/语言/已译总数/失败；使用所选/手动选择其他…/取消）；按推荐**记住路径指针**（只存路径/指纹不存译文，真实H第三次启动直接 `记住选择：Beta…3/4`）。
- 0份→明确“未找到”可手动选择或提取新建；仅损坏→显示损坏文件/原因不崩；手动选择外部工程入口 `SwitchTranslationFileButton` 已实现（外部路径/校验/记忆逻辑；**真实H打开框自动捕获未验**）。
- 提取文本在根目录创建/合并工程；编辑/译文保存、注入/覆盖/运行时字典/写回读取该工程；旧工程未迁移时暂存 legacy 可读并提示。
- 旧 `data\projects` 首次启动弹确认 `旧翻译工程迁移确认`：立即迁移（校验后删旧）或暂不迁移（不删旧、本次legacy可读）。真实H：确认框出现、暂不迁移旧文件保留/旧工程可读、目标冲突不覆盖旧文件、立即迁移成功并当次自动加载（`记住选择…2/3`，延迟自动恢复修复后复测PASS）、重启保持。
- 并发/安全：ProjectSnapshot 入队固定目标路径；切工程/迁移前 flush 旧队列；revision/冲突/原子保存保留；SelectedGame 在 Busy/项目加载/内嵌宿主(RuntimeHost/NativeHost)运行/本机翻译服务运行时禁止切换（提示先停止/等待）；运行时/服务/审计等任务开始前固定活动游戏上下文。

## 缓存 / TM / 备份 / 设置
- 设置→数据与备份新增三个 36px 选项：**缓存 / 翻译记忆 / 回写备份**，可选 `game 游戏目录 .gtbox（默认）/ appdata 旧 GTBox 数据目录 / off 不写磁盘`；真实H UIA可读控件及hint实际路径。
- 默认 game：缓存 `<root>\.gtbox\cache\translation-cache.json`、TM `<root>\.gtbox\tm\translation-memory.json`、项目历史备份 `<root>\.gtbox\project-backups\<gameId>`、回写备份 `<root>\.gtbox\patch-backups\<gameId>`；首次激活自动复制旧缓存/TM/项目备份/回写备份（原子临时目录迁移、保留旧源、失败切 appdata）。
- 关闭：缓存/TM不落盘（TM关闭查询），项目/回写备份不创建不prune列表空，保存/冲突副本仍正常；写回链及适配器空 BackupId 规范化不再假装备份成功。
- PortableRestoreKit 导出改用与 BackupService 同源解析，默认 game 新备份可导出还原包（新增自检）。

## 导出/CLI/门禁
- 译文交换导出格式顺序：**翻译工程 .gtbproj（推荐）→ 资产包 .gtbpack → 汉化补丁 .gtboxpatch → CSV → JSONL → 分片CSV → JSON**；真实H验证第一项、默认文件名 `Going Flat.zh-CN`、默认地址=RootDir、保存生成有效工程（1176B）。导入 `.gtbproj` 校验后记住并作为活动外部工程加载，不覆盖原文件。
- CLI `Resolve` 接 `.gtbproj`：唯一自动加载（`--cli info` exit0 436/436）；多份打印候选中止 exit1 不默选；损坏非零；未迁移 legacy 回退并警告。
- 测试：完整隔离selftest **1590/1590 PASS**（Debug源码06:26:46，后仅测试门禁脚本改）；H1.87.74 最终 `prod 1.87.74+ae248e2ab51e21e23302e21467d1266a7e67f687`（含Busy早退释放修复1f6451b5）；H selftest **1593/1593 PASS**（`h18774b-selftest\logs\selftest-20261225-070408.log`）；库80/0；H UIA97/97、6/6 PASS（门禁脚本已适配首弹迁移确认选择暂不迁移）；聚焦UIA46/46 PASS；Setup **96,163,441B** / zip **105,595,104B**；H dist仅1.87.74；镜像删69保留 **70–74五版**。
- 报告：`docs\evidence\gtbproj-core-r106-2026-12-25.md`、`gtbproj-ui-r106.md`、`gtbproj-e2e-r106-2026-12-25.md`、`storage-relocation-r106-2026-12-25.md`；轻证据 `tools\compat-ui\evidence\chona-r106`、`library-r106`、`tools\compat-other-engine\evidence\chona-r106`、`storage-r106`；外部audit r106-*。

## 已知限制（如实保留）
- 手动外部工程：初版发现0工程状态异步早退未释放项目加载Busy租约，导致按钮被Info阻挡；已修为释放租约（1f6451b5）并重装真机验证：UIA Invoke后约1.3s弹出原生打开框 `选择翻译工程文件（.gtbproj）`，不再弹Info Busy。脚本填路径/加载/记住/失效改名仍未完成逐项真机（UIA原生edit聚焦/ValuePattern限制），不判产品bug；代码/Selftest外不宣称全部真机通过。
- 设置真实H仅Cache三模式完整路径切换PASS；TM/Backup在active game下逐一切换的实时路径仅值/文案验证；off真实写回与各适配器未逐个实际演练。
- 独立RuntimeHost/Server/NativeHost/本机Server运行期间已由切换guard阻止换游戏，但全局静态活动上下文架构未消除；跨进程/CLI并行共享同一数据的边界未验证；Retranslate未单独pin。
- 旧备份复制失败保留旧源、需切 appdata 查看，无跨目录只读fallback；项目备份/off新路径未专项真机，仅旧断言+静态/编译；项目备份old `.backups` 旧源保留。
- 未测试真实游戏内本次新UI全流程；未改 Sunmeadow 已保存结果；未 push GitHub / Release / 签名。
