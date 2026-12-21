using GTBox.Core.Engines;
using GTBox.Core.Models;
using System.Reflection;
using System.Text.RegularExpressions;

var sample = "const h=`<div id=\"app\">Welcome</div>`;const t=`Player ${id} joined`;const who=\"Guest\";const u=`Hello ${who}`;";
var tpl = ElectronAdapter.ExtractTemplateUiTexts(sample, new ExtractionOptions());
Console.WriteLine("OUT: " + string.Join(" | ", tpl));
var ty = typeof(ElectronAdapter);
var rxT = (Regex)ty.GetField("TemplateLiteralRx", BindingFlags.NonPublic|BindingFlags.Static)!.GetValue(null)!;
var rxQ = (Regex)ty.GetField("TemplateQuotedRx", BindingFlags.NonPublic|BindingFlags.Static)!.GetValue(null)!;
Console.WriteLine("templates=" + rxT.Matches(sample).Count);
var jsCode = rxT.Replace(sample, m => new string(' ', m.Length));
Console.WriteLine("masked1=[" + jsCode + "]");
jsCode = rxQ.Replace(jsCode, m => new string(' ', m.Length));
Console.WriteLine("masked2=[" + jsCode + "]");
Console.WriteLine("id match in masked: " + Regex.Match(jsCode, @"(?:^|[;,{(\s])id\s*=").Success);