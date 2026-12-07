# 3. Porting a client mod, step by step

The order that worked across twelve ports. Steps 1 to 5 are mostly scripted (see [tools/](../tools/README.md)); steps 6 to 10 are
where the real bugs are.

## 1. Branch and project

- Make a separate branch or worktree for SPT 5 (`spt-5.0`), so the 4.1 build stays releasable. Expect to ship the two
  in pairs for a while.
- Replace the `.csproj` with [`templates/Client.csproj`](../templates/Client.csproj) (keep your `AssemblyName`,
  embedded resources and extra items).
- Bump the version. I used the next major (1.0.4 → 2.0.0; 0.3.0 → 0.4.0) so the SPT 5 build is unmistakable on the Forge.

## 2. Plugin entry point

`python tools/portplugin.py Plugin.cs PluginClass src/`:

- `BaseUnityPlugin` → `BasePlugin`, `Awake()` → `public override void Load()`
- a static `Logger` assigned from `Log`
- `Update`/`LateUpdate`/`OnGUI`/`Start`/`OnDestroy` move to an injected `<Plugin>Runner : MonoBehaviour` that forwards to
  the plugin instance
- `enabled = false` → `Disabled = true`
- `SPT.*` namespaces → `SPTushonka.*`; `Chainloader.PluginInfos` → `IL2CPPChainloader.Instance.Plugins`

Then fix what the compiler reports. Typical leftovers: `gameObject.AddComponent<T>()` → `AddComponent<T>()`;
`Info.Location` → `typeof(Plugin).Assembly.Location`; `info.Instance.Config` → `(info.Instance as BasePlugin)?.Config`;
coroutines started from the plugin need the runner component.

## 3. Components

- Every class deriving from `MonoBehaviour` (or `Graphic`, `UIBehaviour`...) needs `public X(System.IntPtr ptr) : base(ptr) { }`
  (`tools/injectctors.py`) and must be registered: `Il2CppInjection.RegisterAll(typeof(Plugin).Assembly, Log)` in `Load`.
- Interop interfaces they declare (`IPointerClickHandler`...) are picked up automatically at registration.
- Overrides of Unity members must be `public override` (the interop members are public).

## 4. Mechanical rewrites

- `python tools/il2cppfix.py src/ MyNamespace`: `new GameObject(n, typeof(RectTransform))` → helper; `as`/`is`/casts
  on game classes → `TryCast`/`Cast`; corner buffers → IL2CPP arrays. Run `tools/typenames.cs` first (it writes
  `interop-types.txt`, the list of game reference types the script uses).
- `python tools/compbuffers.py src/`: `GetComponentsInChildren(bool, List<T>)` buffer overloads → `AddRange(GetComponentsInChildren<T>(...))`.
- `python tools/fieldshim.py src/ MyNamespace`: `AccessTools.Field`/`Type.GetField` → `Il2CppFields`, which falls back to the interop property.
- `python tools/structctors.py src/`: `new Color32(...)`, `new Vector3(...)` → object initializers (no native call).
- `python tools/keeploaded.py src/ --skip File.cs:line ...`: `.KeepLoaded()` on textures, sprites, clips and materials the mod caches.

Review every diff. The scripts are regex-based; they have rewritten a comment and an `object` before.

## 5. JSON, HTTP, config

- No game Newtonsoft (trap 26). Use `System.Text.Json`, set up as leniently as Newtonsoft was if users edit the files.
- `RequestHandler` is `SPTushonka.Common.Http.RequestHandler`; reference it directly (trap 20).
- `ConfigEntry<Color>` and other Unity types need a `TomlTypeConverter` (trap 24).

## 6. Patch targets

For every Harmony/ModulePatch target:

1. It exists in 5.x (`tools/resolve.cs` over a target list from `tools/targets.py`).
2. It isn't inlined (`[InlinedInto]`; `tools/inlined.cs`). If it is, hook its caller, or a Unity message method that runs
   the same code (Unity calls those through the patched pointer).
3. The overload lookup still matches. 1.3.5 changed many signatures; pick overloads by **parameter name**, not a type list.
4. Every injected argument name (`raidSettings`, `__0`...) exists on the target. `___field` injection doesn't work: read
   `__instance._field`.

## 7. Names in strings

Grep for `TypeByName("`, `Field("`, `Property("`, `GetMethod("`, `.Name == "`, `"_x"`. None of these are checked by the
compiler. Check each against 5.x with `tools/fullnames.cs` and `tools/sigs.cs`. Better still, replace them with
typed code now that the names are real.

## 8. Things the game fills in

Build, then `dotnet run tools/implicit.cs -- bin/Release/MyMod.dll`. It lists every place a C# array is implicitly copied into
an IL2CPP array. Fix the ones where the game writes into the array (`GetWorldCorners`, `*NonAlloc`, out buffers);
inputs (`SetPixels32`...) are fine.

## 9. Threads and callbacks

- Any worker thread or `Task.Run` that touches Unity or the game: `using var t = MainThread.AttachToIl2Cpp();` (trap 21).
- Every method native code calls into (Unity overrides, injected callbacks): wrap in try/catch (trap 23).

## 9b. Unity math

`dotnet run --project tools/managedmath -c Release -- <csproj> <Namespace> --write` moves Mathf/Vector/Color/Rect math to managed
code (trap 28). Run it after the mechanical rewrites, then `tools/unitymath.cs` on the build: what's left should be rare paths.
For per-frame loops over game objects, hoist field reads out of the loop (trap 29). Log your own ms/frame and compare it with
the 4.1 build: [11-performance.md](11-performance.md).

## 10. Invalid interop wrappers

`dotnet run --project tools/jitcheck -- <SPT5> --refs bin/Release/MyMod.dll`. It JIT-compiles every game method your
plugin can reach and lists those whose generated IL is invalid (they throw `InvalidProgramException` in game on first
call). Run it on every build.

## 11. Package

- Zip paths with forward slashes (PowerShell 5.1's `Compress-Archive` writes backslashes).
- Name it so the SPT version is obvious (`-SPT5.0.zip`).
- Server mods: see [06-server-mods.md](06-server-mods.md).

## 12. Test in game

What a first launch tells you (`BepInEx\LogOutput.log`):

- `Loading [Your Mod x.y.z]` with no `Error loading` after it
- `Registered mono type ...` for each component
- `Enabled patch ...` (SPT's ModulePatch logs under "SPTushonka") for each hook, plus Il2CppInterop warnings when you patch
  something inlined or generic
- If the game dies with no log line: see "Crash triage" in [04](04-il2cpp-traps.md)
