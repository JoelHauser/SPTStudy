#:package System.Reflection.MetadataLoadContext@10.0.0
using System.Reflection;
// args: TypeName[,Type2] [methodRegex]   (searches interop Assembly-CSharp; also UnityEngine.* etc.)
var dir=Spt.Root + @"\BepInEx\interop"; var paths=Directory.GetFiles(dir,"*.dll").Concat(Directory.GetFiles(Spt.Root + @"\BepInEx\core","*.dll")).Concat(Directory.GetFiles(Spt.Root + @"\dotnet","*.dll")).GroupBy(Path.GetFileName).Select(g=>g.First());
using var mlc=new MetadataLoadContext(new PathAssemblyResolver(paths),"System.Private.CoreLib");
var rx=new System.Text.RegularExpressions.Regex(args.Length>1?args[1]:".");
var want=args[0].Split(',');
string N(Type t){ try{ if(t.IsGenericType) return t.Name.Split('`')[0]+"<"+string.Join(",",t.GetGenericArguments().Select(N))+">"; return (t.DeclaringType!=null&&!t.IsGenericParameter?N(t.DeclaringType)+".":"")+t.Name; }catch{return t.Name;} }
foreach(var asmName in new[]{"Assembly-CSharp","UnityEngine.CoreModule","UnityEngine.UI","Il2Cppmscorlib","Unity.TextMeshPro","Comfort","Comfort.Unity","UnityEngine.UIModule","UnityEngine.IMGUIModule","CommonExtensions"}){
  Assembly a; try{ a=mlc.LoadFromAssemblyPath(Path.Combine(dir,asmName+".dll")); }catch{continue;}
  Type[] ts; try{ ts=a.GetTypes(); }catch(ReflectionTypeLoadException e){ ts=e.Types.Where(t=>t!=null).ToArray()!; }
  foreach(var t in ts){ string full; try{ full=t.FullName??t.Name; }catch{continue;}
    if(!want.Any(w=>full==w||t.Name==w||full.EndsWith("."+w)||full.EndsWith("+"+w))) continue;
    Console.WriteLine($"== {full} : {(t.BaseType!=null?N(t.BaseType):"")}  [{asmName}]");
    foreach(var m in t.GetMembers(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly)){
      if(!rx.IsMatch(m.Name)||m.Name.StartsWith("NativeMethodInfoPtr")||m.Name.StartsWith("NativeFieldInfoPtr")) continue;
      try{
        if(m is MethodInfo mi) Console.WriteLine($"   M {(mi.IsStatic?"static ":"")}{N(mi.ReturnType)} {mi.Name}({string.Join(", ",mi.GetParameters().Select(p=>N(p.ParameterType)+" "+p.Name))})");
        else if(m is PropertyInfo pi) Console.WriteLine($"   P {N(pi.PropertyType)} {pi.Name}");
        else if(m is ConstructorInfo ci) Console.WriteLine($"   C ({string.Join(", ",ci.GetParameters().Select(p=>N(p.ParameterType)))})");
      }catch(Exception e){ Console.WriteLine("   ? "+m.Name+" "+e.GetType().Name); } } } }

static class Spt
{
    /// <summary>The SPT 5 install, from the SPT5_PATH environment variable.</summary>
    public static string Root => Environment.GetEnvironmentVariable("SPT5_PATH")
        ?? throw new Exception("Set SPT5_PATH to your SPT 5 install folder (launched once), e.g. C:\\SPT5");
}
