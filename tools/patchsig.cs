#:package System.Reflection.MetadataLoadContext@10.0.0
using System.Reflection;
// patchsig <plugin.dll>      (reads the install from SPT5_PATH)
// Every attribute-declared Harmony patch in a built plugin, checked against its target in the interop assemblies: the target
// exists (and is one overload), __instance fits the target type, __result is the target's return type, each named argument
// exists on the target with the same type, and no ___field injection (trap 16). Patches registered in code (harmony.Patch) and
// classes with TargetMethod(s) are listed as SKIP: check those by hand. The compiler checks none of this.
var spt = Environment.GetEnvironmentVariable("SPT5_PATH") ?? throw new InvalidOperationException("Set SPT5_PATH to your SPT 5 folder.");
var plugin = Path.GetFullPath(args[0]);
// (SPT_Runtime: plugins that also carry server code reference its assemblies)
var dirs = new[] { @"BepInEx\interop", @"BepInEx\core", "dotnet", @"BepInEx\plugins\sptushonka", "SPT_Runtime" }.Select(d => Path.Combine(spt, d));
var paths = dirs.Where(Directory.Exists)
    .SelectMany(d => Directory.GetFiles(d, "*.dll", d.EndsWith("SPT_Runtime") ? SearchOption.TopDirectoryOnly : SearchOption.AllDirectories)).Append(plugin)
    .GroupBy(Path.GetFileName).Select(g => g.First()).ToList();
using var ctx = new MetadataLoadContext(new PathAssemblyResolver(paths), "System.Private.CoreLib");
var asm = ctx.LoadFromAssemblyPath(plugin);
const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
string[] special = { "__state", "__originalMethod", "__args", "__exception", "__runOriginal", "__instance", "__result", "__resultRef" };
int ok = 0, bad = 0, skip = 0;

Type[] types;
try { types = asm.GetTypes(); }
catch (ReflectionTypeLoadException e) { types = e.Types.Where(x => x != null).ToArray()!; }

