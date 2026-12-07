using System.Reflection.Metadata; using System.Reflection.PortableExecutable;
using var fs=File.OpenRead(args[0]); using var pe=new PEReader(fs); var md=pe.GetMetadataReader(); var rx=new System.Text.RegularExpressions.Regex(args[1]); int c=0;
foreach(var h in md.TypeDefinitions){var t=md.GetTypeDefinition(h); var n=md.GetString(t.Name); var ns=md.GetString(t.Namespace);
 foreach(var mh in t.GetMethods()){var mn=md.GetString(md.GetMethodDefinition(mh).Name); if(rx.IsMatch(n+"::"+mn) && c++<int.Parse(args[2])) Console.WriteLine($"{ns}.{n}::{mn}");}}
