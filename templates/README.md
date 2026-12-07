# templates

| file | use |
|---|---|
| `Client.csproj` | SPT 5 client plugin project: `net10.0`, BepInEx 6 IL2CPP, every `BepInEx\interop\*.dll`, SPT's client libraries, `KeyboardShortcut`. Build with `dotnet build -c Release -p:SPTPath="C:\SPT5"`. Keep your own `AssemblyName`, `Version` and embedded resources. |
| `Il2CppFields.cs` | `Il2CppFields.Field(type, "_name")` returns a `FieldInfo` that reads/writes the interop property of that name. For reflection-heavy code that can't be made typed right away (trap 2). `tools/fieldshim.py` rewrites call sites to it. |
| `Il2CppCompat.cs` | `NewRect(name)` / `NewObject(name, …)`: stand-ins for `new GameObject(name, typeof(…))` (trap 7), used by `tools/il2cppfix.py`. |
| `UMath.cs` | Managed copies of Unity's value-type math (trap 28), ported from Unity's C#. Added by `tools/managedmath`. |
| `Il2CppBuffer.cs` | A growable list backed by an IL2CPP array, for mesh data rebuilt every frame without allocating a new IL2CPP array each time. Ranged `SetUVs`/`SetTriangles` can take it; ranged `SetVertices`/`SetColors` can't (trap 27). |

The `.cs` files have `namespace @NAMESPACE@`; replace it with your mod's namespace (the scripts do this when they copy them).

Server mods don't need a template: take your 4.1 `.csproj`, switch to `net10.0` if it isn't, and replace the NuGet
references with `SPT_Runtime` ones as shown in [docs/06](../docs/06-server-mods.md).
