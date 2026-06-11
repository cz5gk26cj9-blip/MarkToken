using System;
using System.Reflection;

var path = "./bin/Debug/net7.0/TonSdk.Core.dll";
if (args.Length > 0) path = args[0];
if (!System.IO.File.Exists(path))
{
    Console.Error.WriteLine($"Assembly not found: {path}");
    return 1;
}

var asm = Assembly.LoadFrom(path);
Console.WriteLine($"Loaded: {asm.FullName}");

if (args.Length > 1)
{
    var typeName = args[1];
    var t = asm.GetType(typeName, false, true);
    if (t == null) { Console.Error.WriteLine($"Type not found: {typeName}"); return 2; }
    Console.WriteLine($"Type: {t.FullName}");
    foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)) Console.WriteLine($"  Field: {f.Name} : {f.FieldType.Name}");
    foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)) Console.WriteLine($"  Property: {p.Name} : {p.PropertyType.Name}");
    foreach (var c in t.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)) Console.WriteLine($"  Constructor: ({string.Join(',', Array.ConvertAll(c.GetParameters(), pp=>pp.ParameterType.Name))})");
    foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
    {
        var parms = m.GetParameters();
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < parms.Length; i++) { if (i > 0) sb.Append(", "); sb.Append(parms[i].ParameterType.Name).Append(' ').Append(parms[i].Name); }
        Console.WriteLine("  Method: " + m.Name + "(" + sb.ToString() + ") : " + m.ReturnType.Name);
    }
}
else
{
    foreach (var t in asm.GetTypes())
    {
        if (!t.IsPublic) continue;
        Console.WriteLine($"Type: {t.FullName}");
        foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
        {
            var parms = m.GetParameters();
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < parms.Length; i++) { if (i > 0) sb.Append(", "); sb.Append(parms[i].ParameterType.Name).Append(' ').Append(parms[i].Name); }
            Console.WriteLine("  Method: " + m.Name + "(" + sb.ToString() + ") : " + m.ReturnType.Name);
        }
    }
}

return 0;
