using System.IO;
using System.IO.Compression;
using System.Text;
using GTBox.Core.Models;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void WriteFormatZip(string path, string format)
    {
        using var fs = File.Create(path);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
        var entry = zip.CreateEntry("manifest.json");
        using var w = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        w.Write("{\"format\":\"" + format + "\"}");
    }

    private static void TestTranslationTransfer()
    {
        var root = Path.Combine(Path.GetTempPath(), "gtbox-selftest-transfer-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            // ── 1. 六格式只读识别 + 未知/损坏 zip 不落 JSON ──
            var plainCsv = Path.Combine(root, "plain.csv");
            File.WriteAllText(plainCsv, "id,原文,译文\ns3,别处文本,他处译文\n", new UTF8Encoding(false));
            var jsonlPath = Path.Combine(root, "lines.jsonl"); File.WriteAllText(jsonlPath, "");
            var ndjsonPath = Path.Combine(root, "lines.ndjson"); File.WriteAllText(ndjsonPath, "");
            var jsonPath = Path.Combine(root, "plain.json"); File.WriteAllText(jsonPath, "{}");
            var packPath = Path.Combine(root, "pack.gtbpack"); WriteFormatZip(packPath, "gtbox-asset-pack");
            var patchPath = Path.Combine(root, "patch.gtboxpatch"); WriteFormatZip(patchPath, "gtbox-patch");
            var legacyPatch = Path.Combine(root, "legacy.zip"); WriteFormatZip(legacyPatch, "gtbox-patch");
            var legacyPack = Path.Combine(root, "legacypack.zip"); WriteFormatZip(legacyPack, "gtbox-asset-pack");
            var unknownZip = Path.Combine(root, "unknown.zip"); WriteFormatZip(unknownZip, "something-else");
            var corruptZip = Path.Combine(root, "corrupt.zip"); File.WriteAllText(corruptZip, "not a zip");
            var detectedOk = PortableText.DetectTranslationFormat(plainCsv) == "csv"
                && PortableText.DetectTranslationFormat(jsonlPath) == "jsonl"
                && PortableText.DetectTranslationFormat(ndjsonPath) == "jsonl"
                && PortableText.DetectTranslationFormat(jsonPath) == "json"
                && PortableText.DetectTranslationFormat(packPath) == "assetpack"
                && PortableText.DetectTranslationFormat(patchPath) == "gamepatch"
                && PortableText.DetectTranslationFormat(legacyPatch) == "gamepatch"
                && PortableText.DetectTranslationFormat(legacyPack) == "assetpack";
            Check("译文导入：六类格式自动识别（csv/jsonl/json/assetpack/gamepatch/旧zip manifest）", detectedOk,
                $"csv={PortableText.DetectTranslationFormat(plainCsv)} jsonl={PortableText.DetectTranslationFormat(jsonlPath)} json={PortableText.DetectTranslationFormat(jsonPath)} pack={PortableText.DetectTranslationFormat(packPath)} patch={PortableText.DetectTranslationFormat(patchPath)} legacyZip={PortableText.DetectTranslationFormat(legacyPatch)}");
            Check("译文导入：未知/损坏 zip 与不存在的文件返回 null（绝不回退当 JSON 译文）",
                PortableText.DetectTranslationFormat(unknownZip) is null
                && PortableText.DetectTranslationFormat(corruptZip) is null
                && PortableText.DetectTranslationFormat(Path.Combine(root, "missing.csv")) is null, "null");

            // ── 2. 分片：普通分片 CSV 识别为 csv；_index.csv 为 split；单张只导该片、整套按索引、重复幂等 ──
            var splitDir = Path.Combine(root, "split");
            Directory.CreateDirectory(splitDir);
            File.WriteAllText(Path.Combine(splitDir, "shardA.csv"), "id,原文,译文\ns1,你好世界,你好，世界\n", new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(splitDir, "shardB.csv"), "id,原文,译文\ns2,再见世界,再见，世界\n", new UTF8Encoding(false));
            var indexCsv = Path.Combine(splitDir, "_index.csv");
            File.WriteAllText(indexCsv, "源文件,条数,导出文件\nA.txt,1,shardA.csv\nB.txt,1,shardB.csv\nC.txt,1,missing_ghost.csv\n", new UTF8Encoding(false));
            Check("译文导入：仅 _index.csv 识别为分片整套（split），普通分片 CSV 识别为 csv",
                PortableText.DetectTranslationFormat(indexCsv) == "split" && PortableText.DetectTranslationFormat(Path.Combine(splitDir, "shardA.csv")) == "csv", "split/csv");

            var project = new TranslationProject { GameId = "selftest-transfer", GameTitle = "Transfer", EngineId = "mv", SourceLang = "ja", TargetLang = "zh-CN", ProviderId = "echo" };
            project.Segments.Add(new Segment { Id = "s1", File = "A.txt", Locator = "1", Kind = "message", Original = "你好世界", Translated = "" });
            project.Segments.Add(new Segment { Id = "s2", File = "B.txt", Locator = "2", Kind = "message", Original = "再见世界", Translated = "保留旧译" });
            project.Segments.Add(new Segment { Id = "s3", File = "C.txt", Locator = "3", Kind = "message", Original = "别处文本", Translated = "" });

            var rSingle = PortableText.ImportSplit(project, Path.Combine(splitDir, "shardA.csv"));
            Check("译文分片：选单个分片 CSV 只导入该片（不枚举/覆盖其它分片）",
                rSingle.Files == 1 && rSingle.Updated == 1 && rSingle.Matched == 1 && project.Segments[0].Translated == "你好，世界" && project.Segments[1].Translated == "保留旧译",
                $"files={rSingle.Files} {rSingle.Summary}");

            project.Segments[0].Translated = ""; project.Segments[1].Translated = "保留旧译";
            var rAll = PortableText.ImportSplit(project, indexCsv);
            Check("译文分片：_index.csv 按导出文件列整套导入、不含 _index 自身、汇总缺失分片",
                rAll.Files == 2 && rAll.Updated == 2 && rAll.Matched == 2 && rAll.Unmatched == 0
                && project.Segments[0].Translated == "你好，世界" && project.Segments[1].Translated == "再见，世界"
                && rAll.MissingShards.Contains("missing_ghost.csv") && rAll.SplitDetail.Contains("shardA.csv"),
                $"files={rAll.Files} missing={string.Join(",", rAll.MissingShards)} {rAll.Summary}");
            var rAgain = PortableText.ImportSplit(project, indexCsv);
            Check("译文分片：重复整套导入幂等（0 更新、仍匹配 2，不误改其它段）",
                rAgain.Files == 2 && rAgain.Updated == 0 && rAgain.Matched == 2 && rAgain.Unmatched == 0 && project.Segments[2].Translated == "",
                $"files={rAgain.Files} {rAgain.Summary}");

            var rPlain = PortableText.Import(project, plainCsv, "csv");
            Check("译文 CSV：显式 csv 单文件按 id 只回填对应段", rPlain.Updated == 1 && project.Segments[2].Translated == "他处译文" && project.Segments[0].Translated == "你好，世界" && project.Segments[1].Translated == "再见，世界", rPlain.Summary);

            // ── 3. 统一命令/旧入口清理 + IUiService 默认不自动确认 ──
            var vmType = typeof(MainViewModel);
            var removed = new[] { "ImportCommand", "ExportCsvCommand", "ExportJsonLinesCommand", "ExportSplitCommand", "ExportJsonCommand", "ExportAssetPackCommand", "ImportAssetPackCommand", "ExportGamePatchCommand", "ImportGamePatchCommand", "TranslateAndExportJsonCommand", "ExportTranslatedJsonCommand" };
            var absent = removed.All(n => vmType.GetProperty(n) is null);
            var present = vmType.GetProperty("ImportTranslationCommand")?.PropertyType == typeof(AsyncRelayCommand)
                && vmType.GetProperty("ExportTranslationCommand")?.PropertyType == typeof(AsyncRelayCommand);
            Check("译文交换：旧独立导入/导出命令已移除，新统一 ImportTranslationCommand/ExportTranslationCommand 存在", absent && present, absent && present ? "ok" : "old/new command mismatch");

            var vm = new MainViewModel(new NullUi());
            IUiService defaultUi = new NullUi();
            Check("译文交换：统一导入在无项目时仍可发起（资产包允许无 Project），统一导出需 Project；IUiService 弹窗默认 null 不自动确认",
                vm.ImportTranslationCommand.CanExecute(null) && !vm.ExportTranslationCommand.CanExecute(null)
                && defaultUi.ChooseTranslationTransferFormat("import", "assetpack", null) is null
                && defaultUi.ChooseTranslationTransferFormat("export", null, null) is null,
                $"import={vm.ImportTranslationCommand.CanExecute(null)} export={vm.ExportTranslationCommand.CanExecute(null)}");
        }
        catch (Exception ex)
        {
            Check("译文交换：自测异常", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
        }
    }
}
