using System.Reflection;
using System.Runtime.CompilerServices;
// Forces the JIT to compile interop methods (without running them) and lists those whose generated IL is
// invalid: they throw InvalidProgramException in game on first call.
//   dotnet run -- <SPT5 path> <Assembly> <Type|*> [methodRegex]
var root = args[0];
var dirs = new[] { Path.Combine(root, "BepInEx", "interop"), Path.Combine(root, "BepInEx", "core"), Path.Combine(root, "dotnet") };
AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
{
    var name = new AssemblyName(e.Name).Name + ".dll";
    foreach (var d in dirs) { var p = Path.Combine(d, name); if (File.Exists(p)) return Assembly.LoadFrom(p); }
    return null;
};
if (args[1] == "--refs")
{
    // Every interop method a built plugin calls, JIT-compiled: dotnet run -- <SPT5> --refs <plugin.dll>...
    int okR = 0, badR = 0; var seen = new HashSet<MethodBase>();
    foreach (var pluginPath in args.Skip(2))
    {
        dirs = dirs.Append(Path.GetDirectoryName(Path.GetFullPath(pluginPath))).ToArray();
        var plugin = Assembly.LoadFrom(pluginPath);
        Type[] pts; try { pts = plugin.GetTypes(); } catch (ReflectionTypeLoadException e) { pts = e.Types.Where(t => t != null).ToArray(); }
        foreach (var t in pts)
        foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly).Cast<MethodBase>()
                     .Concat(t.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)))
        {
            byte[] il; try { il = m.GetMethodBody()?.GetILAsByteArray(); } catch { continue; }
            if (il == null) continue;
            for (int i = 0; i + 4 < il.Length; i++)
            {
                if (il[i] != 0x28 && il[i] != 0x6F && il[i] != 0x73) continue;   // call, callvirt, newobj
                int token = BitConverter.ToInt32(il, i + 1);
                if ((token >> 24) != 0x0A && (token >> 24) != 0x06 && (token >> 24) != 0x2B) continue;
                MethodBase target;
                try { target = m.Module.ResolveMethod(token, t.IsGenericType ? t.GetGenericArguments() : null, m.IsGenericMethod ? m.GetGenericArguments() : null); } catch { continue; }
                Check(target, Path.GetFileName(pluginPath), t.Name + "." + m.Name, 0);
            }
        }
    }
    Console.WriteLine($"{okR} interop methods reachable from the plugins compile, {badR} invalid");
    return;

    // JIT-compiles an interop method, then follows its own calls into other interop methods (a wrapper
    // that compiles can still call one that doesn't, e.g. Mesh.SetVertices(arr,int,int) -> (...,flags)).
    void Check(MethodBase target, string plugin, string from, int depth)
    {
        var loc = target?.DeclaringType?.Assembly.Location ?? "";
        if (!loc.Contains(Path.Combine("BepInEx", "interop")) || target.DeclaringType.IsArray || !seen.Add(target)
            || target.ContainsGenericParameters || target.IsAbstract) return;
        try { RuntimeHelpers.PrepareMethod(target.MethodHandle); okR++; }
        catch (Exception e)
        {
            badR++;
            Console.WriteLine($"BAD  {plugin}: {target.DeclaringType.FullName}.{target.Name}({string.Join(", ", target.GetParameters().Select(p => p.ParameterType.Name))}) <- {from} : {(e is TargetInvocationException x ? x.InnerException : e).GetType().Name}");
            return;
        }
        if (depth >= 3) return;
        byte[] il; try { il = target.GetMethodBody()?.GetILAsByteArray(); } catch { return; }
        if (il == null) return;
        for (int i = 0; i + 4 < il.Length; i++)
        {
            if (il[i] != 0x28 && il[i] != 0x6F && il[i] != 0x73) continue;
            int token = BitConverter.ToInt32(il, i + 1);
            if ((token >> 24) != 0x0A && (token >> 24) != 0x06 && (token >> 24) != 0x2B) continue;
            MethodBase next;
            try { next = target.Module.ResolveMethod(token, target.DeclaringType.IsGenericType ? target.DeclaringType.GetGenericArguments() : null, target.IsGenericMethod ? target.GetGenericArguments() : null); } catch { continue; }
            Check(next, plugin, from + " via " + target.DeclaringType.Name + "." + target.Name, depth + 1);
        }
    }
}
var asm = Assembly.LoadFrom(Path.Combine(dirs[0], args[1] + ".dll"));
var rx = new System.Text.RegularExpressions.Regex(args.Length > 3 ? args[3] : ".");
Type[] types; try { types = asm.GetTypes(); } catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t != null).ToArray(); }
int ok = 0, bad = 0;
foreach (var t in types.Where(t => args[2] == "*" || t.Name == args[2] || t.FullName == args[2]))
{
    foreach (var m in t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
    {
        if (!rx.IsMatch(m.Name) || m.IsAbstract || m.ContainsGenericParameters) continue;
        try { RuntimeHelpers.PrepareMethod(m.MethodHandle); ok++; }
        catch (Exception e)
        {
            bad++;
            var ex = e is TargetInvocationException tie ? tie.InnerException : e;
            Console.WriteLine($"BAD  {t.FullName}.{m.Name}({string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name))}) : {ex?.GetType().Name}");
        }
    }
}
Console.WriteLine($"{ok} compile, {bad} invalid");
