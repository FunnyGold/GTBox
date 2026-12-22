using System.Text;
using GTBox.Core.Runtime;

// 复刻 review scriptgen 的测试词典，输出待 Node 假 DOM 执行的注入脚本。
var full = new Dictionary<string, string> {
  ["Play now Patreon"] = "现在开始支持 Patreon",
  ["Play now"] = "立即",
  ["Click here to continue"] = "点击这里继续",
  ["here"] = "这里",
  ["Continue\n"] = "继续",
  ["Continue"] = "继续",
  ["Line one."] = "第一行。",
  ["Line two."] = "第二行。",
  ["A new line!"] = "新的一行！",
  ["Next label"] = "下一标签",
  ["Third label"] = "第三标签",
  ["Hello there, traveler. Welcome to the town!"] = "你好，旅行者。欢迎来到小镇！"
};
string script = RuntimeInjection.BuildScript(
  System.Text.Json.JsonSerializer.Serialize(full),
  System.Text.Json.JsonSerializer.Serialize(full),
  false);
File.WriteAllText(args[0], script, new UTF8Encoding(false));
Console.WriteLine("wrote " + args[0] + " chars=" + script.Length);
