# Point a mod's pack.ps1 at SPT 5: interop check instead of BepInEx.dll, -SPT5.0 zip suffix, example paths.
import re, sys
p = sys.argv[1]
s = open(p, encoding="utf-8-sig").read()
o = s
s = s.replace(r"Join-Path $SPTPath 'BepInEx\core\BepInEx.dll'", r"Join-Path $SPTPath 'BepInEx\interop\Assembly-CSharp.dll'")
s = s.replace(r"is not an SPT install root: no BepInEx\core\BepInEx.dll.",
              r"is not an SPT 5 install root (no BepInEx\interop\Assembly-CSharp.dll; launch SPT 5 once first).")
s = s.replace(r"BepInEx\core\BepInEx.dll", r"BepInEx\interop\Assembly-CSharp.dll")
s = re.sub(r'(-\$\w+)(\.zip")', r"\1-SPT5.0\2", s)
s = s.replace(r"C:\SPT41", r"C:\SPT5")
if s != o:
    open(p, "w", encoding="utf-8").write(s)
print("changed" if s != o else "UNCHANGED", p)
for l in s.splitlines():
    if ".zip" in l or "interop" in l:
        print("   ", l.strip())
