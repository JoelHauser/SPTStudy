using System.Reflection.Metadata; using System.Reflection.PortableExecutable;
using var fs=File.OpenRead(args[0]); using var pe=new PEReader(fs); var md=pe.GetMetadataReader();
var want=args[1].Split(','); var rx=new System.Text.RegularExpressions.Regex(args.Length>2?args[2]:".");
foreach(var h in md.TypeDefinitions){var t=md.GetTypeDefinition(h); var n=md.GetString(t.Name); var dt=t.GetDeclaringType(); var full=dt.IsNil?n:md.GetString(md.GetTypeDefinition(dt).Name)+"."+n;
 if(!want.Contains(n)&&!want.Contains(full)) continue;
 var ms=t.GetMethods().Select(mh=>md.GetString(md.GetMethodDefinition(mh).Name)).Where(x=>rx.IsMatch(x)&&!x.StartsWith("NativeMethodInfoPtr")).Distinct();
 Console.WriteLine($"{full}: {string.Join(", ",ms)}"); }
