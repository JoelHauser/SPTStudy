# GetComponents*(bool, List<T>) / GetComponents*(List<T>) buffer overloads -> AddRange(GetComponents*<T>(...)).
import re,sys,os
for root in sys.argv[1:]:
  for dp,dn,fn in os.walk(root):
    if re.search(r"[\/](obj|bin|\.git)([\/]|$)",dp): continue
    for f in fn:
      if not f.endswith(".cs"): continue
      p=os.path.join(dp,f); s=open(p,encoding="utf-8-sig").read()
      decl=dict((m.group(2),m.group(1)) for m in re.finditer(r"List<([\w\.]+)>\s+(\w+)\s*=",s))
      def r(m):
        target,meth,args,buf=m.group(1),m.group(2),m.group(3),m.group(4)
        t=decl.get(buf)
        if not t: return m.group(0)
        return f"{buf}.AddRange({target}.{meth}<{t}>({args}));"
      u=re.sub(r"([\w\.\?\(\)]+)\.(GetComponentsInChildren|GetComponentsInParent|GetComponents)\((?:(true|false|\w+),\s*)?(\w+)\);",
               lambda m: r(type('M',(),{'group':lambda self,i: [m.group(0),m.group(1),m.group(2),m.group(3) or '',m.group(4)][i]})()), s)
      if u!=s: open(p,"w",encoding="utf-8").write(u); print("fixed",p)
