# IL2CPP: Resources.UnloadUnusedAssets (every scene change) cannot see references held by managed
# mod code, so a texture/sprite/clip/material a mod creates and only caches in its own fields can be
# destroyed under it. This wraps each creation in .KeepLoaded() (SPTushonka: sets
# HideFlags.DontUnloadUnusedAsset). Temporary assets the mod destroys itself are listed in --skip.
#   python keeploaded.py <srcdir> [--skip File.cs:line ...]
import os, re, sys

args = sys.argv[1:]
srcdir = args[0]
skip = set()
if "--skip" in args:
    skip = set(args[args.index("--skip") + 1:])

PATTERN = re.compile(r"(Sprite\.Create\(|AudioClip\.Create\(|new Texture2D\(|new Material\(|new RenderTexture\()")


def end_of(s, i, open_ch, close_ch):
    depth = 0
    while i < len(s):
        c = s[i]
        if c == '"':
            i = s.index('"', i + 1)
        elif c == open_ch:
            depth += 1
        elif c == close_ch:
            depth -= 1
            if depth == 0:
                return i
        i += 1
    raise ValueError("unbalanced")


for dp, dn, fn in os.walk(srcdir):
    if re.search(r"[\\/](obj|bin|\.git)([\\/]|$)", dp):
        continue
    for f in fn:
        if not f.endswith(".cs"):
            continue
        p = os.path.join(dp, f)
        s = open(p, encoding="utf-8-sig").read()
        out, pos, count = [], 0, 0
        for m in PATTERN.finditer(s):
            if m.start() < pos:
                continue
            line = s.count("\n", 0, m.start()) + 1
            if f"{f}:{line}" in skip:
                continue
            close = end_of(s, m.end() - 1, "(", ")")
            j = close + 1
            k = j
            while k < len(s) and s[k] in " \t\r\n":
                k += 1
            if k < len(s) and s[k] == "{":
                j = end_of(s, k, "{", "}") + 1
            if s[j:j + 14] == ".KeepLoaded()":
                continue
            out.append(s[pos:m.start()])
            out.append("(" + s[m.start():j] + ").KeepLoaded()")
            pos = j
            count += 1
        if count:
            out.append(s[pos:])
            t = "".join(out)
            if "using SPTushonka.Reflection.Il2Cpp;" not in t:
                t = "using SPTushonka.Reflection.Il2Cpp;\n" + t
            open(p, "w", encoding="utf-8").write(t)
            print(f"{p}: {count} kept loaded")
