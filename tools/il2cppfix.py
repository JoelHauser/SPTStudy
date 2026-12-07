# Source rewrites for IL2CPP that are safe to do mechanically. Run on a mod's source folder:
#   python il2cppfix.py <srcdir> <namespace>
# 1. new GameObject(n, typeof(RectTransform)) -> Il2CppCompat.NewRect(n)   (other typeof lists -> NewObject)
# 2. `expr as T` / `expr is T name` / `(T)expr` for game & Unity types (names from interop-types.txt,
#    minus System-ish names) -> TryCast<T>() / Cast<T>()
# 3. Vector3[]/Vector2[] corner buffers -> Il2CppStructArray
# Writes Il2CppCompat.cs into <srcdir> if any file needs it. Prints what it changed.
import os, re, sys

srcdir, ns = sys.argv[1], sys.argv[2]
here = os.path.dirname(os.path.abspath(__file__))
interop = set(open(os.path.join(here, "interop-types.txt"), encoding="utf-8").read().split())
SKIP = {"Object", "String", "Type", "Array", "Delegate", "Action", "Func", "Exception", "List", "Dictionary",
        "IEnumerable", "IList", "ICollection", "Task", "Enum", "Attribute", "EventArgs", "Version", "Nullable",
        "Int32", "Single", "Boolean", "Random", "Math", "Tuple", "KeyValuePair", "Stream", "IDisposable",
        "IComparable", "IEquatable", "StringBuilder", "Encoding", "Uri", "Regex", "Guid", "TimeSpan", "DateTime",
        "Thread", "Monitor", "Interlocked", "Lazy", "WeakReference", "Assembly", "MethodInfo", "FieldInfo",
        "PropertyInfo", "MemberInfo", "ConstructorInfo", "ParameterInfo", "Harmony", "HarmonyMethod",
        "ManualLogSource", "ConfigEntry", "ConfigFile", "ConfigDefinition", "ConfigDescription", "JsonElement",
        "JsonDocument", "JsonNode", "JsonObject", "JsonArray", "IConvertible", "IFormattable", "Process", "File",
        "Directory", "Path", "Color", "Vector2", "Vector3", "Vector4", "Quaternion", "Rect", "Bounds", "Color32",
        "Matrix4x4", "LayerMask", "RaycastHit", "Ray"}
ok = {t for t in interop if t not in SKIP and t[0].isupper()}
TYPE = r"([A-Z]\w*(?:\.[A-Z]\w*)*)"
OPERAND = r"((?:[\w\]\)]|\?\.)(?:[\w\.\[\]]|\?\.|\([^()]*\))*)"

def known(t):
    return t.split(".")[-1] in ok

def code_subn(pattern, func, text, flags=0):
    """re.subn on code only: comment lines and trailing // comments are left alone."""
    out, total = [], 0
    for line in text.split("\n"):
        stripped = line.lstrip()
        if stripped.startswith("//") or stripped.startswith("*") or stripped.startswith("/*"):
            out.append(line)
            continue
        cut, quotes = len(line), 0
        for i in range(len(line) - 1):
            if line[i] == '"' and (i == 0 or line[i - 1] != "\\"):
                quotes += 1
            if line[i] == "/" and line[i + 1] == "/" and quotes % 2 == 0:
                cut = i
                break
        code, comment = line[:cut], line[cut:]
        code, n = re.subn(pattern, func, code, flags=flags)
        total += n
        out.append(code + comment)
    return "\n".join(out), total

compat_needed = False
COMPAT ='''using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace %s
{
    /// <summary>IL2CPP stand-ins for Unity conveniences that take managed System.Type values.</summary>
    internal static class Il2CppCompat
    {
        /// <summary>new GameObject(name, typeof(RectTransform)).</summary>
        public static GameObject NewRect(string name)
        {
            var go = new GameObject(name);
            go.AddComponent<RectTransform>();
            return go;
        }

        /// <summary>new GameObject(name, typeof(A), typeof(B), ...): the component list as Il2CppSystem.Type.</summary>
        public static GameObject NewObject(string name, params Il2CppSystem.Type[] components)
        {
            return new GameObject(name, new Il2CppReferenceArray<Il2CppSystem.Type>(components));
        }
    }
}
'''

