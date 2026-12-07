import os,re,sys,json
# usage: python targets.py <out.json> Name=path\to\mod\src [Name2=...]
import sys
out_path = sys.argv[1]
R = dict(a.split('=', 1) for a in sys.argv[2:])
pat=[re.compile(p) for p in [
 r'AccessTools\.(?:Method|DeclaredMethod|PropertyGetter|PropertySetter|PropertyGetter|Constructor|FirstMethod|Property)\(\s*typeof\(([\w\.<>`,]+)\)\s*,\s*(?:"(\w+)"|nameof\([\w\.]*?(\w+)\))',
 r'typeof\(([\w\.<>`,]+)\)\.(?:GetMethod|GetProperty|GetConstructor)\(\s*(?:"(\w+)"|nameof\([\w\.]*?(\w+)\))',
 r'\[HarmonyPatch\(\s*typeof\(([\w\.<>`,]+)\)\s*,\s*(?:"(\w+)"|nameof\([\w\.]*?(\w+)\))',
]]
skipdirs=re.compile(r'[\/](obj|bin|\.git|node_modules|backport|4\.0|_old|Archive)[\/]',re.I)
res={}
for k,d in R.items():
  root=d; T=set(); styles=set(); files=0
  for dp,dn,fn in os.walk(root):
    if skipdirs.search(dp+"/"): continue
    for f in fn:
      if not f.endswith(".cs"): continue
      s=open(os.path.join(dp,f),encoding="utf-8",errors="ignore").read(); files+=1
      for st,rx in [("ModulePatch",r':\s*ModulePatch'),("HarmonyAttr",r'\[HarmonyPatch'),("harmony.Patch",r'\.Patch\(\s*\w'),("PatchAll",r'PatchAll\('),("Prefix",r'\[(PatchPrefix|HarmonyPrefix)\]'),("Postfix",r'\[(PatchPostfix|HarmonyPostfix)\]'),("Transpiler",r'Transpiler'),("Cecil",r'Mono\.Cecil'),("BaseUnityPlugin",r'BaseUnityPlugin'),("MonoBehaviour",r':\s*MonoBehaviour')]:
        if re.search(rx,s): styles.add(st)
      for p in pat:
        for m in p.finditer(s): T.add(m.group(1)+"::"+(m.group(2) or m.group(3)))
  res[k]={"styles":sorted(styles),"targets":sorted(T),"files":files}
json.dump(res,open(out_path,"w"),indent=1)
for k,v in sorted(res.items()): print(f"{k:16} files={v['files']:3} targets={len(v['targets']):3} {','.join(v['styles'])}")
