using System.Reflection.Metadata; using System.Reflection.PortableExecutable;
// Reference types only (classes and interfaces): enums and structs are boxed by 'is'/'as' and must not get TryCast.
var set=new SortedSet<string>(); var drop=new HashSet<string>();
foreach(var f in Directory.GetFiles(args[0],"*.dll")){ if(Path.GetFileName(f).StartsWith("Il2Cppmscorlib")||Path.GetFileName(f).StartsWith("Il2CppSystem")) continue;
 using var fs=File.OpenRead(f); using var pe=new PEReader(fs); if(!pe.HasMetadata) continue; var md=pe.GetMetadataReader();
 foreach(var h in md.TypeDefinitions){ var t=md.GetTypeDefinition(h); var n=md.GetString(t.Name); n=n.Split('`')[0]; if(n.Length<2||n.Contains('<')) continue;
  string bt=""; if(!t.BaseType.IsNil){ if(t.BaseType.Kind==HandleKind.TypeReference) bt=md.GetString(md.GetTypeReference((TypeReferenceHandle)t.BaseType).Name); else if(t.BaseType.Kind==HandleKind.TypeDefinition) bt=md.GetString(md.GetTypeDefinition((TypeDefinitionHandle)t.BaseType).Name);}
  if(bt=="Enum"||bt=="ValueType") drop.Add(n); else set.Add(n);} }
set.ExceptWith(drop);
File.WriteAllLines(args[1], set); Console.WriteLine($"{set.Count} reference types ({drop.Count} enum/struct names excluded)");
