using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;
using GTBox.Core.Saves;
using GTBox.Core.Storage;

namespace GTBox.App;

/// <summary>
/// Godot 覆盖包安全闸：实测会「生成成功但启动崩溃」的构建必须提前拦住。
/// 真实依据（2026-12-14）：
///  * 魅魔庄园 Godot 3.3.2 / pck v1 → Cannot get class
///  * Project Hadal Godot 4.5.1 / v3  → p_buffer[0] != 'G'
///  * Going Flat 4.4.1 / v2 + zstd .gdc → 通过（OCR 实测中文）
/// </summary>
public static partial class SelfTest
{
    private static void TestGodotOverlayGate()
    {
        var root = Path.Combine(AppPaths.DataDir, "selftest-overlay-gate");
        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);

            // 造一个最小 Godot 4 游戏：pck 里放一个 .json 文本
            GodotPck MakePck(string dir, uint format, string godotVer)
            {
                var src = Path.Combine(root, dir, "src");
                Directory.CreateDirectory(src);
                File.WriteAllText(Path.Combine(src, "strings.json"),
                    """{"a":"Hello world"}""", new UTF8Encoding(false));
                var pck = GodotPck.FromDirectory(src, format, godotVer);
                var gameDir = Path.Combine(root, dir, "game");
                Directory.CreateDirectory(gameDir);
                File.WriteAllBytes(Path.Combine(gameDir, "game.exe"),
                    Encoding.ASCII.GetBytes("MZ fake godot exe (no disable marker)"));
                File.WriteAllBytes(Path.Combine(gameDir, "game.pck"), pck.Build());
                return pck;
            }

            GameEntry Entry(string dir, uint format, string godotVer)
            {
                MakePck(dir, format, godotVer);
                var gameDir = Path.Combine(root, dir, "game");
                return new GameEntry
                {
                    Id = dir, Title = dir, EngineId = "godot",
                    RootDir = gameDir, ExePath = Path.Combine(gameDir, "game.exe")
                };
            }

            // 只需要 .json 的单条目项目（不碰二进制）
            TranslationProject Proj(bool withBinary)
            {
                var segs = new List<Segment>
                {
                    new() { Id = "a", File = "pck|strings.json", Locator = "a", Original = "Hello world",
                            Translated = "你好，世界", Kind = "message" }
                };
                if (withBinary)
                    segs.Add(new Segment
                    {
                        Id = "b", File = "pck|ui/text.gdc", Locator = "z0:5",
                        Original = "Start", Translated = "开始", Kind = "message"
                    });
                return new TranslationProject
                {
                    GameId = "x", GameTitle = "x", EngineId = "godot",
                    SourceLang = "en", TargetLang = "zh-CN", ProviderId = "echo", Segments = segs
                };
            }

            // ① Godot 3（v1）→ 拦
            var g3 = Entry("godot3", 1, "3.3.2");
            var r3 = GodotOverlay.CheckBuildable(g3, Proj(false));
            Check("覆盖包安全闸：Godot 3（pck v1）被拦下",
                !r3.ok && r3.reason.Contains("Godot 3"), r3.reason);

            // ② Godot 4.5 + 要改二进制 → 拦
            var g45 = Entry("godot45", 3, "4.5.1");
            var r45 = GodotOverlay.CheckBuildable(g45, Proj(true));
            Check("覆盖包安全闸：Godot 4.5 且要改 .gdc 被拦下",
                !r45.ok && r45.reason.Contains("4.5"), r45.reason);

            // ③ Godot 4.5 但只改文本 → 放行
            var r45b = GodotOverlay.CheckBuildable(g45, Proj(false));
            Check("覆盖包安全闸：Godot 4.5 只改文本时放行", r45b.ok, r45b.reason);

            // ④ Godot 4.4 + 改二进制 → 放行（这条路径实测通过）
            var g44 = Entry("godot44", 2, "4.4.1");
            var r44 = GodotOverlay.CheckBuildable(g44, Proj(true));
            Check("覆盖包安全闸：Godot 4.4 改 .gdc 放行", r44.ok, r44.reason);

            // ⑤ 禁用路径覆盖 → 拦（拦在更早的位置）
            var gd = Entry("disabled", 2, "4.4.1");
            File.WriteAllText(Path.Combine(gd.RootDir, "game.exe"),
                "fake exe without support for path overrides", new UTF8Encoding(false));
            var rd = GodotOverlay.CheckBuildable(gd, Proj(false));
            Check("覆盖包安全闸：禁用路径覆盖被拦下",
                !rd.ok && rd.reason.Contains("路径覆盖"), rd.reason);
        }
        catch (Exception ex)
        {
            Check("覆盖包安全闸：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }
    }
}
