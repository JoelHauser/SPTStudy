using System.Reflection.Metadata; using System.Reflection.PortableExecutable;
var set=new HashSet<string>();
foreach(var f in Directory.GetFiles(Spt.Root + @"\BepInEx\interop","*.dll")){ using var fs=File.OpenRead(f); using var pe=new PEReader(fs); if(!pe.HasMetadata) continue; var md=pe.GetMetadataReader();
 foreach(var h in md.TypeDefinitions){ var t=md.GetTypeDefinition(h); var n=md.GetString(t.Name); var ns=md.GetString(t.Namespace); var dt=t.GetDeclaringType();
  if(!dt.IsNil){ var d=md.GetTypeDefinition(dt); var dns=md.GetString(d.Namespace); set.Add((dns.Length>0?dns+".":"")+md.GetString(d.Name)+"+"+n); }
  else set.Add(ns.Length>0?ns+"."+n:n);} }
foreach(var line in File.ReadAllLines(args[0])) Console.WriteLine((set.Contains(line)?"ok      ":"MISSING ")+line);

static class Spt
{
    /// <summary>The SPT 5 install, from the SPT5_PATH environment variable.</summary>
    public static string Root => Environment.GetEnvironmentVariable("SPT5_PATH")
        ?? throw new Exception("Set SPT5_PATH to your SPT 5 install folder (launched once), e.g. C:\\SPT5");
}
