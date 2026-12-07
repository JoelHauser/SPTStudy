using System.Reflection.Metadata; using System.Reflection.PortableExecutable;
var path = args[0]; var mode = args[1];
using var fs = File.OpenRead(path); using var pe = new PEReader(fs); var md = pe.GetMetadataReader();
string N(TypeDefinition t){var ns=md.GetString(t.Namespace);var n=md.GetString(t.Name);return ns.Length>0?ns+"."+n:n;}
var types = md.TypeDefinitions.Select(h=>md.GetTypeDefinition(h)).ToList();
if (mode=="stats"){
  Console.WriteLine($"types={types.Count}");
  var names=types.Select(N).ToList();
  Console.WriteLine("GClass*: "+names.Count(n=>n.Contains("GClass")));
  Console.WriteLine("Class/Interface/Struct obf (obf): "+names.Count(n=>System.Text.RegularExpressions.Regex.IsMatch(n,@"(Class|GInterface|GStruct|GClass)\d{3,}")));
  Console.WriteLine("weird random (len>25, no dot, mixed): "+names.Count(n=>!n.Contains('.')&&n.Length>25));
  foreach(var n in names.Where(n=>n.StartsWith("EFT.")).Take(15)) Console.WriteLine("  "+n);
  foreach(var n in names.Where(n=>!n.Contains('.')).Skip(2000).Take(15)) Console.WriteLine("  ~"+n);
} else {
  foreach(var t in types.Where(t=>N(t)==mode)){
    Console.WriteLine("TYPE "+N(t));
    foreach(var f in t.GetFields().Take(25)) Console.WriteLine("  F "+md.GetString(md.GetFieldDefinition(f).Name));
    foreach(var m in t.GetMethods().Select(h=>md.GetMethodDefinition(h)).Take(40)){
      var body = m.RelativeVirtualAddress!=0 ? pe.GetMethodBody(m.RelativeVirtualAddress).GetILBytes()!.Length : 0;
      var attrs = string.Join(",", m.GetCustomAttributes().Select(a=>{var c=md.GetCustomAttribute(a);if(c.Constructor.Kind==HandleKind.MemberReference){var mr=md.GetMemberReference((MemberReferenceHandle)c.Constructor);if(mr.Parent.Kind==HandleKind.TypeReference)return md.GetString(md.GetTypeReference((TypeReferenceHandle)mr.Parent).Name);}return "?";}));
      Console.WriteLine($"  M {md.GetString(m.Name)} il={body} [{attrs}]");
    }
  }
}