foreach (var t in types)
{
    // SPTushonka ModulePatch: the target comes from GetTargetMethod() at run time
    if (BaseNames(t).Contains("ModulePatch")) { skip++; Console.WriteLine($"SKIP {t.FullName}: ModulePatch (GetTargetMethod), check by hand"); continue; }
    List<CustomAttributeData> classAttrs;
    try { classAttrs = t.GetCustomAttributesData().Where(a => a.AttributeType.Name == "HarmonyPatch").ToList(); }
    catch (FileNotFoundException) { continue; }      // an attribute from an assembly outside the install
    if (classAttrs.Count == 0 && !t.GetMethods(All).Any(m => m.GetCustomAttributesData().Any(a => a.AttributeType.Name == "HarmonyPatch"))) continue;
    if (t.GetMethods(All).Any(m => m.Name is "TargetMethod" or "TargetMethods")) { skip++; Console.WriteLine($"SKIP {t.FullName}: TargetMethod(s), check by hand"); continue; }
    var patchMethods = t.GetMethods(All).Where(m => m.GetCustomAttributesData().Any(a => a.AttributeType.Name is "HarmonyPrefix" or "HarmonyPostfix" or "HarmonyFinalizer")
        || (classAttrs.Count > 0 && m.Name is "Prefix" or "Postfix" or "Finalizer")).ToList();

    foreach (var pm in patchMethods)
    {
        Type target = null; string name = null; Type[] argTypes = null; var kind = "Normal";
        foreach (var a in classAttrs.Concat(pm.GetCustomAttributesData().Where(x => x.AttributeType.Name == "HarmonyPatch")))
            foreach (var arg in a.ConstructorArguments)
            {
                if (arg.Value is Type ty) target = ty;
                else if (arg.Value is string s) name = s;
                else if (arg.Value is System.Collections.ObjectModel.ReadOnlyCollection<CustomAttributeTypedArgument> arr) argTypes = arr.Select(x => (Type)x.Value!).ToArray();
                else if (arg.ArgumentType.Name == "MethodType") kind = arg.Value switch { 1 => "Getter", 2 => "Setter", 3 => "Constructor", 4 => "StaticConstructor", _ => "Normal" };
            }

        var label = $"{t.Name}.{pm.Name}";
        if (target == null) { bad++; Console.WriteLine($"BAD  {label}: no target type"); continue; }
        MethodBase m;
        if (kind == "Constructor")
        {
            var ctors = target.GetConstructors(All).Where(c => argTypes == null || c.GetParameters().Select(p => p.ParameterType.FullName).SequenceEqual(argTypes.Select(x => x.FullName))).ToList();
            if (ctors.Count != 1) { bad++; Console.WriteLine($"BAD  {label}: {target.Name} has {ctors.Count} matching constructors"); continue; }
            m = ctors[0];
        }
        else
        {
            var mname = kind == "Getter" ? "get_" + name : kind == "Setter" ? "set_" + name : name;
            var cands = target.GetMethods(All).Where(x => x.Name == mname).ToList();
            if (argTypes != null) cands = cands.Where(x => x.GetParameters().Select(p => p.ParameterType.FullName).SequenceEqual(argTypes.Select(y => y.FullName))).ToList();
            if (cands.Count == 0) { bad++; Console.WriteLine($"BAD  {label}: {target.FullName}.{mname} not declared there{(argTypes != null ? " with those argument types" : "")}"); continue; }
            if (cands.Count > 1) { bad++; Console.WriteLine($"AMB  {label}: {target.Name}.{mname} has {cands.Count} overloads, give the argument types"); continue; }
            m = cands[0];
        }

        var problems = new List<string>();
        var targetParams = m.GetParameters();
        foreach (var p in pm.GetParameters())
        {
            var pt = p.ParameterType.IsByRef ? p.ParameterType.GetElementType()! : p.ParameterType;
            if (p.Name == "__instance")
            {
                if (m.IsStatic) problems.Add("__instance on a static target");
                else if (pt.FullName != "System.Object" && !pt.IsAssignableFrom(target)) problems.Add($"__instance is {pt.Name}, the target is on {target.Name}");
            }
            else if (p.Name == "__result")
            {
                var rt = (m as MethodInfo)?.ReturnType;
                if (rt == null || rt.FullName == "System.Void") problems.Add("__result on a void target");
                else if (pt.FullName != rt.FullName && pt.FullName != "System.Object") problems.Add($"__result is {pt.FullName}, the target returns {rt.FullName}");
            }
            else if (p.Name!.StartsWith("___")) problems.Add($"{p.Name}: field injection (trap 16), read __instance.{p.Name[3..]}");
            else if (special.Contains(p.Name)) { }
            else if (p.Name.StartsWith("__") && int.TryParse(p.Name[2..], out var idx))
            {
                if (idx >= targetParams.Length) problems.Add($"{p.Name}: the target has {targetParams.Length} parameters");
            }
            else
            {
                var tp = targetParams.FirstOrDefault(x => x.Name == p.Name);
                if (tp == null) problems.Add($"{p.Name}: no such parameter ({string.Join(", ", targetParams.Select(x => x.ParameterType.Name + " " + x.Name))})");
                else
                {
                    var tt = tp.ParameterType.IsByRef ? tp.ParameterType.GetElementType()! : tp.ParameterType;
                    if (tt.FullName != pt.FullName && pt.FullName != "System.Object" && !pt.IsAssignableFrom(tt)) problems.Add($"{p.Name} is {pt.FullName}, the target has {tt.FullName}");
                }
            }
        }

        if (problems.Count == 0) ok++;
        else { bad++; Console.WriteLine($"BAD  {label} -> {target.Name}.{m.Name}: {string.Join("; ", problems)}"); }
    }
}

Console.WriteLine($"ok {ok}, bad {bad}, skip {skip}");
if (ok + bad == 0)
    Console.WriteLine("No attribute-declared patches found: patches registered in code (harmony.Patch(...)) aren't checked by this tool.");
return bad == 0 ? 0 : 1;

static IEnumerable<string> BaseNames(Type t)
{
    for (var b = SafeBase(t); b != null; b = SafeBase(b)) yield return b.Name;
}

static Type SafeBase(Type t)
{
    try { return t.BaseType; }
    catch (FileNotFoundException) { return null; }
}
