using System.IO;
using System.Text;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Rgss;
using GTBox.Core.Storage;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestRgss(string root)
    {
        // 1) 已知字节：Ruby 的 Marshal.dump("あ")
        var known = new byte[] { 0x04, 0x08, 0x49, 0x22, 0x08, 0xE3, 0x81, 0x82, 0x06, 0x3A, 0x06, 0x45, 0x54 };
        var kd = MarshalDocument.Parse(known);
        Check("Marshal 已知字节解析", kd.Complete && kd.Strings.Count == 1 && kd.Strings[0].Decode() == "あ",
            $"strings={kd.Strings.Count}");

        // 2) 构造一套 Ace 数据
        var g = Path.Combine(root, "AceGame");
        var data = Path.Combine(g, "Data");
        Directory.CreateDirectory(data);
        File.WriteAllText(Path.Combine(g, "Game.exe"), "MZ");
        File.WriteAllText(Path.Combine(g, "Game.ini"), "[Game]\nRTP=Standard\nLibrary=System/RGSS300.dll");

        var actors = M.Arr(
            M.Nil(),
            M.Obj("RPG::Actor",
                ("@name", M.Str("アリス")),
                ("@nickname", M.Str("アリス")),
                ("@description", M.Str("見習い魔法使い。"))),
            M.Obj("RPG::Actor",
                ("@name", M.Str("ボブ")),
                ("@nickname", M.Str("ボブ")),
                ("@description", M.Str("王国の騎士。"))));
        File.WriteAllBytes(Path.Combine(data, "Actors.rvdata2"), M.Doc(actors));

        File.WriteAllBytes(Path.Combine(data, "Items.rvdata2"), M.Doc(M.Arr(
            M.Nil(),
            M.Obj("RPG::Item", ("@name", M.Str("やくそう")), ("@description", M.Str("HPを50回復する。"))))));

        File.WriteAllBytes(Path.Combine(data, "System.rvdata2"), M.Doc(M.Obj("RPG::System",
            ("@game_title", M.Str("勇者の冒険")),
            ("@switches", M.Arr(M.Str("スイッチ1"))),
            ("@terms", M.Obj("RPG::System::Terms",
                ("@commands", M.Arr(M.Str("戦う"), M.Str("逃げる"))))))));

        File.WriteAllBytes(Path.Combine(data, "CommonEvents.rvdata2"), M.Doc(M.Arr(M.Obj("RPG::CommonEvent",
            ("@name", M.Str("宿屋")),
            ("@list", M.Arr(
                M.Obj("RPG::EventCommand", ("@code", M.Int(401)), ("@indent", M.Int(0)),
                    ("@parameters", M.Arr(M.Str("こんにちは、旅の人。")))),
                M.Obj("RPG::EventCommand", ("@code", M.Int(102)), ("@indent", M.Int(0)),
                    ("@parameters", M.Arr(M.Arr(M.Str("はい"), M.Str("いいえ")))))))))));

        var det = EngineDetector.Detect(Path.Combine(g, "Game.exe"));
        Check("Ace 引擎识别", det.EngineId == "vxace", det.Reason);

        var game = new GameEntry
        {
            Id = "test-vxace", ExePath = Path.Combine(g, "Game.exe"), RootDir = g,
            EngineId = "vxace", EngineName = "RPG Maker VX Ace", Title = "Test Ace"
        };
        var adapter = EngineRegistry.Get("vxace");
        Check("RGSS 适配器可回写", adapter.CanPatch);

        var result = adapter.Extract(game, new ExtractionOptions(), null, CancellationToken.None);
        Check("Ace 文本提取", result.Segments.Count >= 12, result.Summary);
        Check("Ace 对白提取", result.Segments.Any(s => s.Kind == "message" && s.Original == "こんにちは、旅の人。"));
        Check("Ace 选项提取", result.Segments.Count(s => s.Kind == "choice") == 2,
            $"choice={result.Segments.Count(s => s.Kind == "choice")}");
        Check("Ace 角色名提取", result.Segments.Any(s => s.Kind == "name" && s.Original == "アリス"));

        var project = new TranslationProject { GameId = game.Id, GameTitle = "Test Ace", EngineId = "vxace", Segments = result.Segments };
        foreach (var s in project.Segments) s.Translated = "译" + s.Original;

        var actorsPath = Path.Combine(data, "Actors.rvdata2");
        var beforeBytes = File.ReadAllBytes(actorsPath);
        var patch = adapter.Apply(game, project, new PatchOptions { CreateBackup = true }, null, CancellationToken.None);
        Check("Ace 回写", patch.FilesChanged == 4 && patch.ValuesChanged >= 12, patch.Summary);

        var afterDoc = MarshalDocument.Parse(File.ReadAllBytes(actorsPath));
        Check("回写后仍可解析", afterDoc.Complete);
        Check("回写内容正确", afterDoc.Strings.Any(s => s.Decode() == "译アリス"),
            string.Join(" / ", afterDoc.Strings.Select(s => s.Decode()).Take(4)));
        Check("回写保留结构", afterDoc.Strings.Count(s => s.ClassName == "RPG::Actor") == 6,
            $"Actor 字符串 {afterDoc.Strings.Count(s => s.ClassName == "RPG::Actor")} 条（期望 6）");
        var afterBytes = File.ReadAllBytes(actorsPath);
        Check("回写只改字符串负载", afterBytes.Length - beforeBytes.Length == 18,
            $"长度差 {afterBytes.Length - beforeBytes.Length}（期望 18 = 6 个字符串各 +3 字节）");

        var restore = new BackupService().Restore(game, patch.BackupId!);
        Check("Ace 还原", restore.ok && File.ReadAllBytes(actorsPath).SequenceEqual(beforeBytes), restore.message);

        // 3) XP/VX 老编码：不带 I 包装的 Shift-JIS
        var xp = Path.Combine(root, "XpGame");
        var xpData = Path.Combine(xp, "Data");
        Directory.CreateDirectory(xpData);
        File.WriteAllText(Path.Combine(xp, "Game.exe"), "MZ");
        var sjis = Encoding.GetEncoding(932);
        var xpBytes = M.Doc(M.Arr(M.Nil(), M.Obj("RPG::Actor", ("@name", M.StrRaw("アリス", sjis)))));
        File.WriteAllBytes(Path.Combine(xpData, "Actors.rxdata"), xpBytes);

        var xpDoc = MarshalDocument.Parse(xpBytes);
        var enc = RgssAdapter.DetectEncoding(xpDoc);
        Check("XP Shift-JIS 编码识别", enc.CodePage == 932, enc.WebName);

        var xpGame = new GameEntry
        {
            Id = "test-xp", ExePath = Path.Combine(xp, "Game.exe"), RootDir = xp,
            EngineId = "xp", EngineName = "RPG Maker XP", Title = "Test XP"
        };
        var xpResult = EngineRegistry.Get("xp").Extract(xpGame, new ExtractionOptions(), null, CancellationToken.None);
        Check("XP 提取", xpResult.Segments.Any(s => s.Original == "アリス"), xpResult.Summary);

        var xpProject = new TranslationProject { GameId = xpGame.Id, GameTitle = "Test XP", EngineId = "xp", Segments = xpResult.Segments };
        xpProject.Segments[0].Translated = "アリス２";
        var xpPatch = EngineRegistry.Get("xp").Apply(xpGame, xpProject, new PatchOptions { CreateBackup = false }, null, CancellationToken.None);
        Check("XP 回写（SJIS）", xpPatch.ValuesChanged == 1 && xpPatch.Warnings.Count == 0,
            xpPatch.Summary + " | " + string.Join(" / ", xpPatch.Warnings));

        // 中文在 SJIS 里无法表示 → 必须跳过而不是写坏
        var badProject = new TranslationProject { GameId = "test-xp2", GameTitle = "x", EngineId = "xp", Segments = xpResult.Segments };
        badProject.Segments[0].Original = "アリス２";
        badProject.Segments[0].Translated = "爱丽丝";
        var badPatch = EngineRegistry.Get("xp").Apply(
            new GameEntry { Id = "test-xp2", ExePath = xpGame.ExePath, RootDir = xp, EngineId = "xp", EngineName = "XP", Title = "x" },
            badProject, new PatchOptions { CreateBackup = false }, null, CancellationToken.None);
        Check("XP 不可编码字符被跳过", badPatch.ValuesChanged == 0 && badPatch.Warnings.Any(w => w.Contains("无法表示")),
            string.Join(" / ", badPatch.Warnings));

        // 4) 尾部有未知数据 → 不完整，回写必须拒绝
        var incomplete = M.Doc(M.Arr(M.Str("テスト"))).Concat(new byte[] { 0xDE, 0xAD }).ToArray();
        var incDoc = MarshalDocument.Parse(incomplete);
        Check("不完整流被标记", !incDoc.Complete && incDoc.Strings.Count == 1,
            $"complete={incDoc.Complete} strings={incDoc.Strings.Count}");
    }

    /// <summary>测试用的 Marshal 写入器（与 Ruby 的格式逐字节对齐）。</summary>
    private static class M
    {
        private static byte[] Cat(params byte[][] parts)
        {
            var len = parts.Sum(p => p.Length);
            var r = new byte[len];
            int o = 0;
            foreach (var p in parts)
            {
                Buffer.BlockCopy(p, 0, r, o, p.Length);
                o += p.Length;
            }
            return r;
        }

        public static byte[] Long(long v) => MarshalWriter.WriteLong(v);
        public static byte[] Sym(string s) => MarshalWriter.Symbol(s);
        public static byte[] Str(string s) => MarshalWriter.Utf8String(s);

        public static byte[] StrRaw(string s, Encoding enc)
        {
            var bytes = enc.GetBytes(s);
            return Cat(new[] { (byte)'"' }, Long(bytes.Length), bytes);
        }

        public static byte[] Int(int v) => Cat(new[] { (byte)'i' }, Long(v));
        public static byte[] Bool(bool v) => new[] { (byte)(v ? 'T' : 'F') };

        public static byte[] Hash(params (byte[] key, byte[] value)[] pairs)
        {
            var parts = new List<byte[]> { new[] { (byte)'{' }, Long(pairs.Length) };
            foreach (var (k, v) in pairs) { parts.Add(k); parts.Add(v); }
            return Cat(parts.ToArray());
        }
        public static byte[] Nil() => new[] { (byte)'0' };

        public static byte[] Arr(params byte[][] items)
            => Cat(new[] { (byte)'[' }, Long(items.Length), Cat(items));

        public static byte[] Obj(string cls, params (string name, byte[] value)[] ivars)
        {
            var parts = new List<byte[]> { new[] { (byte)'o' }, Sym(cls), Long(ivars.Length) };
            foreach (var (name, value) in ivars)
            {
                parts.Add(Sym(name));
                parts.Add(value);
            }
            return Cat(parts.ToArray());
        }

        public static byte[] Doc(byte[] value) => Cat(new byte[] { 0x04, 0x08 }, value);
    }
}
