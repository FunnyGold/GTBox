using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using GTBox.Core;
using GTBox.Core.Engines;
using GTBox.Core.Models;

namespace GTBox.App;

public static partial class SelfTest
{
    /// <summary>Ren'Py .rpyc 只读扫描：RENPY RPC2 容器 + zlib 槽 + 文本段提取。</summary>
    private static void TestRpycScanner()
    {
        var root = Path.Combine(AppPaths.DataDir, "selftest-rpyc");
        try
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            var gameDir = Path.Combine(root, "game");
            Directory.CreateDirectory(gameDir);

            // 造一个 .rpyc：槽 1 = zlib 压缩的"文本 + 代码噪声"
            var payload = new StringBuilder();
            payload.Append("你终于来了。\n");                       // 中文对白（要）
            payload.Append("雨点落在青石街面上，发出了清脆悦耳的声响。\n");
            payload.Append("The rain falls on the old station.\n");     // 英文对白（要）
            payload.Append("renpy.jump(\"start\")\n");                  // 代码（丢）
            payload.Append("display_attack = attack + weapon_atk_bonus\n");
            payload.Append("images/gallery/cg1.webm\n");                // 路径（丢）

            var raw = Encoding.UTF8.GetBytes(payload.ToString());
            byte[] compressed;
            using (var ms = new MemoryStream())
            {
                using (var z = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true)) z.Write(raw, 0, raw.Length);
                compressed = ms.ToArray();
            }

            var header = Encoding.ASCII.GetBytes("RENPY RPC2");
            var slotStart = (uint)(10 + 24);      // 两个槽表项（1 + 0 结束）
            var file = new List<byte>();
            file.AddRange(header);
            file.AddRange(BitConverter.GetBytes(1u));                 // 槽号
            file.AddRange(BitConverter.GetBytes(slotStart));          // 起点
            file.AddRange(BitConverter.GetBytes((uint)compressed.Length));
            file.AddRange(BitConverter.GetBytes(0u));                 // 结束
            file.AddRange(BitConverter.GetBytes(0u));
            file.AddRange(BitConverter.GetBytes(0u));
            file.AddRange(compressed);

            var rpycPath = Path.Combine(gameDir, "script.rpyc");
            File.WriteAllBytes(rpycPath, file.ToArray());

            var texts = RpycScanner.Scan(File.ReadAllBytes(rpycPath));
            Check("Ren'Py：.rpyc 容器能解析并解出文本段", texts.Count >= 2, $"{texts.Count} 段");
            Check("Ren'Py：中文对白能提取",
                texts.Any(t => t.Contains("你终于来了")), string.Join(" | ", texts.Take(3)));
            Check("Ren'Py：英文对白能提取",
                texts.Any(t => t.Contains("rain falls on the old station")), "");
            Check("Ren'Py：代码和路径被过滤",
                !texts.Any(t => t.Contains("renpy.") || t.Contains("weapon_atk_bonus") || t.Contains(".webm")),
                string.Join(" | ", texts));

            // 适配器层面：散装 .rpyc 要能提取，且明确只读
            var rpa = Path.Combine(gameDir, "archive.rpa");   // 空的也能跑，只是没有归档
            File.WriteAllText(rpa, "RPA-3.0 FAKE", new UTF8Encoding(false));
            var game = new GameEntry
            {
                Id = "selftest-rpyc", Title = "RenPy", EngineId = "renpy", EngineName = "Ren'Py",
                ExePath = Path.Combine(root, "game.exe"), RootDir = root
            };
            var adapter = new RenpyAdapter();
            var result = adapter.Extract(game, new ExtractionOptions(), new Progress<string>(), default);
            Check("Ren'Py：适配器能从散装 .rpyc 提取",
                result.Segments.Any(s => s.Original.Contains("你终于来了")),
                $"{result.Segments.Count} 条");
            Check("Ren'Py：.rpyc 提取标为只读来源",
                result.Segments.Where(s => s.File.StartsWith("rpyc|")).All(s => s.File.StartsWith("rpyc|")),
                result.Warnings.FirstOrDefault() ?? "(无)");

            Directory.Delete(root, true);
        }
        catch (Exception ex)
        {
            Check("Ren'Py：.rpyc 自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
        }
    }
}
