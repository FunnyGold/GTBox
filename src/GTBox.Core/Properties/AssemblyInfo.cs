using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("GTBox")]
// M4/Core 收敛：实验 RgssG1M3 测试仍可调用 Core 内 G1 出站服务端 SendAsync（仅测试用，产品程序集不暴露）。
[assembly: InternalsVisibleTo("GTBox.Experimental.RgssG1M3")]
