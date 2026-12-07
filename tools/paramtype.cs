#:package System.Reflection.MetadataLoadContext@10.0.0
using System.Reflection;
// Methods in all interop assemblies with a parameter whose type name (incl. generic args) contains args[0]
var dir=Spt.Root + @"\BepInEx\interop"; var paths=Directory.GetFiles(dir,"*.dll").Concat(Directory.GetFiles(Spt.Root + @"\BepInEx\core","*.dll")).Concat(Directory.GetFiles(Spt.Root + @"\dotnet","*.dll")).GroupBy(Path.GetFileName).Select(g=>g.First());
using var mlc=new MetadataLoadContext(new PathAssemblyResolver(paths),"System.Private.CoreLib");
string N(Type t){ try{ return t.IsGenericType? t.Name.Split('`')[0]+"<"+string.Join(",",t.GetGenericArguments().Select(N))+">" : t.Name; }catch{return "?";} }
foreach(var f in new[]{"Assembly-CSharp.dll"}.Select(x=>Path.Combine(dir,x))){ var a=mlc.LoadFromAssemblyPath(f);
 Type[] ts; try{ts=a.GetTypes();}catch(ReflectionTypeLoadException e){ts=e.Types.Where(t=>t!=null).ToArray()!;}
 foreach(var t in ts){ MethodInfo[] ms; try{ms=t.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly);}catch{continue;}
  foreach(var m in ms){ try{ var ps=m.GetParameters(); if(ps.Any(p=>N(p.ParameterType).Contains(args[0])) || (args.Length>1 && N(m.ReturnType).Contains(args[0])))
    Console.WriteLine($"{t.FullName}::{m.Name}({string.Join(", ",ps.Select(p=>N(p.ParameterType)+" "+p.Name))}) -> {N(m.ReturnType)}"); }catch{} } } }

static class Spt
{
    /// <summary>The SPT 5 install, from the SPT5_PATH environment variable.</summary>
    public static string Root => Environment.GetEnvironmentVariable("SPT5_PATH")
        ?? throw new Exception("Set SPT5_PATH to your SPT 5 install folder (launched once), e.g. C:\\SPT5");
}
