#:package System.Reflection.MetadataLoadContext@10.0.0
using System.Reflection;
var dir=Spt.Root + @"\BepInEx\interop"; var paths=Directory.GetFiles(dir,"*.dll").Concat(Directory.GetFiles(Spt.Root + @"\BepInEx\core","*.dll")).Concat(Directory.GetFiles(Spt.Root + @"\dotnet","*.dll")).GroupBy(Path.GetFileName).Select(g=>g.First());
using var mlc=new MetadataLoadContext(new PathAssemblyResolver(paths),"System.Private.CoreLib");
var a=mlc.LoadFromAssemblyPath(Path.Combine(dir,"Assembly-CSharp.dll"));
Type[] ts; try{ts=a.GetTypes();}catch(ReflectionTypeLoadException e){ts=e.Types.Where(t=>t!=null).ToArray()!;}
foreach(var t in ts.Where(t=>t.Name==args[0]||t.FullName==args[0]))
 foreach(var m in t.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly).Where(m=>m.Name==args[1]))
  foreach(var ca in m.GetCustomAttributesData())
   Console.WriteLine(ca.AttributeType.Name+"("+string.Join(", ",ca.ConstructorArguments.Select(x=>x.Value is System.Collections.IEnumerable e && x.Value is not string ? "["+string.Join(", ",e.Cast<object>())+"]" : x.Value))+")");

static class Spt
{
    /// <summary>The SPT 5 install, from the SPT5_PATH environment variable.</summary>
    public static string Root => Environment.GetEnvironmentVariable("SPT5_PATH")
        ?? throw new Exception("Set SPT5_PATH to your SPT 5 install folder (launched once), e.g. C:\\SPT5");
}
