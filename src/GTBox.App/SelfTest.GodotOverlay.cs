using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Saves;

namespace GTBox.App;

/// <summary>
/// Godot 覆盖包：路径覆盖能力静态探测 + i18n "就地替换语言表"（覆盖包模式）。
/// 真实依据：disable_path_overrides 的那句错误文本编在 exe 里，扫到即表示不支持；
/// 游戏只加载自己配置的语言表，所以覆盖包必须改 i18n/en.json 而不是新建 zh_CN.json。
/// </summary>
public static partial class SelfTest
{
    private static void TestGodotOverlay(string root)
    {
        var dir = Path.Combine(root, "GodotOverlay");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);

        // ── 1. 路径覆盖静态探测 ──
        var okExe = Path.Combine(dir, "support.exe");
        var badExe = Path.Combine(dir, "disabled.exe");
        File.WriteAllBytes(okExe, Encoding.ASCII.GetBytes("....normal godot build, nothing special...."));
        File.WriteAllBytes(badExe, Encoding.ASCII.GetBytes(
            "ERROR: --main-pack was specified, but this Godot binary was compiled " +
            "without support for path overrides. Aborting."));
        var okGame = new GameEntry { Id = "go-ok", RootDir = dir, ExePath = okExe, EngineId = "godot", Title = "OK" };
        var badGame = new GameEntry { Id = "go-bad", RootDir = dir, ExePath = badExe, EngineId = "godot", Title = "BAD" };

        Check("Godot 覆盖包：正常构建判定为支持 --main-pack",
            GodotOverlay.SupportsPathOverrides(okGame), okExe);
        Check("Godot 覆盖包：含 disable_path_overrides 报错文本的构建判定为不支持",
            !GodotOverlay.SupportsPathOverrides(badGame), badExe);

        // ── 2. i18n 就地替换（覆盖包模式）──
        var srcDir = Path.Combine(dir, "src");
        Directory.CreateDirectory(Path.Combine(srcDir, "i18n"));
        File.WriteAllText(Path.Combine(srcDir, "i18n", "en.json"),
            """{"Hello":"Hello","Bye":"Bye","Keep":"Keep me"}""", new UTF8Encoding(false));

        var pck = GodotPck.FromDirectory(srcDir, 3, "4.6.0");
        var pckPath = Path.Combine(dir, "game.pck");
        File.WriteAllBytes(pckPath, pck.Build());
        File.WriteAllBytes(Path.Combine(dir, "game.exe"), new byte[16]);   // 让 FindPack 有 exe 可枚举

        var game = new GameEntry
        {
            Id = "go-i18n", RootDir = dir, ExePath = Path.Combine(dir, "game.exe"),
            EngineId = "godot", EngineName = "Godot", Title = "i18n"
        };
        var project = new TranslationProject
        {
            GameId = game.Id, GameTitle = "i18n", EngineId = "godot",
            SourceLang = "en", TargetLang = "zh-CN",
            Segments = new List<Segment>
            {
                new() { File = "i18n/en.json", Locator = "Hello", Original = "Hello", Translated = "你好", Kind = "text" },
                new() { File = "i18n/en.json", Locator = "Bye", Original = "Bye", Translated = "再见", Kind = "text" },
            }
        };
        var adapter = new GodotAdapter();
        var patch = adapter.ApplyCore(game, project, new PatchOptions { CreateBackup = false },
                                      null, CancellationToken.None, mergeI18nInPlace: true);

        var reread = GodotPck.Read(pckPath);
        var entry = reread.Find("i18n/en.json");
        var text = entry is null ? "" : Encoding.UTF8.GetString(reread.ReadData(entry));
        Check("Godot 覆盖包：i18n 就地替换（改 en.json 的值、保留未译项）",
            text.Contains("\"Hello\":\"你好\"") && text.Contains("\"Bye\":\"再见\"")
            && text.Contains("Keep me"),
            text.Length > 110 ? text[..110] : text);
        Check("Godot 覆盖包：就地替换会计入已改文本数", patch.ValuesChanged == 2, $"改了 {patch.ValuesChanged} 处");

        // ── 3. 卸载只删覆盖包 ──
        var overlayPath = Path.Combine(dir, GodotOverlay.FileName);
        File.WriteAllBytes(overlayPath, new byte[] { 1, 2, 3 });
        var (installed, _) = (GodotOverlay.IsInstalled(game), 0);
        var (removed, removeMsg) = GodotOverlay.Remove(game);
        Check("Godot 覆盖包：卸载只删 gtbox_overlay.pck",
            installed && removed && !File.Exists(overlayPath) && File.Exists(pckPath), removeMsg);
    }
}
