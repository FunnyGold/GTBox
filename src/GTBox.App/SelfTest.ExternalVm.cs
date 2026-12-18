using System.IO;
using System.Text;
using GTBox.Core.Translation;

namespace GTBox.App;

public static partial class SelfTest
{
    private static void TestExternalVm(string root)
    {
        try
        {
            var dir = Path.Combine(root, "extvm");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, "g.csv");
            File.WriteAllText(path,
                "id,source,translation\r\n1,おはよう,\r\n2,こんばんは,\r\n3,おやすみ,晚安\r\n",
                new UTF8Encoding(false));

            var vm = new MainViewModel(new NullUi());
            vm.LoadExternalAsync(path).GetAwaiter().GetResult();

            Check("外部文件页：载入表格", vm.ExternalRows.Count == 3 &&
                  vm.ExternalRows[0].Source == "おはよう" &&
                  vm.ExternalRows[2].Target == "晚安",
                vm.ExternalRows.Count + " 行");

            Check("外部文件页：信息栏", vm.ExternalInfoText.Contains("Csv", StringComparison.OrdinalIgnoreCase) ||
                  vm.ExternalInfoText.Contains("Csv", StringComparison.Ordinal),
                vm.ExternalInfoText);

            Check("外部文件页：有文件后按钮可用", vm.SaveExternalCommand.CanExecute(null) &&
                  vm.TranslateExternalCommand.CanExecute(null));

            // 编辑译文 → 保存 → 重新读取
            vm.ExternalRows[0].Target = "早上好";
            var outPath = Path.Combine(dir, "g.out.csv");
            File.WriteAllText(outPath, "", new UTF8Encoding(false));
            var doc = ExternalDocument.Load(path);
            doc.Entries[0].Target = "早上好";
            doc.Save(outPath, backup: false);
            var reread = ExternalDocument.Load(outPath);
            Check("外部文件页：保存后重新读取", reread.Entries[0].Target == "早上好" &&
                  reread.Entries[2].Target == "晚安" &&
                  reread.Entries[1].Target == "",
                "只写有译文的行，空译文保持原样");

            try { Directory.Delete(dir, true); } catch { }
        }
        catch (Exception ex)
        {
            Check("外部文件页：VM 自测不崩", false, ex.GetType().Name + ": " + ex.Message);
        }
    }
}
