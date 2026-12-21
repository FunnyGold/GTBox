# GTBox 1.87.30 更新说明（新导入游戏兼容性第 10 轮 / Round 7，ponytail）

本版完成 Round 7：修掉 ponytail-review 留下的三个P2真实问题（Unity短句噪声误删、XUnity GUI命中队列无界、Godot统计把Excluded计入已填）；**发布包排除开发证据目录 docs/evidence 实现瘦身**；Godot原生桥M8控制器健壮性矩阵与空映射热更新真bug修复；LonaRPG动态判据+置前变体真机不足（B+C合计3/5），已全部回退，P0仍未关闭。仍为本地版本，未push/Release/签名。

## 1. 发布包瘦身：docs/evidence 不再进安装包（主代理，ponytail最小）
- 根因：`publish.ps1` 此前 `Copy-Item "docs\*"` 把 `docs\evidence`（2010个文件/约436.4MB，绝大多数为真机PNG截图）全部打进发布目录与安装包，导致 Setup 从253MB一路涨到436MB。
- 修复：改成复制 `docs` 下除 `evidence` 外的全部条目（release-notes、设计文档、P0验收等照旧）；`docs\evidence` 仍保留在仓库供审阅/复现，不随发布包分发。恢复UTF-8 BOM兼容PS5.1。
- **效果**：1.87.30 Setup/zip 体积见§6，应显著回落至约原功能包大小；发布输出 `docs\evidence` 不存在；安装/H/UIA验证见§6。

## 2. ponytail-review P2：UnityAdapter不再误删真实短句/UI/对白
（`UnityAdapter.cs` +36/-11、`SelfTest.Unity.cs` +39；ponytail最小）
- 旧规则：任何 `[a-z]\.[a-z]`、任何非I/A单字母、无虚词无标点TitleCase≤6词都当噪声 → 误删 `Press X to continue.`、`Press Z to interact with objects.`、`Visit example.com for more information.`、`Attack Enemy`、`Plan B failed, but we keep moving.`、`Do you know what e.g. means?`、`She graded it a C yesterday.`。
- 新规则：①点号/斜杠路径仅“无虚词且无句末标点”时算噪声（保留example.com/e.g.等句子；`Base Layer.switch view`/`Legacy Shaders/VertexLit`仍过滤）；②单字母仅在无句末标点时按对象名过滤（保留Press X/Z、Plan B、graded a C等句子；`F care`/`b card b`/`B - exit`/`b disc on`仍噪声）；③TitleCase仅含技术词Property/Control/Font/ObjectNameWords时过滤（补ObjectNameWords拦截Glitch Intensity/Perform Screen Shifting/Soft Particles Near/Far Fade/Transition Parameters/Progress等泄漏；ShortUiLabels补attack enemy）。
- **实测**：7条必须保留全部过；15条旧噪声仍0；只读提取回归 **Bastion 226条/223唯一、与旧project按(File,Original) diff 0增0删**（警告365字符/8菜单在）；**A Small Village 100条/87唯一、diff 0增0删**（六菜单在）；SourceLang=en；新增3条自测；集成selftest1475/1475。限制：短TitleCase无标点指令仍靠白名单，新shader/effect名可能需补词表（shortcut注释）。报告 `docs\evidence\unity-noise-retain-fix-2026-12-22.md`。

