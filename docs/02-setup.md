# 2. Setup

## A working SPT 5 install

1. Copy your **live** EFT 1.3.5 folder (the one the BSG launcher keeps up to date) to a new folder, e.g. `C:\SPT5`.
   Copy it rather than moving it, or the live game breaks.
2. Extract the SPT 5 release over it.
3. Run the SPT server, then the SPT launcher. The launcher patches `GameAssembly.dll` and `global-metadata.dat`
   (keeping `.spt-bak` copies). The first game start generates `BepInEx\interop` (see [01](01-what-changed.md)).
4. Check `BepInEx\LogOutput.log` ends with the main menu loading, and that `BepInEx\interop\Assembly-CSharp.dll` exists.

Set `SPT5_PATH=C:\SPT5` for the tools in this repo.

## Build tools

- **.NET 10 SDK** (client plugins target `net10.0`, server mods too).
- Python 3 for the port scripts.
- Optional: `ilspycmd` (`dotnet tool install -g ilspycmd`) to read SPT's own plugins, and 4.1's Mono game assembly.

## The client project

Use [`templates/Client.csproj`](../templates/Client.csproj). What matters in it:

```xml
<TargetFramework>net10.0</TargetFramework>
<Reference Include="$(SPTBepInExPath)\core\BepInEx.Core.dll" Private="false" />
<Reference Include="$(SPTBepInExPath)\core\BepInEx.Unity.IL2CPP.dll" Private="false" />
<Reference Include="$(SPTBepInExPath)\core\Il2CppInterop.Runtime.dll" Private="false" />
<Reference Include="$(SPTBepInExPath)\core\0Harmony.dll" Private="false" />
<Reference Include="$(SPTBepInExPath)\core\SemanticVersioning.dll" Private="false" />
<Reference Include="$(SPTBepInExPath)\plugins\sptushonka\SPTushonka.Common.dll" Private="false" />
<Reference Include="$(SPTBepInExPath)\plugins\sptushonka\SPTushonka.Reflection.dll" Private="false" />
<Reference Include="$(SPTBepInExPath)\interop\*.dll" Private="false" />
<Reference Include="$(SPTBepInExPath)\plugins\sptushonka\ConfigurationManager\BepInEx.KeyboardShortcut.dll" Private="false" />
```

Notes:

- **Reference all of `interop\*.dll`.** Game types pull in base types from many assemblies (`Sirenix.Serialization`,
  `Unity.TextMeshPro`...), and picking them one by one fails with `CS0012 ... is defined in an assembly that is not referenced`.
- **`KeyboardShortcut`** moved out of BepInEx core in BepInEx 6. SPT 5 ships it next to ConfigurationManager.
- **`SemanticVersioning`**: `BepInPlugin.Version` is a `SemanticVersioning.Version` in BepInEx 6.
- `Private="false"` on everything: nothing from the install belongs in your zip.
- Referencing every interop assembly brings in the game's **global-namespace types**, which can shadow your own
  names (`Paths`, `SearchQuery`...). See trap 15 in [04](04-il2cpp-traps.md).

Build: `dotnet build -c Release -p:SPTPath=C:\SPT5`.

## The plugin entry point

```csharp
using BepInEx;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using SPTushonka.Reflection.Il2Cpp;
using UnityEngine;

[BepInPlugin("com.you.mymod", "My Mod", "2.0.0")]
public class MyPlugin : BasePlugin                       // was BaseUnityPlugin
{
    internal static BepInEx.Logging.ManualLogSource Logger;
    internal static MyPlugin Instance;

    public override void Load()                          // was Awake()
    {
        Logger = Log;                                    // BasePlugin's logger is Log
        Instance = this;
        Il2CppInjection.RegisterAll(typeof(MyPlugin).Assembly, Log);   // every custom MonoBehaviour
        AddComponent<MyPluginRunner>();                  // Update/OnGUI live here now
        new Harmony("com.you.mymod").PatchAll(typeof(MyPlugin).Assembly);
    }

    internal void PluginUpdate() { /* was Update() */ }
}

public class MyPluginRunner : MonoBehaviour
{
    public MyPluginRunner(System.IntPtr pointer) : base(pointer) { }   // required on injected types
    private void Update() => MyPlugin.Instance?.PluginUpdate();
}
```

`BasePlugin` isn't a `MonoBehaviour`: it has no `Update`, `OnGUI`, `StartCoroutine`, `gameObject` or `enabled`.
`AddComponent<T>()` on `BasePlugin` creates a hidden `DontDestroyOnLoad` GameObject carrying `T`.
`tools/portplugin.py` does this conversion mechanically.

## SPT 5's own helpers (SPTushonka.Reflection / SPTushonka.Common)

| 4.1 | SPT 5 |
|---|---|
| `SPT.Reflection.Patching.ModulePatch` | `SPTushonka.Reflection.Patching.ModulePatch` (same shape: `GetTargetMethod`, `[PatchPrefix]`/`[PatchPostfix]`/`[PatchFinalizer]`; no transpiler) |
| `SPT.Common.Http.RequestHandler` | `SPTushonka.Common.Http.RequestHandler` (`GetJson`, `PostJson`, async variants; same routes) |
| n/a | `Il2CppConversions`: `ToManagedList`, `ToIl2CppList`, `ToManagedDictionary`, `AsIl2CppEnumerable`, `DateTime`/`TimeSpan` `ToManaged`/`ToIl2Cpp`, `Type.ToIl2Cpp()` |
| n/a | `Il2CppInjection.RegisterAll(assembly, log)`: registers every `Il2CppObjectBase`-derived class, base classes first |
| n/a | `Il2CppTaskExtensions`: `Il2CppSystem` `Task` ⇄ `System` `Task`, `IEnumerator.ToIl2Cpp()` for coroutines |
| n/a | `Il2CppAssets.LoadAsset<T>` (AssetBundle), `KeepLoaded()` (see trap 11) |
| n/a | `MainThread.Post`, `ConsoleCommandAttribute` |
| `BepInEx.Bootstrap.Chainloader.PluginInfos` | `BepInEx.Unity.IL2CPP.IL2CPPChainloader.Instance.Plugins` (`PluginInfo.Instance` is `object`; cast to `BasePlugin` for `.Config`) |
