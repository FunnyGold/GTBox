using System.ComponentModel;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using GTBox.App;
using GTBox.Core;
using GTBox.Core.Assets;
using GTBox.Core.Models;
using GTBox.Core.Proofread;
using GTBox.Core.Storage;
using GTBox.Core.Translation;

// 杂项低项 F-18/F-25/F-26/F-27/F-28/F-29/F-31 隔离回归（仅系统临时目录；不碰真实数据/外网/真实 Key）
Console.OutputEncoding = Encoding.UTF8;
var root = Path.Combine(Path.GetTempPath(), "GTBoxMiscFixTest-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..6]);
Directory.CreateDirectory(root);
AppPaths.Initialize(root);
int pass = 0, fail = 0;
void Check(string name, bool ok, string detail = "")
{
    if (ok) { pass++; Console.WriteLine("[PASS] " + name + (detail.Length > 0 ? " | " + detail : "")); }
    else { fail++; Console.WriteLine("[FAIL] " + name + (detail.Length > 0 ? " | " + detail : "")); }
}
void SetProject(MainViewModel vm, TranslationProject p) => typeof(MainViewModel).GetProperty(nameof(MainViewModel.Project))!.SetValue(vm, p);
TranslationProject Make(string id, params (string original, string translated)[] pairs)
{
    var p = new TranslationProject { GameId = id, GameTitle = "Misc-" + id, EngineId = "mv", SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo" };
    var i = 0;
    foreach (var (o, t) in pairs)
    {
        p.Segments.Add(new Segment { Id = "s" + i, File = "Map001.json", Locator = "loc" + i, Original = o, Translated = t, Kind = "message" });
        i++;
    }
    return p;
}
async Task WaitUntil(Func<bool> cond, int ms = 4000)
{
    var sw = System.Diagnostics.Stopwatch.StartNew();
    while (!cond() && sw.ElapsedMilliseconds < ms) await Task.Delay(25);
}
MainViewModel? vmRef = null;
TranslationProject? projectRef = null;
try
{
    // ═════════ F-18：RefreshStats 统一通知 TmStatusText ═════════
    Console.WriteLine("\n== F-18：TM 状态绑定刷新 ==");
    {
        var p = Make("misc-f18", ("a", "猫"), ("b", "狼"));
        var vm = new MainViewModel(new HarnessUi());
        SetProject(vm, p);
        var changed = new List<string?>();
        ((INotifyPropertyChanged)vm).PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        var refresh = typeof(MainViewModel).GetMethod("RefreshStats", BindingFlags.NonPublic | BindingFlags.Instance)!;
        refresh.Invoke(vm, null);
        Check("F-18：刷新统计时通知 TmStatusText（翻译完成/剪贴板/OCR/回填等统一路径）", changed.Contains(nameof(MainViewModel.TmStatusText)), string.Join(",", changed));
        changed.Clear();
        vm.FindReplaceFind = "猫"; vm.FindReplaceWith = "旺";
        var pv = await vm.ApplyFindReplaceAsync(vm.FindReplacePreviewForDefaultScope());
        Check("F-18：查找替换应用后的统计刷新同样通知 TmStatusText", pv.Success && changed.Contains(nameof(MainViewModel.TmStatusText)), pv.Summary);
        Check("F-18：TmStatusText 仍反映已存/命中状态", vm.TmStatusText.StartsWith("翻译记忆："), vm.TmStatusText);
        vm.OnClosing();
    }

    // ═════════ F-25：默认范围=整个项目；可切回当前筛选；旧无参语义保留 ═════════
    Console.WriteLine("\n== F-25：查找替换范围 ==");
    {
        var id = "misc-f25-a";
        var p = Make(id, ("一", "猫一"), ("二", "猫二"), ("三", ""));
        ProjectStore.Save(p);
        var loaded = ProjectStore.Load(id)!;
        var vm = new MainViewModel(new HarnessUi());
        SetProject(vm, loaded);
        vm.FilterIndex = 2; // 仅已译：仅显示前两条（未译第三条不在 Segments）
        var visible = vm.Segments.Count;
        vm.FindReplaceFind = "猫"; vm.FindReplaceWith = "咪";
        Check("F-25：默认范围开关为整个项目；说明醒目", vm.FindReplaceScopeAllProject && vm.FindReplaceScopeText.Contains("整个项目"), vm.FindReplaceScopeText);
        var pv = vm.FindReplacePreviewForDefaultScope();
        Check("F-25：默认全项目预览 3 条（跳过未译 1 条、命中筛选外已译 2 条）且无子集警告",
            visible == 2 && pv.ScannedSegments == 3 && pv.AffectedSegments == 2 && pv.TotalMatches == 2 && pv.SkippedUntranslated == 1 && pv.Warnings.Count == 0 && vm.FindReplaceScopeWarning == "",
            $"visible={visible} scanned={pv.ScannedSegments} affected={pv.AffectedSegments} skipped={pv.SkippedUntranslated} warn={vm.FindReplaceScopeWarning} | {vm.FindReplaceSummary}");
        var res = await vm.ApplyFindReplaceAsync();
        Check("F-25：预览/应用同一全集并保存：筛选外条目也替换、未译保持空",
            res.Success && loaded.Segments[0].Translated == "咪一" && loaded.Segments[1].Translated == "咪二" && loaded.Segments[2].Translated == "" &&
            ProjectStore.Load(id)!.Segments[1].Translated == "咪二", res.Summary);
        vm.OnClosing();

        // 命令入口默认全项目（旧 Shell 绑定路径）
        var vmCmd = new MainViewModel(new HarnessUi());
        SetProject(vmCmd, p);
        vmCmd.FilterIndex = 2;
        vmCmd.FindReplaceFind = "猫"; vmCmd.FindReplaceWith = "喵";
        ((System.Windows.Input.ICommand)vmCmd.FindReplacePreviewCommand).Execute(null);
        Check("F-25：FindReplacePreviewCommand 走默认全项目入口", vmCmd.LastFindReplacePreview is { ScannedSegments: 3, AffectedSegments: 2 } && vmCmd.LastFindReplacePreview.Warnings.Count == 0,
            vmCmd.FindReplaceScopeText);
        vmCmd.OnClosing();

        // 可选的当前筛选范围 + 切换使待应用预览失效 + 旧无参语义兼容
        var vmF = new MainViewModel(new HarnessUi());
        SetProject(vmF, p);
        vmF.FilterIndex = 2;
        vmF.FindReplaceFind = "猫"; vmF.FindReplaceWith = "喵";
        var legacy = vmF.FindReplacePreview();
        Check("F-25：旧无参 FindReplacePreview() 语义保留（当前筛选 2 条 + 子集警告）",
            legacy.ScannedSegments == 2 && legacy.Warnings.Any(w => w.Contains("仅是界面筛选后的 2")) && vmF.FindReplaceScopeWarning.Contains("仅是界面筛选后的 2"), vmF.FindReplaceSummary);
        vmF.FindReplaceScopeAllProject = false;
        var pvF = vmF.FindReplacePreviewForDefaultScope();
        Check("F-25：切换为当前筛选范围后只预览可见 2 条并给醒目警告",
            pvF.ScannedSegments == 2 && pvF.AffectedSegments == 2 && pvF.Warnings.Any(w => w.Contains("仅是界面筛选后的 2")) && vmF.FindReplaceScopeText.Contains("当前筛选"),
            vmF.FindReplaceScopeText);
        vmF.FindReplaceScopeAllProject = true;
        Check("F-25：切换范围使旧待应用预览失效", !vmF.HasPendingFindReplacePreview, vmF.FindReplaceSummary);
        var back = vmF.FindReplacePreviewForDefaultScope();
        Check("F-25：切回默认后再次为全项目 3 条、无子集警告", back.ScannedSegments == 3 && back.AffectedSegments == 2 && back.Warnings.Count == 0, vmF.FindReplaceScopeText);
        vmF.OnClosing();

        // >3000 条：不被列表显示上限截断
        var idBig = "misc-f25-big";
        var big = new TranslationProject { GameId = idBig, GameTitle = "big", EngineId = "mv", SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo" };
        for (var i = 0; i < 3007; i++)
            big.Segments.Add(new Segment { Id = "s" + i, File = "Map001.json", Locator = "L" + i, Original = "o" + i, Translated = "猫" + i, Kind = "message" });
        ProjectStore.Save(big);
        var bigLoaded = ProjectStore.Load(idBig)!;
        var vmBig = new MainViewModel(new HarnessUi());
        SetProject(vmBig, bigLoaded);
        vmBig.FilterIndex = 0;
        vmBig.FindReplaceFind = "猫"; vmBig.FindReplaceWith = "咪";
        var pvBig = vmBig.FindReplacePreviewForDefaultScope();
        Check("F-25：项目 3007 条时界面仅显示 3000 条，但默认预览扫描全量 3007 条",
            vmBig.Segments.Count == 3000 && pvBig.ScannedSegments == 3007 && pvBig.AffectedSegments == 3007 && pvBig.TotalMatches == 3007 && pvBig.Warnings.Count == 0,
            $"visible={vmBig.Segments.Count} scanned={pvBig.ScannedSegments} affected={pvBig.AffectedSegments}");
        var resBig = await vmBig.ApplyFindReplaceAsync();
        Check("F-25：应用后第 3007 条（显示上限之外）也已替换并落盘",
            resBig.Success && resBig.AppliedSegments == 3007 && bigLoaded.Segments[3006].Translated == "咪3006" && ProjectStore.Load(idBig)!.Segments[3006].Translated == "咪3006",
            $"applied={resBig.AppliedSegments} last={bigLoaded.Segments[3006].Translated}");
        vmBig.OnClosing();
    }

    // ═════════ F-26：重复 Segment.Id 的单条撤销定位 ═════════
    Console.WriteLine("\n== F-26：重复 Id 单条撤销 ==");
    {
        var id = "misc-f26";
        var p = new TranslationProject { GameId = id, GameTitle = "dup", EngineId = "mv", SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo" };
        p.Segments.Add(new Segment { Id = "dup", File = "Map001.json", Locator = "L1", Original = "o1", Translated = "旧A" });
        p.Segments.Add(new Segment { Id = "dup", File = "Map002.json", Locator = "L2", Original = "o2", Translated = "旧B" });
        p.Segments.Add(new Segment { Id = "uniq", File = "Map002.json", Locator = "L3", Original = "o3", Translated = "旧U" });
        ProjectStore.Save(p);
        var loaded = ProjectStore.Load(id)!;
        var a = loaded.Segments[0]; var b = loaded.Segments[1]; var u = loaded.Segments[2];
        var vm = new MainViewModel(new HarnessUi());
        SetProject(vm, loaded);
        vm.CommitTranslationEdit(a, "新A");
        vm.CommitTranslationEdit(b, "新B");
        vm.CommitTranslationEdit(u, "新U");
        await vm.SaveProofreadChangesAsync(); // Commit 不自动写盘（Shell 防抖），先落盘以便确认后续操作不改磁盘
        vm.ProofreadSelectedSegment = null;
        var cmd = vm.UndoLastTranslationEditCommand;
        Check("F-26：裸字符串 'dup' 有重复 Id 时命令不可执行（不猜第一条）", !cmd.CanExecute("dup"), $"CanExecute={cmd.CanExecute("dup")}");
        ((System.Windows.Input.ICommand)cmd).Execute("dup");
        await Task.Delay(120);
        Check("F-26：执行重复 Id 字符串不会误撤销任何一条，也不改磁盘", a.Translated == "新A" && b.Translated == "新B" && vm.GetTranslationEditHistoryCount(a) == 1 && vm.GetTranslationEditHistoryCount(b) == 1 &&
            ProjectStore.Load(id)!.Segments[0].Translated == "新A" && ProjectStore.Load(id)!.Segments[1].Translated == "新B", vm.StatusText);
        vm.ProofreadSelectedSegment = b;
        Check("F-26：有重复 Id 时字符串参数优先当前选中的对象（segB 可撤销）", cmd.CanExecute("dup"), vm.LastTranslationEditUndo);
        ((System.Windows.Input.ICommand)cmd).Execute("dup");
        await WaitUntil(() => b.Translated == "旧B" && vm.GetTranslationEditHistoryCount(b) == 0 && !vm.IsProofreadBusy && ProjectStore.Load(id)!.Segments[1].Translated == "旧B");
        Check("F-26：撤销的确实是选中的第二条而非首条", b.Translated == "旧B" && a.Translated == "新A" && vm.GetTranslationEditHistoryCount(b) == 0 && vm.GetTranslationEditHistoryCount(a) == 1 &&
            ProjectStore.Load(id)!.Segments[1].Translated == "旧B" && ProjectStore.Load(id)!.Segments[0].Translated == "新A", $"a={a.Translated} b={b.Translated}");
        Check("F-26：Segment 对象参数仍优先（选中 B 时传 A 对象可撤销 A）", cmd.CanExecute(a), $"CanExecute(a)={cmd.CanExecute(a)}");
        ((System.Windows.Input.ICommand)cmd).Execute(a);
        await WaitUntil(() => a.Translated == "旧A" && vm.GetTranslationEditHistoryCount(a) == 0 && !vm.IsProofreadBusy && ProjectStore.Load(id)!.Segments[0].Translated == "旧A");
        Check("F-26：撤销对象 A 精准恢复旧A，B 保持旧B", a.Translated == "旧A" && b.Translated == "旧B" && vm.GetTranslationEditHistoryCount(a) == 0, $"a={a.Translated} b={b.Translated}");
        vm.ProofreadSelectedSegment = null;
        Check("F-26：唯一 Id 的旧字符串参数仍兼容", cmd.CanExecute("uniq"), vm.StatusText);
        ((System.Windows.Input.ICommand)cmd).Execute("uniq");
        await WaitUntil(() => u.Translated == "旧U" && vm.GetTranslationEditHistoryCount(u) == 0 && !vm.IsProofreadBusy && ProjectStore.Load(id)!.Segments[2].Translated == "旧U");
        Check("F-26：唯一 Id 字符串撤销成功并落盘", u.Translated == "旧U" && ProjectStore.Load(id)!.Segments[2].Translated == "旧U", u.Translated);
        var foreign = new Segment { Id = "uniq", Original = "x", Translated = "新U" };
        vm.CommitTranslationEdit(u, "新U2");
        vm.ProofreadSelectedSegment = u;
        Check("F-26：不属于当前项目的同名 Segment 对象被拒绝（不回退到选中项）", !cmd.CanExecute(foreign), vm.LastTranslationEditUndo);
        vm.OnClosing();
    }

    // ═════════ F-29：资产包策略映射（VM） + 资产包导入遵循仅新增/范围（Core） ═════════
    Console.WriteLine("\n== F-29：资产包导入尊重仅新增/范围 ==");
    {
        var vm = new MainViewModel(new HarnessUi());
        vm.GlossaryImportAddOnly = true; vm.GlossaryImportScopeIndex = 1;
        var s1 = vm.DefaultAssetPackImportStrategy();
        Check("F-29：仅新增=true + 范围只全局 → skip/global", s1.GlossaryConflict == "skip" && s1.GlossaryScope == "global" && s1.TmScope == "project", $"{s1.GlossaryConflict}/{s1.GlossaryScope}");
        vm.GlossaryImportAddOnly = false; vm.GlossaryImportScopeIndex = 2;
        var s2 = vm.DefaultAssetPackImportStrategy(true);
        Check("F-29：仅新增=false + 范围只本游戏 → overwrite/project + DryRun", s2.GlossaryConflict == "overwrite" && s2.GlossaryScope == "project" && s2.DryRun, $"{s2.GlossaryConflict}/{s2.GlossaryScope}");
        vm.GlossaryImportScopeIndex = 0;
        var s3 = vm.DefaultAssetPackImportStrategy();
        Check("F-29：范围全部 → all，冲突策略随仅新增", s3.GlossaryScope == "all" && s3.GlossaryConflict == "overwrite", $"{s3.GlossaryConflict}/{s3.GlossaryScope}");
        vm.OnClosing();

        // Core：用真实 .gtbpack 验证 skip/global 与 overwrite/project 的策略确实作用于导入
        var pack = Path.Combine(root, "misc-f29.gtbpack");
        var src = Make("misc-src", ("原文A", "译文A"));
        src.GameId = "misc-src-game";
        var glSrc = new GlossaryStore();
        glSrc.Entries.Add(new GlossaryEntry { Source = "全局词", Target = "全局译", Enabled = true, Origin = "manual", GameId = "" });
        glSrc.Entries.Add(new GlossaryEntry { Source = "项目词", Target = "项目译", Enabled = true, Origin = "manual", GameId = "misc-src-game" });
        glSrc.Save();
        var tmSrc = new TranslationMemoryStore(Path.Combine(root, "tm-src.json"));
        AssetPack.Export(pack, src, glSrc, tmSrc);

        var glDst = new GlossaryStore();
        glDst.Load();
        glDst.Entries.Clear();
        var tmDst = new TranslationMemoryStore(Path.Combine(root, "tm-dst.json"));
        // 先放一条目标项目的旧术语（同原文同作用域冲突）
        glDst.Entries.Add(new GlossaryEntry { Source = "项目词", Target = "旧项目译", Enabled = true, Origin = "manual", GameId = "misc-dst-game" });
        glDst.Save();
        var r1 = AssetPack.Import(pack, glDst, tmDst, new AssetPackImportStrategy { GlossaryConflict = "skip", GlossaryScope = "global", TmScope = "project", CurrentGameId = "misc-dst-game" });
        Check("F-29 Core：skip/global → 只新增全局词、项目级范围外跳过、旧项目词未被覆盖",
            r1.GlossaryAdded == 1 && r1.GlossaryScopeSkipped == 1 && r1.GlossaryUpdated == 0 &&
            glDst.Entries.Any(e => e.Source == "全局词" && e.GameId == "") && glDst.Entries.Single(e => e.Source == "项目词").Target == "旧项目译" && glDst.Entries.Count == 2,
            r1.Summary);
        Check("F-29 Core：结果与摘要携带生效策略（仅新增/只全局）", r1.GlossaryConflictPolicy == "skip" && r1.GlossaryScopePolicy == "global" && r1.Summary.Contains("仅新增") && r1.Summary.Contains("只全局"), r1.Summary);
        var r2 = AssetPack.Import(pack, glDst, tmDst, new AssetPackImportStrategy { GlossaryConflict = "overwrite", GlossaryScope = "project", TmScope = "project", CurrentGameId = "misc-dst-game" });
        Check("F-29 Core：overwrite/project → 覆盖未锁定的旧项目词、全局级范围外跳过",
            r2.GlossaryUpdated == 1 && r2.GlossaryScopeSkipped == 1 && r2.GlossaryAdded == 0 &&
            glDst.Entries.Single(e => e.Source == "项目词").Target == "项目译" && glDst.Entries.Single(e => e.Source == "全局词").Target == "全局译" && glDst.Entries.Count == 2,
            r2.Summary);
        Check("F-29 Core：结果与摘要携带生效策略（覆盖/只项目级）", r2.GlossaryConflictPolicy == "overwrite" && r2.GlossaryScopePolicy == "project" && r2.Summary.Contains("覆盖未锁定条目") && r2.Summary.Contains("只项目级") && r2.ArchiveSha256.Length == 64, r2.Summary);
    }

    // ═════════ F-27 / F-28：补丁计数互斥 + 精确/按原文回填分项与风险提示 ═════════
    Console.WriteLine("\n== F-27/F-28：补丁包计数与回填提示 ==");
    {
        string Sha(byte[] b) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b)).ToLowerInvariant();
        byte[] Enc(string s) => new UTF8Encoding(false).GetBytes(s);
        var packDir = Path.Combine(root, "patchpacks"); Directory.CreateDirectory(packDir);
        TranslationProject SrcFor(string name)
        {
            var s = Make("misc-psrc-" + name, ("种子", "种子译"));
            return s;
        }
        // 用 GamePatch.Export 生成合法包骨架，再改写 translations.jsonl/manifest.files（与现有 harness 相同）
        string MakePack(string name, params (string file, string locator, string original, string translated)[] rows)
        {
            var path = Path.Combine(packDir, name + ".gtboxpatch");
            GamePatch.Export(path, SrcFor(name));
            var entries = new Dictionary<string, byte[]>();
            using (var zip = ZipFile.OpenRead(path))
                foreach (var e in zip.Entries)
                {
                    using var ms = new MemoryStream(); using var es = e.Open(); es.CopyTo(ms); entries[e.FullName] = ms.ToArray();
                }
            var sb = new StringBuilder();
            foreach (var r in rows)
                sb.Append(new JsonObject { ["original"] = r.original, ["translated"] = r.translated, ["file"] = r.file, ["locator"] = r.locator, ["kind"] = "message" }.ToJsonString()).Append('\n');
            var tb = Enc(sb.ToString());
            entries["translations.jsonl"] = tb;
            var man = JsonNode.Parse(Encoding.UTF8.GetString(entries["manifest.json"]))!.AsObject();
            man["files"] = new JsonArray(new JsonObject { ["path"] = "translations.jsonl", ["size"] = tb.LongLength, ["sha256"] = Sha(tb) });
            man["entryCount"] = rows.Length;
            entries["manifest.json"] = Enc(man.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            if (File.Exists(path)) File.Delete(path);
            using (var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
                foreach (var kv in entries) { var e = zip.CreateEntry(kv.Key, CompressionLevel.Optimal); using var s = e.Open(); s.Write(kv.Value, 0, kv.Value.Length); }
            return path;
        }
        TranslationProject TargetFor(string name)
        {
            var t = Make("misc-ptgt-" + name, ("a", ""));
            t.Segments.Clear();
            t.Segments.Add(new Segment { Id = "t0", File = "A.json", Locator = "L1", Original = "同原文", Translated = "" });
            t.Segments.Add(new Segment { Id = "t1", File = "B.json", Locator = "L2", Original = "同原文", Translated = "旧译一" });
            t.Segments.Add(new Segment { Id = "t2", File = "A.json", Locator = "L3", Original = "同原文", Translated = "旧译二" });
            return t;
        }
        var pSkip = MakePack("misc-skip",
            ("A.json", "L1", "同原文", "新A"),
            ("X.json", "LX", "同原文", "新A"));
        var tSkip = TargetFor("skip");
        var pvSkip = GamePatch.Preview(pSkip, tSkip, new GamePatchImportStrategy { ExistingPolicy = "skipExisting" });
        Check("F-27 skip：精确行填充 s0 后，泛匹配行再命中 s0 不再重复计入 Same；集合互斥",
            pvSkip.Matched == 2 && pvSkip.MatchedExact == 1 && pvSkip.MatchedByOriginalFallback == 1 && pvSkip.Filled == 1 && pvSkip.Updated == 0 && pvSkip.AlreadySame == 0 && pvSkip.ExistingKept == 2 &&
            pvSkip.Filled + pvSkip.Updated + pvSkip.AlreadySame + pvSkip.ExistingKept == 3 && pvSkip.ChangedSegments == 1 && pvSkip.Filled + pvSkip.Updated == pvSkip.ChangedSegments,
            $"M={pvSkip.Matched} exact={pvSkip.MatchedExact} fb={pvSkip.MatchedByOriginalFallback} F={pvSkip.Filled} U={pvSkip.Updated} K={pvSkip.ExistingKept} S={pvSkip.AlreadySame} changed={pvSkip.ChangedSegments}");
        Check("F-28 预检：精确匹配 1 行 / 按原文回填 1 行 + 影响段数分项",
            pvSkip.ExactMatchedSegments == 1 && pvSkip.FallbackMatchedSegments == 3 && pvSkip.FallbackChangedSegments == 1 &&
            pvSkip.Summary.Contains("精确匹配(File+Locator) 1 行 / 按原文回填 1 行") && pvSkip.Summary.Contains("精确匹配命中 1 段；按原文回填命中 3 段，其中预计写入 1 段"),
            pvSkip.Summary);
        Check("F-28 预检：跨文件/位置不同/多候选/同原文多译文风险分项与警告",
            pvSkip.FallbackCrossFileRows == 1 && pvSkip.FallbackCrossLocatorRows == 1 && pvSkip.FallbackMultiCandidateRows == 1 && pvSkip.FallbackAmbiguousRows == 1 &&
            pvSkip.Summary.Contains("风险提示") && pvSkip.Summary.Contains("跨文件 1 行") && pvSkip.Summary.Contains("位置(Locator)不同 1 行") && pvSkip.Summary.Contains("一行命中多段 1 行") && pvSkip.Summary.Contains("同原文已有多种译文 1 行"),
            pvSkip.Summary);
        var imSkip = await GamePatch.ImportAsync(pSkip, tSkip, new GamePatchImportStrategy { ExistingPolicy = "skipExisting" }, persist: _ => Task.FromResult(true));
        Check("F-27/F-28 导入：skipExisting 统计与预检一致、已写入分项与风险提示存在、译文正确",
            imSkip.Saved && imSkip.MatchedExact == 1 && imSkip.MatchedByOriginalFallback == 1 && imSkip.Filled == 1 && imSkip.AlreadySame == 0 && imSkip.ExistingKept == 2 &&
            tSkip.Segments[0].Translated == "新A" && tSkip.Segments[1].Translated == "旧译一" && tSkip.Segments[2].Translated == "旧译二" &&
            imSkip.Summary.Contains("已写入 1 段") && imSkip.Summary.Contains("风险提示"), imSkip.Summary);

        var pOver = MakePack("misc-over",
            ("A.json", "L1", "同原文", "新A"),
            ("X.json", "LX", "同原文", "新A"));
        var tOver = TargetFor("over");
        var pvOver = GamePatch.Preview(pOver, tOver, new GamePatchImportStrategy { ExistingPolicy = "overwriteExisting" });
        Check("F-27 overwrite：s0 先填后同不再重复计 Same；最终 Filled=1/Updated=2/Kept=0/Same=0 且互斥一致",
            pvOver.Matched == 2 && pvOver.MatchedExact == 1 && pvOver.MatchedByOriginalFallback == 1 && pvOver.Filled == 1 && pvOver.Updated == 2 && pvOver.ExistingKept == 0 && pvOver.AlreadySame == 0 &&
            pvOver.ExistingChanged == 2 && pvOver.ChangedSegments == 3 && pvOver.FallbackMatchedSegments == 3 && pvOver.FallbackChangedSegments == 3,
            $"F={pvOver.Filled} U={pvOver.Updated} K={pvOver.ExistingKept} S={pvOver.AlreadySame} changed={pvOver.ChangedSegments}");
        var imOver = await GamePatch.ImportAsync(pOver, tOver, new GamePatchImportStrategy { ExistingPolicy = "overwriteExisting" }, persist: _ => Task.FromResult(true));
        Check("F-27 overwrite 导入：三条均为新A，统计与预检一致且 Filled+Updated==ChangedSegments",
            imOver.Saved && imOver.Filled == 1 && imOver.Updated == 2 && imOver.AlreadySame == 0 && imOver.ChangedSegments == 3 && tOver.Segments.All(s => s.Translated == "新A") && imOver.Filled + imOver.Updated == imOver.ChangedSegments,
            imOver.Summary);

        // 原先已是“已相同”，随后被另一同原文行覆盖：单一状态应从 Same 转为 Updated
        var tSame = TargetFor("same-to-over");
        tSame.Segments[1].Translated = "新A"; // 精确行将相同；泛匹配行也是新A → 实际上 same；改造成覆盖需另一个译文
        tSame.Segments[1].Translated = "旧译一";
        var pSame = MakePack("misc-same2",
            ("A.json", "L1", "同原文", "新A"),
            ("B.json", "L2", "同原文", "新A"),
            ("X.json", "LX", "同原文", "新A"));
        var pvSame = GamePatch.Preview(pSame, tSame, new GamePatchImportStrategy { ExistingPolicy = "overwriteExisting" });
        Check("F-27 先精确相同后被泛匹配覆盖：s1 不残留 Same（Updated=2/Filled=1/Same=0）",
            pvSame.MatchedExact == 2 && pvSame.MatchedByOriginalFallback == 1 && pvSame.Filled == 1 && pvSame.Updated == 2 && pvSame.AlreadySame == 0 && pvSame.ExistingChanged == 2 && pvSame.ChangedSegments == 3,
            $"exact={pvSame.MatchedExact} fb={pvSame.MatchedByOriginalFallback} F={pvSame.Filled} U={pvSame.Updated} S={pvSame.AlreadySame} K={pvSame.ExistingKept}");
        // 全精确命中时不应出现回填风险提示
        var pExact = MakePack("misc-exact", ("A.json", "L1", "同原文", "新A"), ("B.json", "L2", "旧原文B", "新B"), ("A.json", "L3", "旧原文C", "新C"));
        var tExact = TargetFor("exact");
        tExact.Segments[0].Original = "同原文"; tExact.Segments[1].Original = "旧原文B"; tExact.Segments[2].Original = "旧原文C";
        var pvExact = GamePatch.Preview(pExact, tExact);
        Check("F-28：全部精确匹配时回填=0、无回填风险提示", pvExact.MatchedExact == 3 && pvExact.MatchedByOriginalFallback == 0 && pvExact.FallbackMatchedSegments == 0 && pvExact.Summary.Contains("按原文回填 0 行") && !pvExact.Summary.Contains("风险提示"), pvExact.Summary);
    }

    // ═════════ F-31：RetryCount 实际消费钳制 0..10 ═════════
    Console.WriteLine("\n== F-31：RetryCount 钳制 ==");
    {
        var service = new TranslationService();
        var pendingType = typeof(TranslationService).GetNestedType("PendingItem", BindingFlags.NonPublic)!;
        var listType = typeof(List<>).MakeGenericType(pendingType);
        var pending = (System.Collections.IList)Activator.CreateInstance(listType)!;
        pending.Add(Activator.CreateInstance(pendingType, new object?[] { new Segment { Id = "x", Original = "hello", Translated = "" }, "hello", new Dictionary<string, string>(), new Dictionary<string, string>(), "k" })!);
        var method = typeof(TranslationService).GetMethod("TranslatePendingAsync", BindingFlags.NonPublic | BindingFlags.Instance)!;
        async Task<(int calls, bool gotError)> Run(int retries)
        {
            var provider = new CountingFailProvider();
            using var http = new HttpClient();
            var ctx = new ProviderContext { Settings = new ProviderSettings { DisableThinking = true }, Http = http, TimeoutSeconds = 10 };
            var task = (Task)method.Invoke(service, new object?[] { provider, pending, "ja", "zh-CN", ctx, null, retries, CancellationToken.None, false })!;
            await task;
            var tuple = task.GetType().GetProperty("Result")!.GetValue(task);
            return (provider.Calls, tuple!.GetType().GetField("Item2")!.GetValue(tuple) is Exception);
        }
        var r0 = await Run(-3);
        Check("F-31：负 RetryCount 实际只尝试 1 次（按 0）", r0.calls == 1 && r0.gotError, $"calls={r0.calls}");
        var r15 = await Run(15);
        Check("F-31：旧配置 RetryCount=15 实际最多尝试 11 次（重试 10 次上限）", r15.calls == 11 && r15.gotError, $"calls={r15.calls}");
        var vmR = new MainViewModel(new HarnessUi());
        vmR.Settings.RetryCount = 15;
        Check("F-31：getter 与消费一致（显示钳制到 10）", vmR.RetryCount == 10, $"getter={vmR.RetryCount}");
        vmR.RetryCount = -5;
        Check("F-31：setter 写回规范化（负值→0）", vmR.RetryCount == 0 && vmR.Settings.RetryCount == 0, $"getter={vmR.RetryCount} raw={vmR.Settings.RetryCount}");
        vmR.OnClosing();
    }
}
catch (Exception ex)
{
    fail++;
    Console.WriteLine("[FAIL] 未处理异常：" + ex);
}
finally
{
    try { if (Directory.Exists(root) && root.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase)) Directory.Delete(root, true); } catch { }
}
Console.WriteLine();
Console.WriteLine($"SUMMARY passed={pass} failed={fail} root={root}");
return fail == 0 ? 0 : 1;

sealed class CountingFailProvider : ITranslationProvider
{
    public int Calls;
    public string Id => "fake-fail";
    public string Name => "FakeFail";
    public string Description => "always retryable failure";
    public bool RequiresApiKey => false;
    public int MaxBatchSize => 10;
    public Task<IReadOnlyList<string>> TranslateBatchAsync(IReadOnlyList<string> texts, string source, string target, ProviderContext ctx, CancellationToken ct, string? contextHint = null)
    {
        Interlocked.Increment(ref Calls);
        throw new HttpRequestException("fake 503 service unavailable");
    }
}

sealed class HarnessUi : IUiService
{
    public string? PickFile(string filter, string title) => null;
    public string? PickFolder(string title) => null;
    public string? SaveFile(string filter, string defaultName, string title) => null;
    public bool Confirm(string message, string title = "确认") => false;
    public void Info(string message) { }
    public void Error(string message) { }
    public void OpenFolder(string path) { }
    public void OpenUrl(string url) { }
}