## 3. ponytail-review P2小修：XUnity命中队列有界 / Godot Excluded统计 / Generic .md清理
报告 `docs\evidence\ponytail-p2-cleanup-2026-12-22.md`，工具 `tools\ponytail-p2-cleanup\`。
- **XUnityBackendServer.cs**：`_hitHistory/_missHistory` 改为单锁 `Queue<string>`，每队列上限512、超限丢最旧；`TryTakeHit/TryTakeMiss`、`LastHit`、累计Hits/Misses语义不变；shortcut注明极端500ms窗口同类事件>512会截最旧逐条日志但LastHit与累计准确。实测：5请求 queuedHits2/queuedMisses3；再200未命中queuedMisses203；总1000未命中→512、1000命中→512、并发1024→512；真实 `xunity-serve --once` 400请求(200命中+200未命中)逐条输出200+200行 exit0；CLI drain模拟500+500全量取出。
- **GodotAdapter.cs/GodotRunCopy.cs（仅统计/写回候选）**：`allGroups/i18nSegs` 过滤 `Excluded`；`FilledTotal/FilledByExt/UnsafeFilledByExt/未写入原因` 不再计Excluded；新增 `ExcludedFilled/ExcludedUnsafeFilled` 与“已排除N条已填译文”告警；`AllByExt/UnsafeAllByExt/覆盖总量` **仍含全部条目**确保覆盖口径不虚低。三份真实样本只读预览哈希未变+历史数字断言PASS：Mobhent 8849/8693已填/7987写/706跳过/46文件；Sachiko1179/1179/657/522/8；BDCC46801/210/210/0/1。合成真实落盘run-copy（2条Excluded已填+1条正常）：filled1/written1/skipped0/total3，排除文件与i18n保持原文，警告正确。真实大包仅只读预览未重跑落盘/启动。
- **GenericAdapter.cs/IEngineAdapter.cs**：`GenericTextFilter.Extensions`移除`.md`；能力/警告/目录说明去掉MD（`LooksLikeDocumentFile`对直接调用仍判文档）；非噪声`dialogue/story.md`不枚举/不产条目/不虚报能力。
- 新增3条自测；代理隔离selftest1478/1478（含Lona候选3条当时未回退），主代理Lona回退后集成1475/1475。

## 4. Godot原生桥M8（experimental）：控制器健壮性矩阵 + 真实空映射热更新bug修复
报告 `docs\evidence\godot-native-bridge-m8-2026-12-22.md`，证据 `tools\compat-godot-native\evidence\m8\`，README/test_controller更新；仍仅experimental/无产品接线。
- **真bug①：坏/空/缺失map热更新**。旧代码真实Mobhent：坏格式/缺失会拒绝，但**空文件被当有效零映射发布**（map_reload_success1/generation2/maps[]），旧译文停止applied、捕获继续。修复 injector.cpp：热重载每个被监视文件至少解析出1条映射，否则拒绝整次更新保留旧表并计errors；不改启动语义/DLL/回填路径。修复后真机Mobhent：坏→空→缺失依次reload_rejected_lines1→2→3，游戏保持running，旧译applied从4继续增长到10→13；恢复有效新映射自动发布应用新译；最终attempts4/success1/errors3、捕获60/60、应用16/16、drop0/bad0/writeerr0、干净卸载存活。
- **真bug②：强杀injector后controller隐藏目标存活**。旧 `health.state=failed` 但 `target_alive=null`，实际目标仍活且DLL仍加载。修复controller：injector异常退出且无报告时也查询目标→`state=failed,target_alive=true,report_ready=false`；不自动杀目标、不伪造报告。
- **健壮性矩阵（真实/模拟）**：
  - 游戏早退（真实pone被外部taskkill）：health `degraded(target_alive=false)`×5→`failed(rc10)`；`stop()`抛 `BridgeError` 带失败报告（alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload=false）；无崩溃、无injector/target残留。
  - stop未start：health=not_started、stop抛not started；stop超时(timeout_s=0.0001)抛超时且injector保留/health仍running，随后stop(15)成功clean；再次stop返回完全相同报告（幂等）。
  - 同实例stop后再次start明确拒绝；复用旧state_dir明确拒绝；两个新实例+新空目录连续运行：pid176、pid46976各 **182/182捕获、applied1/1（自动档）、drop0、clean**，证据目录无冲突。
  - 强杀controller：injector/目标/DLL继续、无报告；手动写`state_dir/stop.control`后存活injector恢复安全卸载（clean/unloaded/alive_after_unload true，捕获181/applied1），随后退出。
  - 强杀injector：目标仍活、DLL仍加载、无报告；修复后health暴露`failed,target_alive=true`；无法自动远程卸载，手动终止目标清除；风险写README/报告。
  - `test_controller` **9 tests OK**（新增超时重试/幂等stop、未start、孤儿目标可见、单实例/新目录、目标早退degraded）。
- **三桶回归最终二进制**：pone4.6两新实例各182捕获/1应用/clean；Mobhent4.7.2无效热更新与恢复轮60捕获/16应用/clean；GoingFlat4.4.1最终复跑32捕获/32消费、applied1/1（`[GTBOX-441] 你是否已年满18周岁？`）、drop0、clean。未重抓OCR（可见证据仍M3–M5）。最终哈希 DLL `D6082F14C88E8B527989DDD28CCBAF85CC4C65A7FE21D3602DC33F312E4BF05A` / injector `63DEE831DCADB0AC2191A49E9C03921DACA86781A24B083E201577FD54AE795F`。
- **风险/未做**：未测真正线程卡死导致injector永不返回的极端超时；未逐一强杀Mobhent/GoingFlat；无守护/自动重启/产品csproj；宿主必须监控并负责写stop.control或终止/重建目标，不能把实验控制器直接当默认产品守护。

## 5. LonaRPG间歇停滞：动态判据+置前变体仍不足3/5，已回退；P0未关闭
报告 `docs\evidence\lonarpg-embed-fix2-2026-12-22.md`；`NativeEmbedSession.cs`/`SelfTest.EmbedDisplay.cs`回退到HEAD（diff空），未进本版。
- **纯动态判据无激活 fix2-r1/r2/r3全失败**：外部等待期窗口一直646宽、CPU0.2~1.3s/WS35~50MB，32.1s超时保底嵌入；r1/r2冻结CPU1.75/0.77s、r3慢爬到t105仍LOADING。
- **关键根因新线索**：Lona被H启动后留在宿主窗口后面时一直早期静默、不自行切全屏；诊断持续激活其RGSS顶层窗后 t21.28自切1926×1100→动态判据“大窗稳定≥2s”embed t23.32→t105到标题(luma88.04/colors317 OCR完整菜单)、关361/947/363ms残留0。裸启bare-3也成功t31.41 luma62.35/283色；裸启3/3成功。
- **变体B首次置前 fix2b**：r1✓超时保底embed33.4,title≤98,luma91.1/colors302；r2✓大窗稳定2.0s+cpu活跃True,embed19.68,title≤98,luma89.44/colors333；r3✗超时保底embed32.82,t112仍LOADING,cpu4.89s/WS102 → 2/3。
- **变体C每250ms置前 fix2c**：r1✓大窗稳定2.1s+cpu活跃True,embed21.59,title≤92,luma88.07/colors271；r2✗大窗稳定2.3s但cpu活跃False,embed25.44,t112仍LOADING ARP6 SKILLS,cpu5.06s/WS101 → 1/2。
- **B+C合计3/5成功，不足5/5/6/6，按约定不采纳已回退**；候选selftest1470/1470仅说明代码Constraint自检，非真机成功；rux/sayoko/hent/mogitate回归未执行（候选失败立即停止）。
- **下一步方向**：不要仅“大窗稳定”即嵌；只在进程CPU持续活跃≥20–25%单核约2s后才嵌入，或此类大工程外部窗到标题后再嵌；仍需≥5–10轮验证。**P0未关闭**。

## 6. 最终交付（待构建补齐）
- 版本1.87.30；主代理集成Rebuild Debug0错误、仓库根+全新隔离数据 selftest **1475/1475 PASS**（round34-selftest-debug/logs selftest-20261222-070842.log）；待Release/Setup/H安装/H selftest/UIA冒烟/commit/dist与瘦身后Setup体积补记。


## 7. 最终交付记录（2026-12-22 07:22）
- 代码提交 `fd2f8f203479552c24b5bdd13ddfa08e0f8482f6`（1.87.30，干净树构建）；docs收尾提交后续补记。
- **瘦身效果实测**：1.87.30发布目录247文件/154.6MB；`dist\GTBox-1.87.30-win-x64\docs\evidence` **不存在**，其余docs（release-notes、P0验收、设计等）照旧保留；GTBox.exe72,119,386B、gtbox-cli.exe75,853,225B正常。Setup **95,696,590B（91.3MB）**、zip **104,849,434B（100MB）**；对比1.87.29 Setup436,563,425B/zip476,900,967B，安装包减少约340.9MB（-78%），恢复至原始功能包量级。
- Debug 1.87.30+源码构建0错误；仓库根+全新隔离数据 selftest **1475/1475 PASS**（selftest-20261222-071310.log，round34-selftest-final）。
- H 安装版（Setup来自干净fd2f8f2）GUI/CLI **1.87.30+fd2f8f20…**；H selftest **1474/1474 PASS**（selftest-20261222-072011.log）；H库 **80条/失效0**；H发布UIA冒烟 **95/95 PASS、6/6页、5/5设置节、exit0**（round34-uia-smoke-H18730一次通过）。
- 两处dist保留 **1.87.29/1.87.30**；dev/main+主仓库clean。**1.87.19–1.87.30均未push GitHub/未Release**（公开最新仍v1.87.18）；未签名。
- 本轮修复为规则/单元/harness/只读样本/实验控制器真机回归；最终H1.87.30只做H selftest+UIA冒烟，未逐款重放；Lona两产品文件已回退未进本版，其P0未关闭；清点仅剩外部隔离Mobhent pid31476已退出壳（HasExited=True/Threads0），无活动GTBox/Game/注入器窗口。
