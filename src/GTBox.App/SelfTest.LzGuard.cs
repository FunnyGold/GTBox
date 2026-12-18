using System.IO;
using GTBox.Core.CommandLine;

namespace GTBox.App;

/// <summary>
/// lz 命令的输入守卫：以前 `lz --file 某.xp3`（几百 MB 二进制）会把整份文件当文本读进来
/// 再做 LZ 压缩 —— 直接卡死。现在大文件/二进制都要被拒绝并给出提示。
/// </summary>
public static partial class SelfTest
{
    private static void TestLzGuard(string root)
    {
        var dir = Path.Combine(root, "LzGuard");
        Directory.CreateDirectory(dir);
        try
        {
            // ① 正常小文本仍可用
            var txt = Path.Combine(dir, "ok.txt");
            File.WriteAllText(txt, "hello 你好");
            var codeOk = LzCommand.Run(new[] { "--file", txt });
            Check("lz：正常小文本仍能压缩", codeOk == 0, "exit=" + codeOk);

            // ② 含 NUL 的二进制被拒绝
            var bin = Path.Combine(dir, "bin.dat");
            File.WriteAllBytes(bin, new byte[] { 0x47, 0x44, 0x50, 0x43, 0, 0, 1, 2 });
            var codeBin = LzCommand.Run(new[] { "--file", bin });
            Check("lz：二进制文件被拒绝（不再卡死）", codeBin == 1, "exit=" + codeBin);

            // ③ 超大文本被拒绝
            var big = Path.Combine(dir, "big.txt");
            using (var fs = new FileStream(big, FileMode.Create, FileAccess.Write))
                fs.SetLength(16L * 1024 * 1024);   // 16MB 的空洞文件
            var codeBig = LzCommand.Run(new[] { "--file", big });
            Check("lz：超过 8MB 的文件被拒绝", codeBig == 1, "exit=" + codeBig);

            // ④ 不存在的文件给明确错误
            var codeMissing = LzCommand.Run(new[] { "--file", Path.Combine(dir, "nope.txt") });
            Check("lz：不存在的文件明确报错", codeMissing == 1, "exit=" + codeMissing);
        }
        catch (Exception ex)
        {
            Check("lz 守卫：自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }
}
