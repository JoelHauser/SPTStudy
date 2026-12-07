# Adds the IL2CPP (IntPtr) constructor to every class deriving from a Unity component type, if it lacks one.
import re,sys,os
BASES=r"(MonoBehaviour|UIBehaviour|Graphic|MaskableGraphic|Selectable|Image|RawImage|Text|BaseMeshEffect|LayoutGroup|ScrollRect)"
rx=re.compile(r"^(?P<ind>[ \t]*)(?P<mods>(?:public |internal |private |protected |sealed |abstract |partial |static )*)class (?P<name>\w+)\s*:\s*(?P<bases>[^\{\n]*)\n(?P=ind)\{\n",re.M)
for root in sys.argv[1:]:
  for dp,dn,fn in os.walk(root):
    if re.search(r"[\/](obj|bin|\.git)([\/]|$)",dp): continue
    for f in fn:
      if not f.endswith(".cs"): continue
      p=os.path.join(dp,f); s=open(p,encoding="utf-8-sig").read(); out=s; changed=[]
      for m in reversed(list(rx.finditer(s))):
        first=m.group("bases").split(",")[0].strip().split(".")[-1]
        if not re.fullmatch(BASES,first): continue
        name=m.group("name"); ind=m.group("ind")
        body=s[m.end():]
        if re.search(r"\b"+name+r"\s*\(\s*(System\.)?IntPtr\b",body[:4000]) or re.search(r"\b"+name+r"\s*\(\s*nint\b",body[:4000]): continue
        ctor=f"{ind}    public {name}(System.IntPtr pointer) : base(pointer) {{ }}\n\n"
        out=out[:m.end()]+ctor+out[m.end():]; changed.append(name)
      if changed:
        open(p,"w",encoding="utf-8").write(out); print(p, changed)
