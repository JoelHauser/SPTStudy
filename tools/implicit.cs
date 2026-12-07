using System.Reflection.Metadata; using System.Reflection.Metadata.Ecma335; using System.Reflection.PortableExecutable;
// Lists methods in a compiled plugin that implicitly convert managed arrays to Il2Cpp arrays (a copy:
// writes by the game land in the copy), and string[] etc.
using var fs=File.OpenRead(args[0]); using var pe=new PEReader(fs); var md=pe.GetMetadataReader();
string ParentName(EntityHandle h){
  if(h.Kind==HandleKind.TypeReference) return md.GetString(md.GetTypeReference((TypeReferenceHandle)h).Name);
  if(h.Kind==HandleKind.TypeSpecification){ var ts=md.GetTypeSpecification((TypeSpecificationHandle)h); var br=md.GetBlobReader(ts.Signature);
    var code=br.ReadSignatureTypeCode(); if(code==SignatureTypeCode.GenericTypeInstance){ br.ReadSignatureTypeCode(); var th=br.ReadTypeHandle(); return ParentName(th);} }
  return "?"; }
foreach(var th in md.TypeDefinitions){ var t=md.GetTypeDefinition(th); var tn=md.GetString(t.Name);
 foreach(var mh in t.GetMethods()){ var m=md.GetMethodDefinition(mh); if(m.RelativeVirtualAddress==0) continue;
  var il=pe.GetMethodBody(m.RelativeVirtualAddress).GetILReader(); var hits=new List<string>();
  while(il.RemainingBytes>0){ int op=il.ReadByte(); if(op==0xFE){ op=0xFE00|il.ReadByte(); }
    int operand = op switch { 0x28 or 0x6F or 0x73 => 4, _ => -1 };
    if(operand==4){ var tok=il.ReadInt32(); var h=MetadataTokens.EntityHandle(tok);
      if(h.Kind==HandleKind.MemberReference){ var mr=md.GetMemberReference((MemberReferenceHandle)h); var name=md.GetString(mr.Name); var pn=ParentName(mr.Parent);
        if(name=="op_Implicit" && (pn.StartsWith("Il2CppReferenceArray")||pn.StartsWith("Il2CppStructArray")||pn.StartsWith("Il2CppStringArray"))) hits.Add(pn.Split('`')[0]); }
      continue; }
    // skip operands of other opcodes
    int size = op switch {
      0x20 or 0x22 or 0x2C or 0x2D or 0x2E or 0x2F or 0x30 or 0x31 or 0x32 or 0x33 or 0x34 or 0x35 or 0x36 or 0x37 or 0x38 or 0x39 or 0x3A or 0x3B or 0x3C or 0x3D or 0x3E or 0x3F or 0x40 or 0x41 or 0x42 or 0x43 or 0x44 or 0x45 => -2,
      _ => 0 };
    if(op>=0x2B && op<=0x37){ il.ReadSByte(); continue; }      // short branches
    if(op>=0x38 && op<=0x44){ il.ReadInt32(); continue; }      // long branches
    switch(op){
      case 0x0E: case 0x0F: case 0x10: case 0x11: case 0x12: case 0x13: case 0x1F: case 0xDE: il.ReadByte(); break;
      case 0x20: case 0x22: case 0xDD: il.ReadInt32(); break;
      case 0x21: case 0x23: il.ReadInt64(); break;
      case 0x45: { var n=il.ReadInt32(); for(int i=0;i<n;i++) il.ReadInt32(); break; }
      case 0x27: case 0x29: case 0x70: case 0x71: case 0x72: case 0x74: case 0x75: case 0x79: case 0x7B: case 0x7C: case 0x7D: case 0x7E: case 0x7F: case 0x80: case 0x81: case 0x8C: case 0x8D: case 0x8F: case 0xA3: case 0xA4: case 0xA5: case 0xC2: case 0xC6: case 0xD0: case 0xD1:
      case 0xFE06: case 0xFE07: case 0xFE15: case 0xFE16: case 0xFE1C: il.ReadInt32(); break;
      case 0xFE09: case 0xFE0A: case 0xFE0B: case 0xFE0C: case 0xFE0D: case 0xFE0E: il.ReadInt16(); break;
      case 0xFE12: il.ReadByte(); break;
    } }
  if(hits.Count>0) Console.WriteLine($"  {tn}.{md.GetString(m.Name)}: {string.Join(", ",hits)}"); } }
