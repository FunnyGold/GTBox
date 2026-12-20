using System;
using System.IO;
using System.Linq;
using System.Text;
using GTBox.Core.Engines;
class P {
  static void Main(string[] a) {
    Console.OutputEncoding = new UTF8Encoding(false);
    foreach (var f in a) {
      Console.WriteLine("=== " + Path.GetFileName(f));
      var raw = RpycScanner.ReadSlots(File.ReadAllBytes(f));
      foreach (var s in raw) {
        var list = PickleStrings.Extract(s.Data, out var done);
        Console.WriteLine($"slot {s.Number} len={s.Data.Length} completed={done} strings={list.Count}");
        foreach (var x in list) Console.WriteLine("  [" + x.Replace("\n","\\n").Replace("\r","") + "]");
      }
    }
  }
}
