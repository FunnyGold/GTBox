using System.IO;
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
}
