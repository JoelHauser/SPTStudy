# tools

Quick, single-purpose scripts written during the ports. They're regex- and metadata-based, not a framework: **review every
change they make**.

Requirements: .NET 10 SDK (the `.cs` files are file-based apps, `dotnet run x.cs -- args`), Python 3. Tools that read your
install take it from the `SPT5_PATH` environment variable: an SPT 5 folder launched once, so `BepInEx\interop` exists.

```powershell
$env:SPT5_PATH = 'C:\SPT5'
dotnet run tools/sigs.cs -- SimpleStashPanel Show
```

## Port scripts (Python, rewrite source in place)

| script | does |
|---|---|
| `portplugin.py <Plugin.cs> <PluginClass> <srcdir>` | BepInEx 5 plugin class → BepInEx 6 `BasePlugin` + injected runner MonoBehaviour |
| `injectctors.py <srcdir>` | adds `(IntPtr ptr) : base(ptr)` to every Unity component class |
| `il2cppfix.py <srcdir> <namespace>` | `new GameObject(n, typeof(...))`, `as`/`is`/casts on game types → `TryCast`/`Cast`, corner buffers → IL2CPP arrays. Needs `interop-types.txt` from `typenames.cs` |
| `compbuffers.py <srcdir>` | `GetComponents*(…, List<T>)` buffer overloads → `AddRange(GetComponents*<T>(…))` |
| `fieldshim.py <srcdir> <namespace>` | `AccessTools.Field` / `Type.GetField` → `Il2CppFields` (copies the template in) |
| `structctors.py <srcdir>` | `new Color32(…)`, `new Vector3(…)`… → object initializers, keeping Unity's defaults |
| `keeploaded.py <srcdir> [--skip File.cs:line …]` | `.KeepLoaded()` on created textures, sprites, clips, materials |
| `fixpack.py <pack.ps1>` | points a pack script at SPT 5 (interop check, `-SPT5.0` zip suffix) |
| `targets.py <out.json> Name=srcdir …` | collects every patch target (`Type::Method`) from mod sources, for `resolve.cs` |
| `errs.py` | pipe `dotnet build` into it: unique errors, short file names |

## Checkers (C#, read only)

Against the install (`SPT5_PATH`):

| tool | answers |
|---|---|
| `sigs.cs Type[,Type2] [regex]` | members with full signatures |
| `sigall.cs Type Method` | the method across every interop assembly |
| `tagged.cs Type [regex]` | methods with caller count and INLINED mark |
| `inlined.cs Type Method` | raw `[InlinedInto]` / `[CallerCount]` attributes |
| `paramtype.cs TypeName` | every method taking that type |
| `retsig2.cs ParamType [ReturnType]` | methods by shape |
| `defaults.cs Type Method` | parameter default values |
| `fullnames.cs list.txt` | which full type names exist in 5.x |

On a given DLL or folder:

| tool | answers |
|---|---|
| `resolve.cs <interopDir> targets.json` | each target: ok / INLINED / METHOD MISSING / TYPE MISSING |
| `find.cs <dll> "regex on Type::Method" <max>` | member search |
| `members.cs <dll> Type[,Type2] [regex]` | method names of a type |
| `enumv.cs <dll> Enum` | enum values |
| `meta.cs <dll> stats` | type/method counts |
| `typenames.cs <interopDir>` | writes `interop-types.txt` (game reference types, for `il2cppfix.py`) |
| `implicit.cs <plugin.dll>` | every implicit C# array → IL2CPP array copy in your built plugin (trap 3) |
| `unitymath.cs <plugin.dll> [top]` | Unity value-type math call sites per method (each one native and boxed, trap 28) |
| `callees.cs <Assembly or dll> <Type> [regex]` | what a method's body calls: NATIVE (runtime_invoke) or managed |
| `patchsig.cs <plugin.dll>` | every `[HarmonyPatch]` patch checked against its interop target: target exists, `__instance`/`__result`/named arguments have the target's types, no `___field` (traps 16, 31). Patches made in code (`harmony.Patch`, `ModulePatch`, `TargetMethod`) are listed or not seen: check those by hand |
| `icallcheck.cs <plugin.dll>` | every "unstripped" icall your plugin can reach that the loader can't name (trap 36): each throws "ICall ... was not resolved" at first call. Needs a `tushonka.log` from one launch. **Unreliable since SPTushonka `543eed0`:** that log lists only names already asked for, so the tool reports false "missing" results (trap 36). Test at runtime with `il2cpp_resolve_icall` instead (trap 42) |

## managedmath

Roslyn rewriter for trap 28: Unity math → [`templates/UMath.cs`](../templates/UMath.cs). Reads the project's compile items and
references from MSBuild, rewrites what binds to Unity's `Mathf`/`Vector2/3/4`/`Color`/`Color32`/`Rect`/`Bounds`/`Matrix4x4`
members, then recompiles and checks every rewritten call binds to the managed overload with the original parameter types. Without
`--write` it only reports.
```
dotnet run --project tools/managedmath -c Release -- src/MyMod/MyMod.csproj MyMod [--write]
```
It needs `SPT5_PATH` and a project that builds. Commit or back up first; it rewrites files in place.
It passes the install to MSBuild as `SPTPath`; a project that names it differently (`SptRoot`, say) gets it from an environment
variable of that name (`$env:SptRoot = $env:SPT5_PATH`): MSBuild reads environment variables as properties.

Notes from building it, for anyone extending these tools:
- `dotnet build -getItem:ReferencePath` on an up-to-date project returns **no** references. Run
  `dotnet msbuild <proj> -restore -t:ResolveReferences -getItem:ReferencePath -getItem:Compile` instead.
- Sources a target writes just before `CoreCompile` (a generated `ModVersion.g.cs`) aren't Compile items at that point; the
  tool picks up the last build's `obj\Release\**\*.g.cs`.
- Verify the rewrite with the compiler, not by eye: the first version turned `Color? != null` (a *lifted* Unity operator)
  into a call that no longer bound. The binding check caught it.
- In PowerShell, `tool.exe ... | Select-Object -First N` stops the process once it has N lines. A tool that writes files at the
  end never gets there. Capture the output into a variable first.

## jitcheck

JIT-compiles interop methods without running them and lists those whose generated IL is invalid (they throw
`InvalidProgramException` in game, trap 27).

```
dotnet run --project tools/jitcheck -c Release -- <SPT5> --refs bin/Release/MyMod.dll [more.dll...]
dotnet run --project tools/jitcheck -c Release -- <SPT5> UnityEngine.CoreModule Mesh [Set.*]
```
`--refs` follows calls from your plugin into the interop (three levels deep). It found exactly the two broken `Mesh` wrappers
that had crashed in game; after the fix, all 1,316 interop methods the loading-screen mods reach compiled.
