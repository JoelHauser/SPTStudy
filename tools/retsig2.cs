#:package System.Reflection.MetadataLoadContext@10.0.0
using System.Reflection;
var dir=Spt.Root + @"\BepInEx\interop"; var paths=Directory.GetFiles(dir,"*.dll").Concat(Directory.GetFiles(Spt.Root + @"\BepInEx\core","*.dll")).Concat(Directory.GetFiles(Spt.Root + @"\dotnet","*.dll")).GroupBy(Path.GetFileName).Select(g=>g.First());
using var mlc=new MetadataLoadContext(new PathAssemblyResolver(paths),"System.Private.CoreLib");
var a=mlc.LoadFromAssemblyPath(Path.Combine(dir,"Assembly-CSharp.dll"));
Type[] ts; try{ts=a.GetTypes();}catch(ReflectionTypeLoadException e){ts=e.Types.Where(t=>t!=null).ToArray()!;}
int n=0;
foreach(var t in ts){ MethodInfo[] ms; try{ms=t.GetMethods(BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly);}catch{continue;}
 foreach(var m in ms){ try{ var ps=m.GetParameters(); string rt=m.ReturnType.Name;
   if(ps.Any(p=>{try{return p.ParameterType.Name==args[0];}catch{return false;}}) && (args.Length<2||rt==args[1]))
   { Console.WriteLine($"{t.FullName}::{m.Name}({string.Join(", ",ps.Select(p=>p.ParameterType.Name+" "+p.Name))}) -> {rt}"); if(++n>40) return; } }catch{} } }

static class Spt
{
    /// <summary>The SPT 5 install, from the SPT5_PATH environment variable.</summary>
    public static string Root => Environment.GetEnvironmentVariable("SPT5_PATH")
        ?? throw new Exception("Set SPT5_PATH to your SPT 5 install folder (launched once), e.g. C:\\SPT5");
}
