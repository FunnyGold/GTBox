using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>Unity：UnityFS 头解析、块解压（无压缩 + LZ4）、字符串扫描。</summary>
    private static void TestUnityBundle()
    {
        var root = Path.Combine(AppPaths.DataDir, "selftest-unity");
        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            Directory.CreateDirectory(root);

            // 1) LZ4 块解码：纯字面量 "hello world"（token 0xB0 = 11 字节字面量，无匹配）
            var literal = Encoding.ASCII.GetBytes("hello world");
            var lz4 = new byte[] { 0xB0 }.Concat(literal).ToArray();
            var dst = new byte[64];
            var n = Lz4Block.Decode(lz4, 0, lz4.Length, dst, 0, dst.Length);
            Check("Unity：LZ4 块解码（纯字面量）",
                Encoding.ASCII.GetString(dst, 0, n) == "hello world", $"{n} 字节");

            // 2) 造一个不压缩的 UnityFS 包（compType=0）：两个块，含长度前缀字符串
            var block1 = BuildBlock("The rain falls on the old station.");
            var block2 = BuildBlock("UnityEngine.Rendering");
            var bundlePath = Path.Combine(root, "test.unity3d");
            WriteFakeBundle(bundlePath, new[] { block1, block2 });

            var bundle = UnityBundle.Open(bundlePath);
            Check("Unity：UnityFS 头与块表",
                bundle.Blocks.Count == 2 && bundle.CompressionType == 0 && bundle.UnityRevision == "6000.0.71f1",
                $"{bundle.Blocks.Count} 块，压缩={bundle.CompressionType}，Unity {bundle.UnityRevision}");

            var chunks = bundle.ReadChunks().ToList();
            Check("Unity：块能解出来", chunks.Count == 2 && chunks[0].Length == block1.Length,
                string.Join("/", chunks.Select(c => c.Length)));

            // 3) 适配器提取：剧情要收，引擎类名要丢
            var game = new GameEntry
            {
                Id = "selftest-unity", Title = "Unity", EngineId = "unity", EngineName = "Unity",
                ExePath = Path.Combine(root, "Game.exe"), RootDir = root
            };
            var adapter = new UnityAdapter();
            var result = adapter.Extract(game, new ExtractionOptions(), new Progress<string>(), default);
            var texts = result.Segments.Select(s => s.Original).ToList();
            Check("Unity：提取到剧情句、丢掉引擎类名",
                texts.Any(t => t.Contains("rain falls on the old station")) &&
                !texts.Any(t => t.Contains("UnityEngine")),
                string.Join(" | ", texts.Take(3)));

            // 识别需要一个 Unity 的 dll 标记（真实游戏都有 UnityPlayer.dll）
            File.WriteAllBytes(Path.Combine(root, "UnityPlayer.dll"), new byte[16]);
            var detected = EngineDetector.DetectInDirectory(root, game.ExePath);
            Check("Unity：识别为 unity", detected.EngineId == "unity", detected.EngineId);

            var patch = adapter.Apply(game, new TranslationProject(), new PatchOptions(), null, default);
            Check("Unity：只读（应用不改游戏文件）",
                !adapter.CanPatch && patch.FilesChanged == 0 && patch.Warnings.Any(w => w.Contains("没有改动")),
                patch.Warnings.FirstOrDefault() ?? "(无)");

            // ── 深化：levelN 场景 TMP 富文本多行正文 / 短 UI 白名单 / 属性·对象名噪声 / 重复去重 ──
            var deep = Path.Combine(root, "deep");
            var deepData = Path.Combine(deep, "Deep_Data");
            Directory.CreateDirectory(deepData);
            var warning = "<color=#FFCC99><size=14>Attention!</size></color>\n\n\n" +
                          "This game is intended FOR ADULTS ONLY!\n" +
                          "You must be over the age of 18 to continue past this point.\n" +
                          "It contains a broad range of sexual scenarios, but is primarily focused on voyeurism and NTR.\n" +
                          "The sexual encounter scenes are avoidable and can be skipped.\n" +
                          "All characters are fictional and are over 18 years of age.";
            File.WriteAllBytes(Path.Combine(deepData, "level0"), BuildBlock(
                warning, "NEW GAME", "Continue", "Display Mode:", "wet floor", "Draw cards from your deck.",
                "Face Color", "LiberationSans SDF Material", "Text title", "b card b", "Main Camera", "NE-l",
                "Face Color", "wet floor",
                "31:Lizzie: Hmm, a most enticing clue! ;53:Naomi: (Does she really have to crawl on all fours?)"));
            File.WriteAllBytes(Path.Combine(deepData, "resources.assets"), BuildBlock(
                "Font Material", "Border Color", "Smiling face with smiling eyes", "Packard Antique Bold", "Liberation Sans",
                "SCENE GALLERY", "SETTINGS", "Orc pair", "wet floor"));
            var deepGame = new GameEntry
            {
                Id = "selftest-unity-deep", Title = "UnityDeep", EngineId = "unity", EngineName = "Unity",
                ExePath = Path.Combine(deep, "Game.exe"), RootDir = deep
            };
            var deepResult = adapter.Extract(deepGame, new ExtractionOptions(), new Progress<string>(), default);
            var deepTexts = deepResult.Segments.Select(s => s.Original).ToList();
            Check("Unity：levelN 的 TMP 富文本多行正文被提取且保留标签",
                deepTexts.Any(t => t.Contains("<color=#FFCC99><size=14>Attention!</size></color>") && t.Contains("voyeurism and NTR")),
                $"共 {deepTexts.Count} 条");
            Check("Unity：短 UI 白名单（NEW GAME/Continue/Display Mode:/SCENE GALLERY/SETTINGS）",
                new[] { "NEW GAME", "Continue", "Display Mode:", "SCENE GALLERY", "SETTINGS" }.All(deepTexts.Contains),
                string.Join(" | ", deepTexts.Where(t => t.Length <= 18).Take(8)));
            var deepNoise = new[] { "Face Color", "LiberationSans SDF Material", "Text title", "b card b", "Main Camera",
                                    "NE-l", "Font Material", "Border Color", "Smiling face with smiling eyes", "Packard Antique Bold", "Liberation Sans" };
            Check("Unity：TMP·Shader 属性/字体/对象名/ID 噪声被过滤",
                deepNoise.All(t => !deepTexts.Contains(t)),
                string.Join(" || ", deepNoise.Where(deepTexts.Contains).Take(4)));
            Check("Unity：重复原文去重，真实卡牌/句子仍保留",
                deepTexts.Count(t => t == "wet floor") == 1 && deepTexts.Contains("Orc pair") &&
                deepTexts.Contains("Draw cards from your deck.") && deepTexts.Count(t => t == "Face Color") == 0,
                $"wet floor×{deepTexts.Count(t => t == "wet floor")}，总 {deepTexts.Count} 条");
            Check("Unity：时长:说话人:台词 对话脚本不按普通句强收（待按显示串解析）",
                !deepTexts.Any(t => t.Contains("most enticing clue")), "");

            // P2 保留：收窄单字母/点号/TitleCase 规则后，真实短句/UI/对白不误删；原对象/属性/路径噪声仍过滤。
            var keep = new[]
            {
                "Press X to continue.", "Press Z to interact with objects.", "Visit example.com for more information.",
                "Attack Enemy", "Plan B failed, but we keep moving.", "Do you know what e.g. means?",
                "She graded it a C yesterday.",
                "Save/Load", "BGM/SFX", "OK/Cancel", "Yes/No", "Play/Stop",
                "Press X", "Key Z", "Plan B", "Stage B", "Sample B file"
            };
            var keepNoise = new[]
            {
                "Face Color", "LiberationSans SDF Material", "NE-l", "Text title", "b card b", "Main Camera",
                "F care", "b disc on", "B - exit", "tile (g)", "Base Layer.switch view", "Text (TMP)",
                "Legacy Shaders/VertexLit", "Glitch Intensity", "Transition Progress"
            };
            var retain = Path.Combine(root, "retain");
            Directory.CreateDirectory(Path.Combine(retain, "Retain_Data"));
            File.WriteAllBytes(Path.Combine(retain, "Retain_Data", "level0"), BuildBlock(keep.Concat(keepNoise).ToArray()));
            var retainGame = new GameEntry
            {
                Id = "selftest-unity-retain", Title = "UnityRetain", EngineId = "unity", EngineName = "Unity",
                ExePath = Path.Combine(retain, "Game.exe"), RootDir = retain
            };
            var retainTexts = adapter.Extract(retainGame, new ExtractionOptions(), new Progress<string>(), default).Segments.Select(s => s.Original).ToList();
            Check("Unity：收窄噪声规则后保留真实短句/UI/对白/标签 17 条（level 场景）",
                keep.All(retainTexts.Contains), string.Join(" || ", keep.Where(t => !retainTexts.Contains(t))));
            Check("Unity：收窄噪声规则后原对象/属性/单字母/点号噪声仍过滤（level 场景）",
                keepNoise.All(t => !retainTexts.Contains(t)), string.Join(" || ", keepNoise.Where(retainTexts.Contains)));
            var retainAssets = Path.Combine(root, "retain-assets");
            Directory.CreateDirectory(Path.Combine(retainAssets, "Retain_Data"));
            File.WriteAllBytes(Path.Combine(retainAssets, "Retain_Data", "resources.assets"), BuildBlock(keep.Concat(keepNoise).ToArray()));
            var retainAssetsGame = new GameEntry
            {
                Id = "selftest-unity-retain-assets", Title = "UnityRetainAssets", EngineId = "unity", EngineName = "Unity",
                ExePath = Path.Combine(retainAssets, "Game.exe"), RootDir = retainAssets
            };
            var retainAssetTexts = adapter.Extract(retainAssetsGame, new ExtractionOptions(), new Progress<string>(), default).Segments.Select(s => s.Original).ToList();
            Check("Unity：收窄噪声规则后保留 17 条且原噪声仍过滤（assets 路径）",
                keep.All(retainAssetTexts.Contains) && keepNoise.All(t => !retainAssetTexts.Contains(t)),
                $"缺保留: {string.Join(" | ", keep.Where(t => !retainAssetTexts.Contains(t)))}；漏噪声: {string.Join(" | ", keepNoise.Where(retainAssetTexts.Contains))}");

            Directory.Delete(root, true);
        }
        catch (Exception ex)
        {
            Check("Unity：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
        }
    }

    /// <summary>块内容：一串 "u32 长度 + UTF-8"（Unity 的字符串序列化）。</summary>
    private static byte[] BuildBlock(params string[] strings)
    {
        using var ms = new MemoryStream();
        foreach (var s in strings)
        {
            var bytes = Encoding.UTF8.GetBytes(s);
            ms.Write(BitConverter.GetBytes((uint)bytes.Length));
            ms.Write(bytes);
        }
        return ms.ToArray();
    }

    /// <summary>写一个最小可用的 UnityFS v8 包（compType=0 不压缩，块信息在头之后，对齐 16）。</summary>
    private static void WriteFakeBundle(string path, byte[][] blocks)
    {
        using var fs = File.Create(path);
        using var w = new BinaryWriter(fs);

        // 头
        w.Write(Encoding.ASCII.GetBytes("UnityFS\0"));
        WriteU32Be(w, 8);                               // version
        w.Write(Encoding.ASCII.GetBytes("5.x.x\0"));    // unityVersion
        w.Write(Encoding.ASCII.GetBytes("6000.0.71f1\0")); // unityRevision（v>=7）
        long sizePos = fs.Position;
        WriteI64Be(w, 0);                               // size 占位
        long infoSizePos = fs.Position;
        WriteU32Be(w, 0);                               // compressedBlocksInfoSize 占位
        long infoUncompPos = fs.Position;
        WriteU32Be(w, 0);                               // uncompressedBlocksInfoSize 占位
        WriteU32Be(w, 0x200);                           // flags：无压缩 + 对齐 16

        // 对齐 16
        while (fs.Position % 16 != 0) w.Write((byte)0);

        // 块信息：16 字节 hash + u32 count + 每块 (u32 原始, u32 压缩, u16 flags)
        using var info = new MemoryStream();
        using (var iw = new BinaryWriter(info, Encoding.UTF8, leaveOpen: true))
        {
            iw.Write(new byte[16]);
            WriteU32Be(iw, (uint)blocks.Length);
            foreach (var b in blocks)
            {
                WriteU32Be(iw, (uint)b.Length);
                WriteU32Be(iw, (uint)b.Length);
                iw.Write((ushort)0);
            }
        }
        var infoBytes = info.ToArray();
        w.Write(infoBytes);

        // 数据块
        foreach (var b in blocks) w.Write(b);

        var end = fs.Position;
        fs.Seek(sizePos, SeekOrigin.Begin);
        WriteI64Be(w, end);
        fs.Seek(infoSizePos, SeekOrigin.Begin);
        WriteU32Be(w, (uint)infoBytes.Length);
        fs.Seek(infoUncompPos, SeekOrigin.Begin);
        WriteU32Be(w, (uint)infoBytes.Length);
    }

    private static void WriteU32Be(BinaryWriter w, uint v)
    {
        w.Write((byte)(v >> 24)); w.Write((byte)(v >> 16));
        w.Write((byte)(v >> 8)); w.Write((byte)v);
    }

    private static void WriteI64Be(BinaryWriter w, long v)
    {
        for (int i = 7; i >= 0; i--) w.Write((byte)(v >> (8 * i)));
    }
}
