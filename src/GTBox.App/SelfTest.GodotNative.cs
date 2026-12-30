using System.IO;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>T5-B（Round143）：Godot 原生桥精确桶表/PE RVA 映射/未知文件 fail-closed 自测（不启动游戏、不注入）。</summary>
    private static void TestGodotNativeBuckets()
    {
        try
        {
            var expectedIds = new[] { "godot_4_6_0_x64", "godot_4_7_2_mobhent_x64", "godot_4_4_1_goingflat_x64", "godot_4_7_0_justan_x64" };
            var expectedHooks = new[] { 4, 1, 4, 1 };
            var buckets = GodotNativeBuckets.All;
            var tableOk = buckets.Count == 4
                && expectedIds.All(id => buckets.Any(b => b.Id == id))
                && buckets.All(b => b.Sha256.Length == 64 && b.Sha256.All(c => Uri.IsHexDigit(c)) && b.FileSize > 0 && b.ImageSize > 0)
                && buckets.Select((b, i) => b.Hooks.Count == expectedHooks[i]).All(x => x)
                && buckets.All(b => b.Hooks.All(h => h.StolenLength == h.ExpectedHex.Length / 2 && h.Rva > 0))
                && buckets.Single(b => b.Id == "godot_4_7_0_justan_x64").NeedsEarlyInject
                && buckets.Where(b => b.Id != "godot_4_7_0_justan_x64").All(b => !b.NeedsEarlyInject);
            Check("Godot 原生桥桶表：4 精确桶 id/64hex SHA/大小/钩子数(4,1,4,1)/搬迁长度=入口字节长度/仅 Justan early",
                tableOk, string.Join(",", buckets.Select(b => b.Id + ":" + b.Hooks.Count)));

            var secs = new List<GodotNativeBuckets.PeSection>
            {
                new(".text", 0x200, 0x1000, 0x200, 0x400),
                new("bss", 0x400, 0x2000, 0x200, 0x800),
            };
            var mapOk = GodotNativeBuckets.TryRvaToRaw(secs, 0x1010, out var r1) && r1 == 0x410
                && GodotNativeBuckets.TryRvaToRaw(secs, 0x11FF, out var r2) && r2 == 0x5FF
                && !GodotNativeBuckets.TryRvaToRaw(secs, 0x1200, out _)
                && !GodotNativeBuckets.TryRvaToRaw(secs, 0x2250, out _)
                && !GodotNativeBuckets.TryRvaToRaw(secs, 0x800, out _);
            var tmp = Path.Combine(AppPaths.DataDir, "selftest-godotnative-notpe.txt");
            Directory.CreateDirectory(AppPaths.DataDir);
            File.WriteAllText(tmp, "not a pe");
            var bad = GodotNativeBuckets.Check(tmp);
            try { File.Delete(tmp); } catch { }
            Check("Godot 原生桥 RVA→raw 映射与未知/非 PE fail-closed",
                mapOk && !bad.Matches && !bad.KnownBucket && !string.IsNullOrEmpty(bad.Error),
                $"map={mapOk} badErr={bad.Error}");
        }
        catch (Exception ex)
        {
            Check("Godot 原生桥桶表自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }

    /// <summary>Round229：启动 map 预检（不启动游戏/不注入），拒绝缺失、空、仅空白、仅注释与非法 UTF-8。</summary>
    private static void TestGodotNativeStartupMapFile()
    {
        try
        {
            var dir = Path.Combine(AppPaths.DataDir, "selftest-godotnative-mapfile");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            var missing = Path.Combine(dir, "missing.map");
            var empty = Path.Combine(dir, "empty.map");
            File.WriteAllBytes(empty, Array.Empty<byte>());
            var blank = Path.Combine(dir, "blank.map");
            File.WriteAllText(blank, " \t\r\n\t \n", new UTF8Encoding(false));
            var comments = Path.Combine(dir, "comments.map");
            File.WriteAllText(comments, "# 注释\n  # 另一个注释\n", new UTF8Encoding(false));
            var invalid = Path.Combine(dir, "invalid-utf8.map");
            File.WriteAllBytes(invalid, new byte[] { 0xff, 0xfe, 0x0a });
            var valid = Path.Combine(dir, "valid.map");
            File.WriteAllText(valid, "# 注释\nA=>乙\n", new UTF8Encoding(false));
            var missingProblem = GodotNativeSession.StartupMapFileProblem(missing);
            var emptyProblem = GodotNativeSession.StartupMapFileProblem(empty);
            var blankProblem = GodotNativeSession.StartupMapFileProblem(blank);
            var commentsProblem = GodotNativeSession.StartupMapFileProblem(comments);
            var invalidProblem = GodotNativeSession.StartupMapFileProblem(invalid);
            var validProblem = GodotNativeSession.StartupMapFileProblem(valid);
            var ok = missingProblem is not null && emptyProblem is not null && blankProblem is not null
                && commentsProblem is not null && invalidProblem is not null && validProblem is null;
            Check("Godot 原生桥启动 map 预检：缺失/空/仅空白/仅注释/非法UTF-8拒绝，注释+有效行通过",
                ok, $"missing={missingProblem} empty={emptyProblem} blank={blankProblem} comments={commentsProblem} invalid={invalidProblem} valid={validProblem ?? "ok"}");
            try { Directory.Delete(dir, true); } catch { }
        }
        catch (Exception ex)
        {
            Check("Godot 原生桥启动 map 预检自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
