# GTBox Godot 原生桥 M13 报告：64槽压力/安全矩阵，retired饱和泄漏与raw-map校验修复（2026-12-22）

> 任务 `task-161`（子智能体 `godot-native-bridge-dev`，承 [M12报告](godot-native-bridge-m12-2026-12-22.md)）。**已重新加载并遵循 `ponytail`**：真实矩阵优先，最小修两处边界bug+诊断计数；不加服务/测试后门/产品抽象。仅改 `experimental/godot_bridge/`、`tools/compat-godot-native/evidence/m13`、README、本报告；不改主产品/版本/csproj，未commit/push/Release/签名，未碰原件/H数据，未联网/复制商业GPL；外部副本/真实项目未入仓库。

## 0. 矩阵结论

| 项 | 真实结果 |
|---|---|
| 64条满映射真实运行 | **Justan**：合成map64（35真实观察标签+29 filler），early长稳45s：捕获100/100、非空47全命中 **applied47/47**、35唯一目标/index0..34、drop0/bad0/write0、pinned alloc35/reuses12/release35/left_engine35/retired0、QPC均值11.106µs/最大37.3µs、clean无残留。**Mobhent**：合成map64（20真实观察+44 filler）真机长跑248.61s，784捕获/765applied、drop0/bad0/write0、clean（见下）。 |
| 多轮热重载>16 | **通过：694次整表热更新成功**。Mobhent同进程：`attempts694,success694,errors0,generation1388`，捕获784/消费784、applied765/消费765、drop0/unconsumed0/bad0/write0；`pinned_allocations300,reuses465,release_decremented300,zero_freed282,left_engine18,retired_total282,retired_overflow0,map_snapshot_retries0`；clean。 |
| retired饱和边界 | **发现并最小修bug**：原`kRetiredMax=1024`饱和后丢弃旧缓冲指针，桥初始引用泄漏到进程退出；改为饱和时立即`release_pinned_one(old_data)`安全归还。真实长跑retired_total282<1024，**未实际触发饱和**，修复仅编译/代码审阅，不夸称overflow已实测。 |
| 畸形/超限热更新 | **发现并最小修raw-map校验**。最终injector真实Mobhent依次10类全被拒绝各errors+1，health running旧译继续各+3（8→38）；恢复有效新表自动成功，新译+3；总41applied/drop0/bad0/clean。 |
| 长稳/回归 | Justan45s、Mobhent248.61s均clean无本次残留；四桶verify exit0；25项Python tests OK。 |

## 1. 两处最小修复

### 1.1 [bridge.cpp](../../experimental/godot_bridge/src/bridge.cpp) retired饱和引用泄漏
- 原M12：热替换某槽时旧缓存放`g_retired_data[slot]`，`slot>=1024`只`overflow++`丢指针；旧缓冲的桥初始引用永不递减→引擎释放后仍剩1，进程存活期间泄漏。
- 修：把原卸载释放逻辑提升为`release_pinned_one(ULONG_PTR data)`；饱和分支调用它立即归还桥自己的引用：before>1→仍有引擎引用，--后保留并计left_engine；before==1→free计zero_freed；before<=0不free。未饱和仍retire到卸载，正常路径不变。`kRetiredMax`仍1024。
- 诊断字段`hook_stats`新增`retired_total`（累计进入retire路径）、`retired_overflow`（饱和数，现同时立即归还）、`map_snapshot_retries`；原alloc/reuses/release计数包含运行时提前归还+卸载。编译exit0；真实长跑overflow0。
- **验证限制**：Python单测不直接调C++；饱和路径未实际触发，只编译/逻辑验证，无测试后门。

### 1.2 [injector.cpp](../../experimental/godot_bridge/src/injector.cpp) raw map歧义/重复/控制字节
- 原`encode_maps_utf8`仅长度/空/总数；重复key（binary first match隐式first-wins）、目标含第二个`=>`（`08:00=>A=>B`）、控制字节/NUL会进入共享表。
- 修（setup与热更新共用）：额外拒绝from/to含`=>`、含<0x20或0x7f控制字节、与前面条目重复的原始from。原from<128/to<256/≤64/坏UTF8/空/总数检查保留。project_to_map产物本已满足不受影响；最终二进制真实矩阵证明重复key与额外`=>`被拒绝。

## 2. 真实矩阵证据

### 2.1 Justan 64条 map 长稳45s
证据 [runs/justan-full64](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m13/runs/justan-full64)；合成项目/地图[ maps](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m13/maps) `justan-full64.project.json`/`.map`（64条2938B SHA `BDCC3FD0…0B5C`）。target_pid23840，early模式`ready_timeout_s=60`，shm_layout_version3，report `translation_maps_configured`64条。捕获100=消费100；非空47事件/35唯一全部命中，**applied47=47**，所有35槽各分配一次+12复用，index0..34；drop0/unconsumed0/bad0/write0；QPC均值11.106µs/最大37.3µs；`retired_total0,overflow0,snapshot_retries0`；`pinned_allocations35,pinned_reuses12,release35,zero0,left_engine35`；`alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload=true`，clean无残留。filler29未出现属预期。无新OCR（M12相同35标签/译文已RapidOCR五项中文；M13不宣称新OCR）。

