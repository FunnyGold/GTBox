using Mono.Cecil;
using Mono.Cecil.Cil;

// 只读 IL 探针：在 XUnity.AutoTranslator.Plugin.Core.dll 里定位包含指定字符串/类型名的方法，并打印 IL。
// 用法：
//   XUnityIlProbe find <dll> <literal>            查找引用该字符串字面量的方法
//   XUnityIlProbe types <dll> <regex>             列出匹配的类型
//   XUnityIlProbe methods <dll> <typeRegex>       列出匹配类型的方法名
//   XUnityIlProbe il <dll> <typeFullName> [methodRegex]  打印指定类型的 IL
if (args.Length < 2)
{
    Console.WriteLine("usage: XUnityIlProbe <find|types|methods|il> <dll> ...");
    return 2;
}

var mode = args[0];
var dll = args[1];
var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(Path.GetDirectoryName(Path.GetFullPath(dll))!);
resolver.AddSearchDirectory(@"E:\Downloads\DeepSeek\gtbox-compat-20261221\other\offline\xunity-bepinex5\BepInEx\core");
using var asm = AssemblyDefinition.ReadAssembly(dll, new ReaderParameters { AssemblyResolver = resolver, ReadSymbols = false });

IEnumerable<TypeDefinition> AllTypes()
{
    foreach (var t in asm.MainModule.Types)
    {
        var stack = new Stack<TypeDefinition>();
        stack.Push(t);
        while (stack.Count > 0)
        {
            var cur = stack.Pop();
            yield return cur;
            foreach (var n in cur.NestedTypes) stack.Push(n);
        }
    }
}

IEnumerable<MethodDefinition> AllMethods(TypeDefinition t)
{
    foreach (var m in t.Methods) yield return m;
}

string RenderInstruction(MethodDefinition m, Instruction i)
{
    object op = i.Operand;
    string extra = "";
    if (op is Instruction target) extra = $" IL_{target.Offset:x4}";
    else if (op is Instruction[] arr) extra = " [" + string.Join(",", arr.Select(x => $"IL_{x.Offset:x4}")) + "]";
    else if (op is string s) extra = " \"" + s.Replace("\r", "\\r").Replace("\n", "\\n") + "\"";
    else if (op is MethodReference mr) extra = " " + mr.DeclaringType?.FullName + "::" + mr.Name;
    else if (op is FieldReference fr) extra = " " + fr.DeclaringType?.FullName + "::" + fr.Name;
    else if (op is TypeReference tr) extra = " " + tr.FullName;
    else if (op is ParameterDefinition pd) extra = " " + pd.Name;
    else if (op is VariableDefinition vd) extra = " V_" + vd.Index;
    else if (op != null) extra = " " + op;
    return $"IL_{i.Offset:x4}: {i.OpCode.Name}{extra}";
}

if (mode == "find")
{
    var literal = args[2];
    foreach (var t in AllTypes())
        foreach (var m in AllMethods(t))
        {
            if (!m.HasBody) continue;
            if (m.Body.Instructions.Any(i => i.Operand is string s && s.Contains(literal, StringComparison.Ordinal)))
                Console.WriteLine($"{t.FullName}::{m.FullName}");
        }
    return 0;
}
if (mode == "fieldrefs")
{
    var fieldName = args[2];
    foreach (var t in AllTypes())
        foreach (var m in AllMethods(t))
        {
            if (!m.HasBody) continue;
            if (m.Body.Instructions.Any(i => i.Operand is FieldReference f && f.Name.Contains(fieldName, StringComparison.Ordinal)))
                Console.WriteLine($"{t.FullName}::{m.FullName}");
            else if (m.Body.Instructions.Any(i => i.Operand is MethodReference mr && mr.Name.Contains(fieldName, StringComparison.Ordinal)))
                Console.WriteLine($"{t.FullName}::{m.FullName}  [method {fieldName}]");
        }
    return 0;
}
if (mode == "types")
{
    var rx = new System.Text.RegularExpressions.Regex(args[2]);
    foreach (var t in AllTypes())
        if (rx.IsMatch(t.FullName)) Console.WriteLine(t.FullName);
    return 0;
}
if (mode == "methods")
{
    var rx = new System.Text.RegularExpressions.Regex(args[2]);
    foreach (var t in AllTypes())
    {
        if (!rx.IsMatch(t.FullName)) continue;
        Console.WriteLine("== " + t.FullName);
        foreach (var m in t.Methods) Console.WriteLine("   " + m.Name + "(" + string.Join(", ", m.Parameters.Select(p => p.ParameterType.Name)) + ")");
    }
    return 0;
}
if (mode == "il")
{
    var typeName = args[2];
    var rx = args.Length > 3 ? new System.Text.RegularExpressions.Regex(args[3]) : null;
    foreach (var t in AllTypes())
    {
        if (!t.FullName.Equals(typeName, StringComparison.Ordinal) && !t.Name.Equals(typeName, StringComparison.Ordinal)) continue;
        foreach (var m in t.Methods)
        {
            if (rx != null && !rx.IsMatch(m.Name)) continue;
            Console.WriteLine($"===== {t.FullName}::{m.Name}({string.Join(", ", m.Parameters.Select(p => p.ParameterType.Name))}) -> {m.ReturnType.Name}");
            if (!m.HasBody) { Console.WriteLine("   <no body>"); continue; }
            foreach (var v in m.Body.Variables) Console.WriteLine($"   local V_{v.Index}: {v.VariableType.FullName}");
            foreach (var i in m.Body.Instructions) Console.WriteLine("   " + RenderInstruction(m, i));
            foreach (var eh in m.Body.ExceptionHandlers)
                Console.WriteLine($"   EH {eh.HandlerType}: try IL_{eh.TryStart?.Offset:x4}-IL_{eh.TryEnd?.Offset:x4} handler IL_{eh.HandlerStart?.Offset:x4}-IL_{eh.HandlerEnd?.Offset:x4} catch={eh.CatchType?.FullName}");
        }
        return 0;
    }
    Console.WriteLine("type not found");
    return 1;
}
return 2;
