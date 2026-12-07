# Mechanical BepInEx 5 (Mono) -> BepInEx 6 (IL2CPP) port of a plugin entry class.
#   python portplugin.py <plugin.cs> <PluginClass> <srcdir>
# - BaseUnityPlugin -> BasePlugin, Awake -> Load
# - static ManualLogSource Log -> Logger (BasePlugin already has an instance Log)
# - Unity messages on the plugin (Update, LateUpdate, FixedUpdate, OnGUI, OnDestroy, OnApplicationQuit, Start)
#   become static methods called from an injected <Plugin>Runner MonoBehaviour
# - enabled = false -> Disabled = true (the runner checks it)
# - SPT.* namespaces -> SPTushonka.*
# Whatever this cannot do shows up as compile errors.
import re, sys, os

path, cls, srcdir = sys.argv[1], sys.argv[2], sys.argv[3]
s = open(path, encoding="utf-8-sig").read()

def sub(pattern, repl, count=0, flags=0):
    global s
    s, n = re.subn(pattern, repl, s, count=count, flags=flags)
    return n

sub(r":\s*BaseUnityPlugin\b", ": BasePlugin")
# static logger field
n = sub(r"(internal|public|private)\s+static\s+(BepInEx\.Logging\.)?ManualLogSource\s+Log\s*;", r"\1 static \2ManualLogSource Logger;")
if n:
    sub(r"\bLog\s*=\s*Logger\s*;", "Logger = Log;")
    # remaining static uses of Log in this file (instance Logger.X calls now hit the static field: same source)
    sub(r"(?<![\w.])Log\.(Log\w+|Dispose)\(", r"Logger.\1(")
    sub(r"(?<![\w.])Log\?\.", "Logger?.")
sub(r"(private|protected|public|internal)?\s*void\s+Awake\s*\(\s*\)", "public override void Load()", count=1)
if not n and re.search(r"(?<![\w.])Logger\.", s):
    # BepInEx 5's instance Logger was used directly: give the class a static Logger set from Log.
    s = re.sub(r"(class\s+" + cls + r"\s*:\s*BasePlugin[^\{]*\{\n)",
               r"\1        internal static BepInEx.Logging.ManualLogSource Logger;\n\n", s, count=1)
    s = re.sub(r"(public override void Load\(\)\s*\{\n)", r"\1            Logger = Log;\n", s, count=1)
had_disable = sub(r"(?<![\w.])enabled\s*=\s*false\s*;", "Disabled = true;")

messages = ["Update", "LateUpdate", "FixedUpdate", "OnGUI", "OnDestroy", "OnApplicationQuit", "Start", "OnEnable", "OnDisable"]
moved = []
for m in messages:
    if sub(r"(private|protected|public|internal)?\s*void\s+" + m + r"\s*\(\s*\)", "internal void Plugin" + m + "()", count=1):
        moved.append(m)

needs_runner = bool(moved)
if needs_runner or had_disable:
    # register + add the runner as the first thing in Load, after the logger is set
    hook = ("\n            // IL2CPP: BasePlugin is not a MonoBehaviour, so Unity callbacks run on an injected component.\n"
            "            Il2CppInjection.RegisterAll(typeof(" + cls + ").Assembly, Log);\n"
            "            Instance = this;\n"
            "            AddComponent<" + cls + "Runner>();\n")
    m = re.search(r"public override void Load\(\)\s*\{[^\n]*\n", s)
    body_start = m.end()
    m2 = re.search(r"Logger\s*=\s*Log;\s*\n", s[body_start:body_start+400])
    ins = body_start + (m2.end() if m2 else 0)
    s = s[:ins] + hook + s[ins:]
    # Disabled flag on the plugin class (and Instance, unless the plugin already has one)
    has_instance = re.search(r"static\s+" + cls + r"\s+Instance\b", s) is not None
    s = re.sub(r"(class\s+" + cls + r"\s*:\s*BasePlugin[^\{]*\{\n)", r"\1        /// <summary>Set when the plugin could not start: its runner then does nothing.</summary>\n        internal static bool Disabled;\n\n" + ("" if has_instance else "        /// <summary>The loaded plugin, for its runner to call into.</summary>\n        internal static " + cls + " Instance;\n\n"), s, count=1)
    calls = "\n".join(
        "        private void {0}()\n        {{\n            if ({1}.Disabled || {1}.Instance == null) return;\n            {1}.Instance.Plugin{0}();\n        }}\n".format(mm, cls) for mm in moved)
    runner = ("\n    /// <summary>Runs the plugin's Unity callbacks (BasePlugin itself is not a MonoBehaviour on IL2CPP).</summary>\n"
              "    public class " + cls + "Runner : UnityEngine.MonoBehaviour\n    {\n"
              "        public " + cls + "Runner(System.IntPtr pointer) : base(pointer) { }\n\n" + calls + "    }\n")
    # append inside the namespace: before the last closing brace if the file uses a block namespace
    stripped = s.rstrip()
    if re.search(r"^namespace\s+[\w.]+\s*;", s, re.M):
        s = stripped + "\n" + runner
    else:
        idx = stripped.rfind("}")
        s = stripped[:idx].rstrip() + "\n" + runner + "}\n"

def usings(text):
    # BepInEx 6 renames: the chainloader's plugin table
    text = text.replace("Chainloader.PluginInfos", "IL2CPPChainloader.Instance.Plugins")
    if "IL2CPPChainloader" in text and "using BepInEx.Unity.IL2CPP;" not in text:
        text = text.replace("using BepInEx.Bootstrap;", "using BepInEx.Unity.IL2CPP;")
        if "using BepInEx.Unity.IL2CPP;" not in text:
            text = "using BepInEx.Unity.IL2CPP;\n" + text
    text = text.replace("SPT.Reflection.Patching.ModulePatch", "SPTushonka.Reflection.Patching.ModulePatch")
    text = text.replace("BepInEx.BaseUnityPlugin", "BepInEx.Unity.IL2CPP.BasePlugin")
    text = text.replace("using SPT.Reflection.Patching;", "using SPTushonka.Reflection.Patching;")
    text = text.replace("using SPT.Common.Http;", "using SPTushonka.Common.Http;")
    text = text.replace("using SPT.Reflection.Utils;", "using SPTushonka.Reflection.Utils;")
    text = text.replace("using SPT.Common.Utils;", "using SPTushonka.Common.Utils;")
    return text

for add in ["using BepInEx.Unity.IL2CPP;", "using SPTushonka.Reflection.Il2Cpp;"]:
    if add not in s:
        s = re.sub(r"(using BepInEx;\s*\n)", r"\1" + add + "\n", s, count=1)
s = usings(s)
open(path, "w", encoding="utf-8").write(s)

# other files: Plugin.Log. -> Plugin.Logger.
for dp, dn, fn in os.walk(srcdir):
    if re.search(r"[\\/](obj|bin|\.git)([\\/]|$)", dp):
        continue
    for f in fn:
        if not f.endswith(".cs"):
            continue
        p = os.path.join(dp, f)
        if os.path.abspath(p) == os.path.abspath(path):
            continue
        t = open(p, encoding="utf-8-sig").read()
        u = re.sub(r"\b" + cls + r"\.Log\.", cls + ".Logger.", t)
        u = usings(u)
        if u != t:
            open(p, "w", encoding="utf-8").write(u)
print("ported", path, "moved:", moved, "disable:", bool(had_disable))
