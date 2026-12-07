using System.Reflection.Metadata; using System.Reflection.PortableExecutable;
using var fs=File.OpenRead(args[0]); using var pe=new PEReader(fs); var md=pe.GetMetadataReader();
foreach(var h in md.TypeDefinitions){var t=md.GetTypeDefinition(h); if(md.GetString(t.Name)!=args[1]) continue;
 foreach(var fh in t.GetFields()){var f=md.GetFieldDefinition(fh); var c=f.GetDefaultValue(); if(c.IsNil) continue; var b=md.GetBlobReader(md.GetConstant(c).Value); Console.Write($"{md.GetString(f.Name)}={b.ReadInt32()}  ");} Console.WriteLine();}
