// 独立测试宿主的极薄桩：只提供 Segment 模型与 SelfTest.Check，不复制生产实现。
namespace GTBox.Core.Models
{
    public sealed class Segment
    {
        public string Original { get; set; } = "";
        public string Translated { get; set; } = "";
    }
}

namespace GTBox.App
{
    public static partial class SelfTest
    {
        public static int Passed { get; private set; }
        public static int Failed { get; private set; }

        private static void Check(string name, bool ok, string detail)
        {
            if (ok) { Passed++; Console.WriteLine("PASS " + name); }
            else { Failed++; Console.WriteLine("FAIL " + name + " :: " + detail); }
        }

        public static int RunRuntimeInjectionP0(string root)
        {
            TestRuntimeInjectionP0(root);
            Console.WriteLine($"--- {Passed}/{Passed + Failed} passed ---");
            return Failed == 0 ? 0 : 1;
        }
    }
}