for dp, dn, fn in os.walk(srcdir):
    if re.search(r"[\\/](obj|bin|\.git)([\\/]|$)", dp):
        continue
    for f in fn:
        if not f.endswith(".cs") or f == "Il2CppCompat.cs":
            continue
        p = os.path.join(dp, f)
        s = open(p, encoding="utf-8-sig").read()
        o = s
        notes = []

        # 1. GameObject with component types
        def go_rect(m):
            global compat_needed
            compat_needed = True
            return "Il2CppCompat.NewRect(" + m.group(1) + ")"
        s, n = re.subn(r"new\s+(?:UnityEngine\.)?GameObject\(([^,()]+(?:\([^()]*\))?),\s*typeof\((?:UnityEngine\.)?RectTransform\)\)", go_rect, s)
        if n: notes.append(f"{n}x NewRect")
        def go_many(m):
            global compat_needed
            compat_needed = True
            types = re.findall(r"typeof\(([\w\.]+)\)", m.group(2))
            return "Il2CppCompat.NewObject(" + m.group(1) + ", " + ", ".join(f"Il2CppType.Of<{t}>()" for t in types) + ")"
        s, n = re.subn(r"new\s+(?:UnityEngine\.)?GameObject\(([^,()]+(?:\([^()]*\))?),\s*((?:typeof\([\w\.]+\)\s*,?\s*)+)\)", go_many, s)
        if n:
            notes.append(f"{n}x NewObject")
            if "using Il2CppInterop.Runtime;" not in s:
                s = "using Il2CppInterop.Runtime;\n" + s

        # 2a. expr is T name   (not already TryCast)
        def is_pat(m):
            expr, t, name = m.group(1), m.group(2), m.group(3)
            if not known(t) or "TryCast" in expr:
                return m.group(0)
            return f"{expr}?.TryCast<{t}>() is {t} {name}"
        s, n = code_subn(OPERAND + r"\s+is\s+" + TYPE + r"\s+(\w+)\b", is_pat, s)
        if n: notes.append(f"{n}x is-pattern")
        # 2b. expr is T   (type test, no variable) -> TryCast != null
        def is_test(m):
            expr, t = m.group(1), m.group(2)
            if not known(t) or "TryCast" in expr:
                return m.group(0)
            return f"{expr}?.TryCast<{t}>() != null"
        s, n = code_subn(OPERAND + r"\s+is\s+" + TYPE + r"(?=\s*[\)\|&;?:,]|\s*$)", is_test, s)
        if n: notes.append(f"{n}x is-test")
        # 2c. expr as T
        def as_cast(m):
            expr, t = m.group(1), m.group(2)
            if not known(t):
                return m.group(0)
            return f"{expr}?.TryCast<{t}>()"
        s, n = code_subn(OPERAND + r"\s+as\s+" + TYPE + r"\b(?!\s*[\w<])", as_cast, s)
        if n: notes.append(f"{n}x as")
        # 2d. (T)expr  - only member chains / calls, only known types, not generic args
        def hard_cast(m):
            pre, t, expr = m.group(1), m.group(2), m.group(3)
            if not known(t):
                return m.group(0)
            return f"{pre}{expr}.Cast<{t}>()"
        s, n = code_subn(r"([=\(,\s\[]|return\s)\(" + TYPE + r"\)\s*([a-z_][\w]*(?:\.[\w]+|\([^()]*\))*)", hard_cast, s)
        if n: notes.append(f"{n}x hard cast")

        # 3. corner-style struct buffers
        def buf(m):
            mods, t, name, size = m.group(1), m.group(2), m.group(3), m.group(4)
            return (f"// IL2CPP array: the game fills it in place; a C# array would be copied and stay empty.\n"
                    f"        {mods}Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<{t}> {name} = "
                    f"new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<{t}>({size});")
        s, n = re.subn(r"((?:private |internal |public )?(?:static )?(?:readonly )?)(Vector3|Vector2)\[\]\s+(\w*Corners\w*)\s*=\s*new\s+(?:Vector3|Vector2)\[(\d+)\];", buf, s)
        if n: notes.append(f"{n}x corner buffer")

        # 4. local corner buffers: var corners = new Vector3[4];
        s, n2 = re.subn(r"var (\w*[cC]orners\w*) = new (Vector3|Vector2)\[(\d+)\];",
                        r"var \1 = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<\2>(\3); // IL2CPP array: filled in place", s)
        if n2: notes.append(f"{n2}x local corner buffer")
        # 5. Unity overrides: interop members are public, so 'protected override' must become 'public override'
        s, n3 = re.subn(r"protected override (void|bool|Texture|Material|float|int) (OnPopulateMesh|UpdateGeometry|UpdateMaterial|OnDestroy|OnEnable|OnDisable|OnRectTransformDimensionsChange|OnTransformParentChanged|OnCanvasHierarchyChanged|OnDidApplyAnimationProperties|Awake|Start|OnValidate|Rebuild|SetVerticesDirty|SetMaterialDirty)\b",
                        r"public override \1 \2", s)
        if n3: notes.append(f"{n3}x override made public")

        if s != o:
            open(p, "w", encoding="utf-8").write(s)
            print(p, ", ".join(notes))

if compat_needed:
    cp = os.path.join(srcdir, "Il2CppCompat.cs")
    if not os.path.exists(cp):
        open(cp, "w", encoding="utf-8").write(COMPAT % ns)
        print("wrote", cp)