### 2.2 Mobhent 64条 map长跑+694次热更新（测试host中途文件PermissionError）
证据[runs/hot-churn-partial](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m13/runs/hot-churn-partial)；合成64条map2535B SHA `051C4C71…AAD5`（20真实观察+44filler）。真实controller启动pid23684，shm_layout_version3；脚本每~0.2s原子改写同文件全64条译文前缀`[R{seq}]`，持续248.61s。
- 运行结果：capture产生=消费784，applied=消费765全部成功（每轮R标记变化；`pinned_allocations300`不同缓存分配+`reuses465`=765），drop0/unconsumed0/bad0/write0；`map_reload_attempts694,success694,errors0,generation1388`——真实整表64条替换694轮。
- hook_stats最终：`pinned_allocations300,pinned_reuses465,pinned_release_decremented300,pinned_release_zero_freed282,pinned_release_left_to_engine18,retired_total282,retired_overflow0,map_snapshot_retries0`。解释：300=活跃缓存+退休，每次变更仅实际被调用的映射槽退休旧缓冲（282），不是64×694；释放总数300=alloc300，zero_freed282+left_engine18=300（282已无引擎引用free，18当前仍被Label持有）。**282<1024，饱和未触发**；按~1.13/s自然达1024约15min，本轮未等。
- 测试host在写/替换临时map约600+次后遇一次Windows `PermissionError(13)`未捕获退出（很可能并行文件安全扫描/瞬时共享），不是桥崩溃：桥仍运行无drop/bad。人工写`session/stop.control`后injector正常clean、报告写入：`alive_after_observe/unload_worker_clean/module_unloaded/alive_after_unload/terminated_by_test_harness=true`；归档`error.json`,`injection.json`。未改脚本重试/未自动清理，属host边界（同M8 controller被强杀需stop.control恢复）。

### 2.3 Mobhent最终二进制真实10类畸形/超限热更新
证据[runs/malformed-hot](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m13/runs/malformed-hot)，脚本`malformed_hot.py`；target_pid13092，初始旧表3条`[OLD]`稳定applied8后依次写入：

| 序 | 输入 | 结果 |
|---:|---|---|
|1|非法UTF-8字节`\xff\xfe\xfd`|errors+1，旧译+3，running|
|2|缺`=>`|errors+1，旧译+3，running|
|3|目标含额外`=>`（`08:00=>A=>B`）|**M13修复拒绝**，errors+1，旧译+3，running|
|4|重复key不同译文|**M13修复拒绝**，errors+1，旧译+3，running|
|5|65条超限|errors+1，旧译+3，running|
|6|from128字节|errors+1，旧译+3，running|
|7|to256字节|errors+1，旧译+3，running|
|8|空文件|errors+1，旧译+3，running|
|9|仅注释/空行|errors+1，旧译+3，running|
|10|缺失文件|errors+1，旧译+3，running|
|恢复|有效新表3条`[NEW]`|success+1，新译+3生效，旧译停止增长|

总计capture产生=消费76，applied41（旧8→38继续旧值+新3）；最终`map_reload_attempts11,success1,errors10,generation2`，drop0/unconsumed0/bad0/write0，QPC均值12.824µs/最大41.3µs；`pinned_allocations5,pinned_reuses36,release_decremented5,zero_freed2,left_engine3,retired_total2,overflow0,snapshot_retries0`；全部alive/unload clean，无残留。10类逐次1:1拒绝，旧表持续工作，无崩溃，恢复有效后成功。

## 3. 测试/回归/最终哈希
- 25项Python tests OK（run_project9+project_to_map6+controller10；[unit-tests.txt](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m13/tests/unit-tests.txt)）；Python源码未改，project_to_map仍`EA905FE2…B3475`。
- 四桶verify exit0（[four-bucket-verify.txt](E:/Downloads/DeepSeek/GTBox/tools/compat-godot-native/evidence/m13/tests/four-bucket-verify.txt)）。Justan45s/Mobhent长跑用诊断修复后、injector校验修复前构建（DLL源码相同）；最终重建后的真实10类畸形矩阵与四桶verify使用最终哈希。pone/GoingFlat本轮仅verify未真机。
- 最终产物：DLL `567D88B6FC5F02F3007C28A43BAAC38649E65FA6130F42443FE3DD3F551CCC3F`（27648B）；injector `6E58CCD49C90066D11C73D78E7386C7AA6E25A1C9858F610F8563474AFB0C1D2`（421888B）；`src/bridge.cpp` `416BA30D…7EEF`；`src/injector.cpp` `CFDD2D0C…68E5`；mobhent-full64.map `051C4C71…AAD5`；justan-full64.map `BDCC3FD0…0B5C`。诊断构建DLL哈希`17E74B1D…9FFD`仅因重建时间戳/非确定哈希不同，源码相同。

## 4. 未验/边界
1. retired饱和修复**未真实触发overflow**（retired282<1024），没有饱和后free计数实测；只有代码逻辑/编译。未加测试后门/缩小常量。
2. 长跑由测试host PermissionError中途退出，人工stop.control后clean；host自动异常清理未走，未重跑更长轮。真实长跑并非64槽全部被调用（filler未出现），是64条map实际触达动态标签+高频全表替换。
3. raw map现在拒绝任何重复key（无论同/异译文）及内部tab等控制字节，比之前更严；正常project_to_map生成物不受影响。仅Label/长度/规范化/控件截断边界同M10–M12。
4. 未接产品/版本/csproj、无commit/push/真实Provider/网络；Justan/Mobhent真机，pone/GoingFlat仅verify。

> 回执：本轮已重新加载并遵循`ponytail`；实际发现修2处边界缺陷，真实完成64条运行、694轮热更新、10类畸形拒绝旧表稳定、长稳clean；未触发的饱和分支明确不夸称。
