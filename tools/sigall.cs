#:package System.Reflection.MetadataLoadContext@10.0.0
using System.Reflection;
var dir=Spt.Root + @"\BepInEx\interop"; var paths=Directory.GetFiles(dir,"*.dll").Concat(Directory.GetFiles(Spt.Root + @"\BepInEx\core","*.dll")).Concat(Directory.GetFiles(Spt.Root + @"\dotnet","*.dll")).GroupBy(Path.GetFileName).Select(g=>g.First());
using var mlc=new MetadataLoadContext(new PathAssemblyResolver(paths),"System.Private.CoreLib");
foreach(var f in Directory.GetFiles(dir,"*.dll")){ Assembly a; try{a=mlc.LoadFromAssemblyPath(f);}catch{continue;}
 Type[] ts; try{ts=a.GetTypes();}catch(ReflectionTypeLoadException e){ts=e.Types.Where(t=>t!=null).ToArray()!;}catch{continue;}
 foreach(var t in ts.Where(t=>t.Name==args[0])) foreach(var m in t.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly).Where(m=>m.Name==args[1]))
  Console.WriteLine($"{Path.GetFileName(f)} {t.FullName}.{m.Name}({string.Join(", ",m.GetParameters().Select(p=>p.ParameterType.Name+" "+p.Name))})"); }

static class Spt
{
    /// <summary>The SPT 5 install, from the SPT5_PATH environment variable.</summary>
    public static string Root => Environment.GetEnvironmentVariable("SPT5_PATH")
        ?? throw new Exception("Set SPT5_PATH to your SPT 5 install folder (launched once), e.g. C:\\SPT5");
}
