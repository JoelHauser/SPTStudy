# IL2CPP: the interop constructors of Unity value types (Color32, Color, Vector2/3/4) call into the
# native runtime through il2cpp_runtime_invoke. That is slow in loops and fatal on a thread that is not
# attached to IL2CPP. Their fields are plain public fields, so an object initializer builds the same
# value with no native call:
#   new Color32(r, g, b, a)  ->  new Color32 { r = r, g = g, b = b, a = a }
# Unity's defaults are kept (Color(r,g,b) -> a = 1f, Vector3(x,y) -> z = 0f).
#   python structctors.py <srcdir>
import os, re, sys

FIELDS = {
    "Color32": {4: ["r", "g", "b", "a"]},
    "Color": {3: ["r", "g", "b", ("a", "1f")], 4: ["r", "g", "b", "a"]},
    "Vector2": {2: ["x", "y"]},
    "Vector3": {2: ["x", "y", ("z", "0f")], 3: ["x", "y", "z"]},
    "Vector4": {2: ["x", "y", ("z", "0f"), ("w", "0f")], 3: ["x", "y", "z", ("w", "0f")], 4: ["x", "y", "z", "w"]},
}
START = re.compile(r"new\s+((?:UnityEngine\.)?)(Color32|Color|Vector2|Vector3|Vector4)\s*\(")


def split_args(s, i):
    """Arguments of the call whose '(' is at s[i-1]; returns (args, index after ')')."""
    depth, args, cur = 0, [], []
    while i < len(s):
        c = s[i]
        if c == '"':
            j = s.index('"', i + 1)
            cur.append(s[i:j + 1]); i = j + 1; continue
        if c == "'":
            j = s.index("'", i + 1)
            cur.append(s[i:j + 1]); i = j + 1; continue
        if c in "([{":
            depth += 1
        elif c in ")]}":
            if depth == 0:
                args.append("".join(cur).strip())
                return [a for a in args if a != ""] if args != [""] else [], i + 1
            depth -= 1
        elif c == "," and depth == 0:
            args.append("".join(cur).strip()); cur = []; i += 1; continue
        cur.append(c); i += 1
    raise ValueError("unbalanced")


for dp, dn, fn in os.walk(sys.argv[1]):
    if re.search(r"[\\/](obj|bin|\.git)([\\/]|$)", dp):
        continue
    for f in fn:
        if not f.endswith(".cs"):
            continue
        p = os.path.join(dp, f)
        s = open(p, encoding="utf-8-sig").read()
        out, pos, n = [], 0, 0
        for m in START.finditer(s):
            if m.start() < pos:
                continue
            # skip comments on the same line
            line_start = s.rfind("\n", 0, m.start()) + 1
            if "//" in s[line_start:m.start()]:
                continue
            args, end = split_args(s, m.end())
            names = FIELDS[m.group(2)].get(len(args))
            if not names:
                continue
            parts = []
            for k, name in enumerate(names):
                if isinstance(name, tuple):
                    parts.append(f"{name[0]} = {name[1]}")
                else:
                    parts.append(f"{name} = {args[k]}")
            out.append(s[pos:m.start()])
            out.append(f"new {m.group(1)}{m.group(2)} {{ {', '.join(parts)} }}")
            pos = end
            n += 1
        if n:
            out.append(s[pos:])
            open(p, "w", encoding="utf-8").write("".join(out))
            print(f"{p}: {n} constructors")
