# Routes field reflection through Il2CppFields (templates\Il2CppFields.cs), which falls back to the
# interop property of the same name. Run on a mod source folder:  python fieldshim.py <srcdir> <namespace>
import os, re, sys

srcdir, ns = sys.argv[1], sys.argv[2]
here = os.path.dirname(os.path.abspath(__file__))
used = False
for dp, dn, fn in os.walk(srcdir):
    if re.search(r"[\\/](obj|bin|\.git)([\\/]|$)", dp):
        continue
    for f in fn:
        if not f.endswith(".cs") or f == "Il2CppFields.cs":
            continue
        p = os.path.join(dp, f)
        s = open(p, encoding="utf-8-sig").read()
        o = s
        s = re.sub(r"\bAccessTools\.Field\(", "Il2CppFields.Field(", s)
        s = re.sub(r"\bAccessTools\.DeclaredField\(", "Il2CppFields.DeclaredField(", s)
        # expr.GetField("name", flags) / expr.GetField(name, flags) -> Il2CppFields.GetField(expr, ...)
        s = re.sub(r"([\w\.\(\)]+?)\.GetField\(([^,()]+),\s*([^()]+?)\)",
                   lambda m: m.group(0) if m.group(1).endswith("Il2CppFields")
                   else f"Il2CppFields.GetField({m.group(1)}, {m.group(2)}, {m.group(3)})", s)
        if s != o:
            used = True
            open(p, "w", encoding="utf-8").write(s)
            print("shimmed", p, s.count("Il2CppFields.") - o.count("Il2CppFields."))
        left = re.findall(r"FieldRefAccess|Traverse\.", s)
        if left:
            print("  !! still needs a hand fix (FieldRefAccess/Traverse):", p, len(left))
if used:
    dst = os.path.join(srcdir, "Il2CppFields.cs")
    if not os.path.exists(dst):
        t = open(os.path.join(here, "..", "templates", "Il2CppFields.cs"), encoding="utf-8").read()
        open(dst, "w", encoding="utf-8").write(t.replace("@NAMESPACE@", ns))
        print("wrote", dst)
