#:package Mono.Cecil@0.11.6
using Mono.Cecil;
// icallcheck <plugin.dll>      (reads the install from SPT5_PATH)
// Trap 36. Il2CppInterop "unstrips" Unity members the game never compiled: the interop body calls an icall through an
// <icall>DelegateField filled by IL2CPP.ResolveICall. On EFT 1.3.5 that only works if the loader can name the icall: it is in
// the loader's engine-name table (tushonka.log, "answered from a table" / "replaced under") or the game compiled its wrapper
// (a NativeMethodInfoPtr_<icall>_ field next to it). This walks every interop method the plugin calls (and what those call,
// 4 levels) and lists the icalls that satisfy neither: each fails with "ICall ... was not resolved" at its first call.
var spt = Environment.GetEnvironmentVariable("SPT5_PATH") ?? throw new InvalidOperationException("Set SPT5_PATH to your SPT 5 folder.");
var interop = Path.Combine(spt, @"BepInEx\interop");
var log = Path.Combine(spt, "tushonka.log");
if (!File.Exists(log)) throw new InvalidOperationException($"{log} not found: launch the game once.");
var table = new HashSet<string>();
foreach (var line in File.ReadLines(log))
{
    var m = System.Text.RegularExpressions.Regex.Match(line, @"^icall: (\S+) (answered from a table|replaced under)");
    if (m.Success) table.Add(m.Groups[1].Value);
}

var resolver = new DefaultAssemblyResolver();
resolver.AddSearchDirectory(interop);
resolver.AddSearchDirectory(Path.Combine(spt, @"BepInEx\core"));
var plugin = AssemblyDefinition.ReadAssembly(args[0], new ReaderParameters { AssemblyResolver = resolver });
var interopNames = Directory.GetFiles(interop, "*.dll").Select(Path.GetFileNameWithoutExtension).ToHashSet();
var visited = new HashSet<string>();
var missing = new SortedDictionary<string, SortedSet<string>>();
int named = 0;

void Walk(MethodDefinition md, string origin, int depth)
{
    if (md == null || !md.HasBody || depth > 4 || !visited.Add(md.FullName + "|" + origin)) return;
    foreach (var ins in md.Body.Instructions)
    {
        if (ins.Operand is FieldReference fr && fr.Name.EndsWith("DelegateField"))
        {
            var icall = fr.Name[..^"DelegateField".Length];
            var owner = fr.DeclaringType.Resolve();
            var engineName = (owner?.FullName ?? fr.DeclaringType.FullName).Replace('/', '/') + "::" + icall;
            var wrapped = owner != null && owner.Fields.Any(f => f.Name.StartsWith("NativeMethodInfoPtr_" + icall + "_"));
            if (wrapped || table.Contains(engineName)) { named++; continue; }
            if (!missing.TryGetValue(engineName, out var s)) missing[engineName] = s = new SortedSet<string>();
            s.Add(origin);
        }
        else if (ins.Operand is MethodReference mr && interopNames.Contains(mr.DeclaringType.Scope.Name.Replace(".dll", "")))
        {
            MethodDefinition next;
            try { next = mr.Resolve(); } catch { continue; }
            if (next != null && next.DeclaringType.Module.Assembly.Name.Name != "Il2CppInterop.Runtime") Walk(next, origin, depth + 1);
        }
    }
}

foreach (var t in plugin.MainModule.GetTypes())
    foreach (var m in t.Methods.Where(m => m.HasBody))
        foreach (var ins in m.Body.Instructions)
        {
            if (ins.Operand is not MethodReference r || !interopNames.Contains(r.DeclaringType.Scope.Name.Replace(".dll", ""))) continue;
            MethodDefinition md;
            try { md = r.Resolve(); } catch { continue; }
            Walk(md, $"{r.DeclaringType.Name}.{r.Name} in {t.Name}.{m.Name}", 0);
        }

Console.WriteLine($"loader table: {table.Count} names; unstripped icalls reached that resolve: {named}; that DON'T: {missing.Count}");
foreach (var (k, v) in missing)
    Console.WriteLine($"  {k}\n      <- {string.Join("\n      <- ", v.Take(3))}{(v.Count > 3 ? $" (+{v.Count - 3} more)" : "")}");
return missing.Count == 0 ? 0 : 1;
