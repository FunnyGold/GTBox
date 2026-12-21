using System.Text;
using GTBox.Core.Runtime;

var dict = new Dictionary<string,string> {
  ["Play now Patreon"] = "现在开始支持 Patreon",
  ["Play now"] = "立即",
  ["Continue\n"] = "继续",
  ["Continue"] = "继续",
  ["Line one."] = "第一行。",
  ["Line two."] = "第二行。",
  ["A new line!"] = "新的一行！"
};
var dict2 = new Dictionary<string,string> {
  ["Play now Patreon"] = "现在开始支持 Patreon",
  ["Play now"] = "立即",
  ["Click here to continue"] = "点击这里继续",
  ["here"] = "这里"
};
var raw = new Dictionary<string,string>();
foreach (var kv in dict) raw[kv.Key] = kv.Key;
var full = dict.Concat(dict2).GroupBy(k=>k.Key).ToDictionary(g=>g.Key,g=>g.First().Value);
string script = RuntimeInjection.BuildScript(
  System.Text.Json.JsonSerializer.Serialize(full),
  System.Text.Json.JsonSerializer.Serialize(full),
  false);
File.WriteAllText(args[0], script, new UTF8Encoding(false));
Console.WriteLine("wrote " + args[0] + " chars=" + script.Length);

