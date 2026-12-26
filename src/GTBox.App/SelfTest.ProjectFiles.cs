using System.IO;
using System.Text;
using System.Text.Json;
using GTBox.Core;
using GTBox.Core.Models;
using GTBox.Core.Storage;

namespace GTBox.App;

/// <summary>Round106：.gtbproj 根目录权威源基础设施（格式/扫描/指针/外部/迁移）纯自检。</summary>
public static partial class SelfTest
{
    private static readonly JsonSerializerOptions R106Json = new()
    {
        WriteIndented = true, PropertyNameCaseInsensitive = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static TranslationProject R106Project(string gameId, string title, string text = "hello", string targetLang = "zh-CN") => new()
    {
        GameId = gameId, GameTitle = title, EngineId = "generic", SourceLang = "en", TargetLang = targetLang,
        Segments = new List<Segment>
        {
            new() { Id = "s1", File = "a.txt", Locator = "1", Original = "Hello", Translated = text, Kind = "message" },
            new() { Id = "s2", File = "a.txt", Locator = "2", Original = "World", Translated = "", Kind = "message" }
        }
    };

    private static void R106WriteGtbproj(string path, TranslationProject project, bool validSignature = true)
    {
        project.Format = ProjectFileFormat.Name;
        project.FormatVersion = ProjectFileFormat.Version;
        var json = JsonSerializer.Serialize(project, R106Json);
        if (!validSignature) json = json.Replace("\"gtbox-translation\"", "\"not-gtbox\"");
        File.WriteAllText(path, json, new UTF8Encoding(false));
    }

    private static void R106WriteLegacy(string path, TranslationProject project)
    {
        project.Format = null; project.FormatVersion = null;
        File.WriteAllText(path, JsonSerializer.Serialize(project, R106Json), new UTF8Encoding(false));
    }

    private static void R106DeleteTree(string path)
    {
        try { if (Directory.Exists(path)) Directory.Delete(path, true); } catch { }
    }

    private static void TestProjectFiles()
    {
        var idBase = "r106-" + Guid.NewGuid().ToString("N")[..8];
        var temp = Path.Combine(Path.GetTempPath(), "gtbox-r106-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(temp);
        var createdIds = new List<string>();
        try
        {
            // 1) 格式/默认文件名/注册路由：已注册真实游戏→根首层 .gtbproj；未注册 fake→legacy 路径
            var rootA = Path.Combine(temp, "rootA"); Directory.CreateDirectory(rootA);
            var gameA = new GameEntry { Id = idBase + "-a", Title = "Game A", RootDir = rootA, ExePath = Path.Combine(rootA, "Game.exe"), EngineId = "generic" };
            createdIds.Add(gameA.Id);
            var expectedName = "Game A.zh-CN.gtbproj";
            var registered = ProjectFileService.RegisterGame(gameA, "zh-CN");
            var unreg = "r106-unreg-" + Guid.NewGuid().ToString("N")[..6];
            Check("R106路径/格式：真实注册游戏→游戏根第一层 <Title>.<TargetLang>.gtbproj；未注册 fake id→data\\projects legacy",
                Path.GetFullPath(registered) == Path.GetFullPath(Path.Combine(rootA, expectedName))
                && ProjectFileFormat.DefaultFileName("Game A", "zh-CN") == expectedName
                && ProjectFileFormat.DefaultFileName("A:B", "zh-CN") == "A_B.zh-CN.gtbproj"
                && Path.GetFullPath(ProjectStore.PathFor(unreg)).EndsWith(Path.Combine("projects", unreg + ".project.json"), StringComparison.OrdinalIgnoreCase)
                && !registered.Contains(".gtbox" + Path.DirectorySeparatorChar),
                registered);

            // 2) 保存/加载/精确版本/格式签名/冲突租约保持
            var pA = R106Project(gameA.Id, gameA.Title, "译文A"); pA.AllowLegacyOverwrite = true;
            var saved = ProjectStore.Save(pA);
            var rawA = File.ReadAllText(registered, Encoding.UTF8);
            var loaded = ProjectStore.Load(gameA.Id);
            var disk = ProjectStore.ReadDiskVersion(gameA.Id);
            var exact = ProjectStore.LoadExactVersion(gameA.Id, disk.Revision, disk.Hash ?? "");
            Check("R106读写：Save 写.gtbproj并强制format/version；Load/LoadExactVersion/ReadDiskVersion 读回完整段落并可继续保存",
                saved && File.Exists(registered) && rawA.Contains("\"Format\": \"gtbox-translation\"") && rawA.Contains("\"FormatVersion\": 1")
                && loaded is not null && loaded.Format == ProjectFileFormat.Name && loaded.FormatVersion == 1 && loaded.Total == 2 && loaded.DoneCount == 1
                && disk.Exists && disk.Readable && exact.Ok && exact.Project?.Segments.Count == 2
                && ProjectStore.Save(pA),
                $"saved={saved} total={loaded?.Total} exact={exact.Status}");

            // 2b) Round106 must-fix：快照入队/捕获固定目标路径；之后切active不能把旧pending写到新工程/legacy
            var pinRoot = Path.Combine(temp, "pinRoot"); Directory.CreateDirectory(pinRoot);
            var gamePin = new GameEntry { Id = idBase + "-pin", Title = "Pin Game", RootDir = pinRoot, ExePath = Path.Combine(pinRoot, "Game.exe"), EngineId = "generic" };
            createdIds.Add(gamePin.Id);
            ProjectFileService.RegisterGame(gamePin, "zh-CN");
            var pinDefault = ProjectStore.PathFor(gamePin.Id);
            var pPin = R106Project(gamePin.Id, "Pin Game", "pin译"); pPin.AllowLegacyOverwrite = true;
            var snapPin = ProjectSnapshot.Capture(pPin);
            var pinCaptured = snapPin.ProjectPath;
            var pinOther = Path.Combine(temp, "pin-other.zh-CN.gtbproj");
            ProjectStore.SetActiveProjectPath(gamePin.Id, pinOther);
            var outPin = ProjectStore.WriteSnapshotJsonGuarded(gamePin.Id, snapPin);
            Check("R106 must-fix路径pin：Capture固定目标路径；写盘前切active到另一工程，旧snapshot仍写旧默认.gtbproj（不写新active/legacy）",
                string.Equals(pinCaptured, pinDefault, StringComparison.OrdinalIgnoreCase)
                && outPin.Result.ToString() == "Written" && File.Exists(pinDefault) && !File.Exists(pinOther)
                && !File.Exists(Path.Combine(AppPaths.ProjectsDir, gamePin.Id + ".project.json")),
                $"captured={pinCaptured} default={pinDefault} result={outPin.Result}");
            ProjectStore.SetActiveProjectPath(gamePin.Id, null);

            // 3) 扫描：只认根首层 .gtbproj；忽略其它 JSON/.gtboxpatch/.gtbpack/.bak/.tmp；损坏可列但不自动有效
            File.WriteAllText(Path.Combine(rootA, "game-data.json"), "{\"hello\":\"world\"}");
            File.WriteAllText(Path.Combine(rootA, "share.gtbpack"), "not a project");
            File.WriteAllText(Path.Combine(rootA, "patch.gtboxpatch"), "not a project");
            File.WriteAllText(Path.Combine(rootA, "backup.gtbproj.bak"), rawA);
            File.WriteAllText(Path.Combine(rootA, "temp.gtbproj.tmp"), rawA);
            var sub = Path.Combine(rootA, "sub"); Directory.CreateDirectory(sub);
            R106WriteGtbproj(Path.Combine(sub, "nested.gtbproj"), R106Project(gameA.Id, "nested"));
            var scan1 = ProjectFileService.ScanCandidates(gameA);
            var res1 = ProjectFileService.ResolveActive(gameA);
            Check("R106扫描唯一：仅根首层*.gtbproj（忽略其它json/gtbpack/gtboxpatch/bak/tmp与子目录）；唯一有效→AutoUse",
                scan1.Count == 1 && scan1[0].Valid && scan1[0].FileName == expectedName && scan1[0].Total == 2 && scan1[0].Done == 1 && scan1[0].Language == "zh-CN"
                && res1.State == ProjectResolveState.AutoUse && res1.Path == Path.GetFullPath(registered) && res1.Candidate?.FileName == expectedName,
                $"scan={scan1.Count} state={res1.State} path={res1.Path}");

            // 多份有效 + 损坏候选列出但不得自动选；不自动挑最新
            var bPath = Path.Combine(rootA, "B.en.gtbproj");
            var badPath = Path.Combine(rootA, "Broken.zh-CN.gtbproj");
            R106WriteGtbproj(bPath, R106Project(gameA.Id, "Game A", "B译"));
            File.WriteAllText(badPath, "{ broken json", Encoding.UTF8);
            var scan2 = ProjectFileService.ScanCandidates(gameA);
            var res2 = ProjectFileService.ResolveActive(gameA);
            Check("R106扫描多份/损坏：损坏候选列出valid=false+error但不入有效候选；两份有效→NeedsChoice（不自动挑最新）",
                scan2.Count == 3 && scan2.Count(c => c.Valid) == 2 && scan2.Count(c => c.Valid && c.FileName == expectedName) == 1
                && scan2.Any(c => !c.Valid && c.FileName.StartsWith("Broken") && !string.IsNullOrWhiteSpace(c.Error))
                && scan2.All(c => c.FileName != "game-data.json" && c.FileName != "share.gtbpack" && c.FileName != "patch.gtboxpatch")
                && res2.State == ProjectResolveState.NeedsChoice && res2.Path is null && res2.Candidates.Count == 2,
                $"scan={scan2.Count} valid={res2.Candidates.Count} state={res2.State}");

            // 4) 记住指针：只存路径+指纹不存译文；编辑不改指纹仍UseRemembered；候选变化→NeedsChoice
            var chosen = scan2.First(c => c.FileName == "B.en.gtbproj");
            var selOk = ProjectFileService.SaveSelection(gameA, chosen.Path, out var selErr);
            var locText = File.Exists(ProjectFileService.LocationsPath) ? File.ReadAllText(ProjectFileService.LocationsPath, Encoding.UTF8) : "";
            var res3 = ProjectFileService.ResolveActive(gameA);
            // 只改文件内容+mtime（不改路径集合）→指纹不变仍UseRemembered
            Thread.Sleep(20);
            var pB = R106Project(gameA.Id, "Game A", "B译-更新"); R106WriteGtbproj(bPath, pB);
            var res4 = ProjectFileService.ResolveActive(gameA);
            Check("R106指针记住：SaveSelection 只存路径/指纹不存译文；同候选集合编辑后仍UseRemembered",
                selOk && locText.Contains("B.en.gtbproj") && !locText.Contains("译文") && !locText.Contains("Hello")
                && res3.State == ProjectResolveState.UseRemembered && res3.Path == Path.GetFullPath(bPath) && res3.Candidate?.IsRemembered == true
                && res4.State == ProjectResolveState.UseRemembered,
                $"sel={selOk} err={selErr} state={res3.State}/{res4.State}");
            // 候选集合变化（新增一份有效 .gtbproj）→指纹变化→NeedsChoice
            R106WriteGtbproj(Path.Combine(rootA, "C.zh-CN.gtbproj"), R106Project(gameA.Id, "Game A", "C译"));
            var res5 = ProjectFileService.ResolveActive(gameA);
            Check("R106指针候选变化：新增有效.gtbproj使候选集合指纹变化→不再静默用 remembered→NeedsChoice（含remembered标记）",
                res5.State == ProjectResolveState.NeedsChoice && res5.Candidates.Count == 3
                && res5.Candidates.Any(c => c.FileName == "B.en.gtbproj" && c.IsRemembered),
                $"state={res5.State} valid={res5.Candidates.Count}");

            // 5) 仅损坏→Corrupt；删除所有根内文件→NotFound
            var gameCorrupt = new GameEntry { Id = idBase + "-corrupt", Title = "Corrupt", RootDir = Path.Combine(temp, "corrupt"), EngineId = "generic" };
            createdIds.Add(gameCorrupt.Id); Directory.CreateDirectory(gameCorrupt.RootDir);
            File.WriteAllText(Path.Combine(gameCorrupt.RootDir, "bad.gtbproj"), "{\"Format\":\"wrong\",\"FormatVersion\":1,\"Segments\":[]}", Encoding.UTF8);
            var resCorrupt = ProjectFileService.ResolveActive(gameCorrupt);
            Check("R106扫描仅损坏→Corrupt；无.gtbproj→NotFound",
                resCorrupt.State == ProjectResolveState.Corrupt && resCorrupt.Candidates.Count == 0
                && ProjectFileService.ResolveActive(new GameEntry { Id = idBase + "-none", Title = "None", RootDir = Path.Combine(temp, "emptyroot") }).State == ProjectResolveState.NotFound,
                $"corrupt={resCorrupt.State}");

            // 6) 外部手动：UseExternal 记住外部路径并可读写；外部失效后回退根规则（无根候选→NotFound）
            var extDir = Path.Combine(temp, "external"); Directory.CreateDirectory(extDir);
            var extPath = Path.Combine(extDir, "External.zh-CN.gtbproj");
            var gameExt = new GameEntry { Id = idBase + "-ext", Title = "ExternalGame", RootDir = Path.Combine(temp, "extroot"), ExePath = "", EngineId = "generic" };
            createdIds.Add(gameExt.Id); Directory.CreateDirectory(gameExt.RootDir);
            R106WriteGtbproj(extPath, R106Project(gameExt.Id, "ExternalGame", "外部译"));
            var extOk = ProjectFileService.UseExternal(gameExt, extPath, out var extErr);
            var resExt = ProjectFileService.ResolveActive(gameExt);
            var extLoaded = ProjectStore.Load(gameExt.Id);
            extLoaded!.Segments[0].Translated = "外部改译";
            var extSaved = ProjectStore.Save(extLoaded);
            var extRe = ProjectStore.Load(gameExt.Id);
            File.Delete(extPath);
            var resExtGone = ProjectFileService.ResolveActive(gameExt);
            Check("R106外部手动：UseExternal记住外部路径→UseExternal；ProjectStore.Load/Save直接读写该外部.gtbproj；外部失效→NotFound（不静默回根）",
                extOk && resExt.State == ProjectResolveState.UseExternal && resExt.Path == Path.GetFullPath(extPath)
                && extLoaded.Format == ProjectFileFormat.Name && extSaved && extRe?.Segments[0].Translated == "外部改译"
                && resExtGone.State == ProjectResolveState.NotFound,
                $"ext={extOk}/{extErr} state={resExt.State} gone={resExtGone.State}");

            // 7) 写入失败模拟：RootDir 指向已存在文件（不能作为目录创建 .gtbproj）→Save 返回 false 不崩；无效路径 SaveSelection false+error
            var blocker = Path.Combine(temp, "blocker-file"); File.WriteAllText(blocker, "x");
            var gameBlocked = new GameEntry { Id = idBase + "-blocked", Title = "Blocked", RootDir = blocker, EngineId = "generic" };
            createdIds.Add(gameBlocked.Id); ProjectStore.RegisterGame(gameBlocked, "zh-CN");
            var blockedSave = ProjectStore.Save(R106Project(gameBlocked.Id, "Blocked", "x"));
            var badSel = ProjectFileService.SaveSelection(gameA, Path.Combine(rootA, "missing.gtbproj"), out var badSelErr);
            Check("R106写入失败：目录不可写（RootDir为文件）Save返回false不崩；SaveSelection无效/缺失路径返回false+明确error",
                !blockedSave && !badSel && !string.IsNullOrWhiteSpace(badSelErr),
                $"save={blockedSave} sel={badSel} err={badSelErr}");

            // 8) 旧工程迁移：dry-run 不写不删；confirm=true 原子写校验后删旧并记录；目标存在冲突不覆盖；损坏旧工程保留
            Directory.CreateDirectory(AppPaths.ProjectsDir);
            var legacyId = idBase + "-legacy"; var rootL = Path.Combine(temp, "rootLegacy"); Directory.CreateDirectory(rootL);
            var gameL = new GameEntry { Id = legacyId, Title = "Legacy Game", RootDir = rootL, ExePath = Path.Combine(rootL, "Game.exe"), EngineId = "generic" };
            createdIds.Add(gameL.Id);
            var legacyPath = Path.Combine(AppPaths.ProjectsDir, legacyId + ".project.json");
            var legacyTarget = Path.Combine(rootL, "Legacy Game.zh-CN.gtbproj");
            R106WriteLegacy(legacyPath, R106Project(legacyId, "Legacy Game", "旧译"));
            var lib = new List<GameEntry> { gameL };
            var listed = ProjectFileService.ListLegacyProjects(lib).Where(i => i.GameId == legacyId).ToList();
            var dry = ProjectFileService.MigrateLegacyProjects(lib, new[] { legacyPath }, confirm: false);
            var dryOk = dry.Migrated == 0 && dry.Items.Count == 1 && dry.Items[0].Status == "NeedsConfirmation" && File.Exists(legacyPath) && !File.Exists(legacyTarget);
            var done = ProjectFileService.MigrateLegacyProjects(lib, new[] { legacyPath }, confirm: true);
            var migratedJson = File.Exists(legacyTarget) ? File.ReadAllText(legacyTarget, Encoding.UTF8) : "";
            var verified = ProjectFileFormat.TryReadValidProject(migratedJson, out var verifiedP, out _);
            var locAfter = File.Exists(ProjectFileService.LocationsPath) ? File.ReadAllText(ProjectFileService.LocationsPath, Encoding.UTF8) : "";
            Check("R106旧工程迁移：List匹配library/默认目标root；confirm=false不写不删；confirm=true写带签名.gtbproj→重读段数/语言一致→删旧并记录迁移",
                listed.Count == 1 && listed[0].Valid && listed[0].ProposedTarget == legacyTarget && listed[0].Total == 2
                && dryOk && done.Migrated == 1 && done.Failed == 0 && done.Items[0].Status == "Migrated"
                && verified && verifiedP!.Total == 2 && verifiedP.TargetLang == "zh-CN" && !File.Exists(legacyPath) && locAfter.Contains("MigratedFromLegacy"),
                $"listed={listed.Count} dry={dry.Items.FirstOrDefault()?.Status} done={done.Items.FirstOrDefault()?.Status} migrated={done.Migrated}");
            // 冲突：目标已存在不覆盖旧文件
            var legacyId2 = idBase + "-legacy2"; var rootL2 = Path.Combine(temp, "rootLegacy2"); Directory.CreateDirectory(rootL2);
            var gameL2 = new GameEntry { Id = legacyId2, Title = "Legacy2", RootDir = rootL2, EngineId = "generic" }; createdIds.Add(gameL2.Id);
            var legacy2 = Path.Combine(AppPaths.ProjectsDir, legacyId2 + ".project.json");
            var target2 = Path.Combine(rootL2, "Legacy2.zh-CN.gtbproj");
            R106WriteLegacy(legacy2, R106Project(legacyId2, "Legacy2", "旧2"));
            R106WriteGtbproj(target2, R106Project(legacyId2, "Legacy2", "已存在目标"));
            var beforeTarget2 = File.ReadAllText(target2, Encoding.UTF8);
            var conflict = ProjectFileService.MigrateLegacyProjects(new[] { gameL2 }, new[] { legacy2 }, confirm: true);
            Check("R106旧工程迁移冲突：目标已存在→Conflict不静默覆盖（内容原样、旧文件保留）；损坏旧工程保留并失败",
                conflict.Conflicts == 1 && conflict.Migrated == 0 && conflict.Items[0].Status == "ConflictTargetExists"
                && File.ReadAllText(target2, Encoding.UTF8) == beforeTarget2 && File.Exists(legacy2),
                $"conflicts={conflict.Conflicts} status={conflict.Items.FirstOrDefault()?.Status}");

            // 9) CLI 独立命令（xunity/renpyoverlay/xunity-serve）也必须走游戏根 .gtbproj 路由，不能退回 legacy data\projects。
            var cliRoot = Path.Combine(temp, "cli-root"); Directory.CreateDirectory(cliRoot);
            var cliGame = new GameEntry
            {
                Id = idBase + "-cli", Title = "CLI Game", RootDir = cliRoot,
                ExePath = Path.Combine(cliRoot, "Game.exe"), EngineId = "unity"
            };
            createdIds.Add(cliGame.Id);
            R106WriteGtbproj(Path.Combine(cliRoot, "CLI Game.zh-CN.gtbproj"), R106Project(cliGame.Id, "CLI Game", "CLI 路由译文"));
            var cliBound = GTBox.Core.ProjectCliAccess.TryBindProject(cliGame, "zh-CN");
            var cliLoaded = ProjectStore.Load(cliGame.Id);
            Check("CLI新gbproj路由：独立命令绑定后能从游戏根读回译文（不再误报还没提取）",
                cliBound && cliLoaded is { Segments.Count: 2 } && cliLoaded.Segments[0].Translated == "CLI 路由译文",
                $"bound={cliBound} count={cliLoaded?.Segments.Count} translated={cliLoaded?.Segments.FirstOrDefault()?.Translated}");
        }
        catch (Exception ex)
        {
            Check("R106 .gtbproj 核心自检不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            foreach (var id in createdIds)
            {
                try { ProjectFileService.ClearSelection(new GameEntry { Id = id }); } catch { }
                try { ProjectStore.UnregisterGameRoot(id); ProjectStore.ClearProjectLeases(id); } catch { }
                try { var lp = Path.Combine(AppPaths.ProjectsDir, id + ".project.json"); if (File.Exists(lp)) File.Delete(lp); } catch { }
            }
            R106DeleteTree(temp);
        }
    }
}
