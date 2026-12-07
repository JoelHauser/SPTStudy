using System.Reflection.Metadata; using System.Reflection.PortableExecutable; using System.Text.Json;
// args: interopDir targets.json
var idx = new Dictionary<string, List<(string asm,string full,Dictionary<string,List<string>> methods)>>();
foreach (var f in Directory.GetFiles(args[0], "*.dll")) {
  using var fs=File.OpenRead(f); using var pe=new PEReader(fs); if(!pe.HasMetadata) continue; var md=pe.GetMetadataReader();
  foreach (var h in md.TypeDefinitions){ var t=md.GetTypeDefinition(h);
    var name=md.GetString(t.Name); var ns=md.GetString(t.Namespace);
    var full = ns.Length>0? ns+"."+name : name;
    var dt=t.GetDeclaringType(); if(!dt.IsNil){ var d=md.GetTypeDefinition(dt); var dn=md.GetString(d.Namespace); full=(dn.Length>0?dn+".":"")+md.GetString(d.Name)+"."+name; }
    var ms=new Dictionary<string,List<string>>();
    foreach(var mh in t.GetMethods()){ var m=md.GetMethodDefinition(mh); var mn=md.GetString(m.Name);
      var tags=new List<string>();
      foreach(var ah in m.GetCustomAttributes()){ var a=md.GetCustomAttribute(ah); string an="";
        if(a.Constructor.Kind==HandleKind.MemberReference){var mr=md.GetMemberReference((MemberReferenceHandle)a.Constructor); if(mr.Parent.Kind==HandleKind.TypeReference) an=md.GetString(md.GetTypeReference((TypeReferenceHandle)mr.Parent).Name);}
        if(an=="InlinedIntoAttribute") tags.Add("INLINED");
        if(an=="CallerCountAttribute"){ var b=md.GetBlobReader(a.Value); b.ReadUInt16(); tags.Add("callers="+b.ReadInt32()); } }
      if(!ms.ContainsKey(mn)) ms[mn]=new(); ms[mn].Add(string.Join(" ",tags)); }
    foreach(var key in new[]{name, full}){ if(!idx.ContainsKey(key)) idx[key]=new(); idx[key].Add((Path.GetFileName(f),full,ms)); } } }
var doc=JsonDocument.Parse(File.ReadAllText(args[1]));
foreach(var mod in doc.RootElement.EnumerateObject()){
  Console.WriteLine($"## {mod.Name}");
  foreach(var tgt in mod.Value.GetProperty("targets").EnumerateArray()){
    var s=tgt.GetString()!; var p=s.Split("::"); var tn=p[0].Replace("EFT.","EFT.").Split('<')[0]; var mn=p[1];
    var mn0=mn; var simple = tn.Contains('.') ? tn : tn;
    List<(string,string,Dictionary<string,List<string>>)>? hits=null;
    if(!idx.TryGetValue(tn,out hits)) idx.TryGetValue(tn.Split('.').Last(), out hits);
    string verdict;
    if(hits==null) verdict="TYPE MISSING";
    else { var withM=hits.Where(h=>h.Item3.ContainsKey(mn)).ToList(); if(withM.Count==0){ var alt=hits.Where(h=>h.Item3.ContainsKey("get_"+mn)).ToList(); if(alt.Count>0){ mn="get_"+mn; withM=alt; } }
      if(withM.Count==0) verdict=$"type ok ({hits[0].Item1}), METHOD MISSING";
      else { var tags=string.Join(" | ", withM[0].Item3[mn]); verdict = (tags.Contains("INLINED")?"INLINED ":"ok ")+$"[{tags}]"; } }
    if(tn.StartsWith("UnityEngine")||tn.StartsWith("TMPro")||tn.StartsWith("System")) verdict+=" (engine)";
    Console.WriteLine($"  {s,-70} {verdict}"); } }
