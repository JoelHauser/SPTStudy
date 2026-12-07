# 4. The IL2CPP traps

Everything below **compiles**. Most of it fails silently (a hook never applies, a value is always null); some of it
crashes the game. Each one was hit in a real port. They're numbered so the other docs can refer to them.

---

### 1. Patch targets looked up by a type list

```csharp
AccessTools.Method(typeof(InteractionContextHelper), "OnContainerOpen",
    new[] { typeof(GamePlayerOwner), typeof(Action), typeof(LootableContainer), typeof(float) });   // null on 5.x
```
The interop uses `Il2CppSystem.Action` and `Il2CppReferenceArray<T>`, not `System.Action` and `T[]`. 1.3.5 also changed many
signatures (`ItemUiContext.Configure` gained a `RepairController`, `SimpleStashPanel.Show` lost a `bool`,
`TraderDealScreen.Show` went from 7 to 9 parameters). **Pick overloads by a parameter name instead:**
```csharp
AccessTools.GetDeclaredMethods(type).First(m => m.Name == "Show" && m.GetParameters().Any(p => p.Name == "trader"));
```

### 2. Private fields are properties

`AccessTools.Field(t, "_x")`, `FieldRefAccess`, `Traverse.Field`, `Type.GetField` all return null: interop exposes every field as a
property of the same name. Use `instance._x` directly; it's public in the interop and compile-checked. For reflection-heavy
code, [`templates/Il2CppFields.cs`](../templates/Il2CppFields.cs) returns a `FieldInfo` backed by the property.

### 3. C# arrays are copied on the way in

`T[]` converts implicitly to `Il2CppStructArray<T>` / `Il2CppReferenceArray<T>` **by copying**. Anything the game *writes*
lands in the copy:
```csharp
static readonly Vector3[] Corners = new Vector3[4];
rect.GetWorldCorners(Corners);                    // Corners stays all zero
static readonly Il2CppStructArray<Vector3> Corners = new(4);   // fixed
```
Same for `Physics.*NonAlloc` buffers. `tools/implicit.cs` lists every implicit array conversion in a built DLL.

### 4. Interfaces and generics need TryCast

Wrappers are created as the object's most-derived class, so `is`/`as` against a **class** usually works. Against an
interface, or a generic type, use `obj.TryCast<IPlayerSearchController>()`. Note that `TryCast` needs `T : class`, and boxed
enums keep using `is`.

### 5. LINQ on game collections

Game `List<T>`, `IEnumerable<T>`, `Dictionary<,>` are `Il2CppSystem` collections. LINQ needs `ToManagedList()` /
`ToManagedDictionary()` (SPTushonka.Reflection) first. `as IDictionary`, `as IEnumerable`, `as Array` on them return null.

### 6. Equality is by native pointer

`==`, `Equals` and `GetHashCode` on interop objects compare the native object, so `HashSet<Item>`, `Contains` and
`list.Remove(x)` behave as on Mono. This one is a pleasant surprise.

### 7. `new GameObject(name, typeof(T))`

The component list is `Il2CppSystem.Type[]`. Create the object and `AddComponent<T>()`, or pass `Il2CppType.Of<T>()`.

### 8. Inlined methods

21,013 methods were marked `[InlinedInto]` by the interop generator. A patch on them installs and never runs (Il2CppInterop
logs a warning). Hook a caller, or a Unity message method (`Update`, `FixedUpdate`), which Unity calls through the patched
pointer. Examples: `InputManager.DispatchInput`, `MatchmakerTimeHasCome.ChangeStatus`, `ConsoleScreen.PullUpConsole`.

### 9. Coroutines

`StartCoroutine(MyRoutine().ToIl2Cpp())` on a MonoBehaviour you injected (`BasePlugin` has no `StartCoroutine`).

### 10. Game tasks

`Il2CppSystem.Threading.Tasks.Task` isn't awaitable: `.AsManaged()` to await, `.ToIl2Cpp()` to hand one back. A prefix
returning a task result sets `__result = Il2CppSystem.Threading.Tasks.Task.CompletedTask`.

### 11. Assets you create get unloaded

`Resources.UnloadUnusedAssets` (every scene change) can't see references held by your managed code. A `Texture2D`,
`Sprite`, `AudioClip` or `Material` you create and only keep in your own fields can be destroyed under you. Mark them
`.KeepLoaded()` (sets `HideFlags.DontUnloadUnusedAsset`). Temporary ones you `Destroy` yourself don't need it.

### 12. Unity exceptions arrive as Il2CppException

An exception thrown inside the game reaches you as `Il2CppInterop.Runtime.Il2CppException`, with the native type at the
start of the message. `catch (ArgumentException)` around `GUILayout`, or `catch (ExitGUIException)`, no longer matches:
```csharp
static bool IsNative(Exception e, string type) =>
    e is Il2CppInterop.Runtime.Il2CppException && e.Message.StartsWith(type, StringComparison.Ordinal);
```

### 13. Overrides must be public

`protected override void OnPopulateMesh(...)` → `public override`. The interop members are public.

### 14. Delegates

- A lambda converts to an IL2CPP delegate only through a `System` one: `callback = (System.Action)(() => ...)`.
- Events: `Camera.onPreCull += f` doesn't compile; use `Il2CppSystem.Delegate.Combine/Remove`, and keep the exact delegate
  you added so you can remove it.
- `button.OnClick.AddListener((UnityAction)(Action)(() => ...))`.
- IMGUI: `GUI.Window(id, rect, (Action<int>)DrawWindow, ...)`. Cache the converted delegate in a field.

### 15. Global-namespace game types shadow your names

Referencing every interop assembly brings in game types in the global namespace (`Paths`, `SearchQuery`...). They win over
`using` directives, so `Paths.BepInExRootPath` suddenly means the game's `Paths`. Put aliases **inside** the namespace block:
```csharp
namespace MyMod { using Paths = BepInEx.Paths; using SearchQuery = MyMod.Core.SearchQuery; ... }
```

### 16. `___field` argument injection, and argument names

Harmony's `___infoPanel` injection looks for a field and fails on IL2CPP: take `__instance` and read `__instance._infoPanel`.
Every named argument (`raidSettings`, `takeFromCurrent`) must exist on the 1.3.5 target, or the patch fails to apply.
`MatchmakerTimeHasCome.Show(..., RaidSettings raidSettings)` became `Show(TimeHasComeScreenController controller)`.

### 17. Transform is not IEnumerable

`transform.Cast<Transform>().FirstOrDefault(...)` doesn't compile. Use `transform.Find(name)` for a direct child, or loop over
`childCount`.

### 18. Server mods on the 4.1 NuGet packages

They compile, and prove nothing about 5.x. See [06](06-server-mods.md).

### 19. Unity 6 asset files

AssetsTools.NET's bundled `classdata.tpk` predates Unity 6000.5: Sprite (and SpriteAtlas) reads fail. Most UI icons are
atlas-packed. See [08](08-assets-ui-imgui.md).

### 20. Names in strings are invisible to the compiler

`TypeByName("SPT.Common.Http.RequestHandler")` is `SPTushonka.Common.Http.RequestHandler` on SPT 5, and even the right name
can fail: **your plugin may load before SPT's**, so its assembly isn't loaded when you look. Reference it directly. Parameters
looked up by name can be gone (`inRaid` on `SimpleStashPanel.Show`). Grep the whole solution, not just the file you fixed:
the same lookup hid in a second mod and turned its server sync off silently (one warning line, no error).

### 21. Worker threads must attach to IL2CPP

On Mono, `Mathf`, `Color32` or `Vector3` from a background thread was harmless. On IL2CPP they're native calls, and a thread the
runtime doesn't know about aborts the whole game:
`Exception code 0x80000003, faulting module GameAssembly.dll` (no managed log line at all).
```csharp
_pending = Task.Run(() =>
{
    using var attached = SPTushonka.Reflection.Il2Cpp.MainThread.AttachToIl2Cpp();
    ...   // Unity math, game types
});
```

### 22. Unity struct constructors are native calls

```csharp
new Color32(r, g, b, a)     // il2cpp_runtime_invoke, every time
new Color32 { r = r, g = g, b = b, a = a }   // pure managed: same value
```
The interop structs (`Color32`, `Color`, `Vector2/3/4`) have plain public fields and no parameterless constructor. In pixel
loops the difference is enormous, and on an unattached thread the constructor is fatal (trap 21).
`tools/structctors.py` rewrites them, keeping Unity's defaults (`Color(r,g,b)` → `a = 1`).

### 23. Nothing may escape a method native code calls into

An exception leaving an injected override (`UpdateGeometry`, `OnPopulateMesh`, a `mainTexture` getter) crosses back into
native code and kills CoreCLR: `0xc0000005 in coreclr.dll`, `System.ExecutionEngineException` on the main thread. try/catch
every override and log once.

And don't override `Graphic.OnPopulateMesh(VertexHelper)`. `Graphic` has a second, obsolete `OnPopulateMesh(Mesh)` overload
that the legacy mesh path calls; the injected override received the wrong object and `vh.Clear()` failed. (This is an
inference from the crash stack.) Override `UpdateGeometry()` instead, build a `Mesh` and `canvasRenderer.SetMesh(mesh)`.

### 24. BepInEx 6 config has no Unity types

`Config.Bind<Color>(...)` throws `Type UnityEngine.Color is not supported by the config system`. Register a converter first:
```csharp
if (!TomlTypeConverter.CanConvert(typeof(Color)))
    TomlTypeConverter.AddConverter(typeof(Color), new TypeConverter
    {
        ConvertToString = (v, t) => ColorUtility.ToHtmlStringRGBA((Color)v),
        ConvertToObject = (s, t) => ColorUtility.TryParseHtmlString("#" + s.Trim().TrimStart('#'), out var c) ? c : Color.white,
    });
```

### 25. Crash triage

- **Event Viewer** (Windows Logs → Application, or `Get-WinEvent`) gives the faulting module, exception code and offset.
  `GameAssembly.dll 0x80000003` = IL2CPP runtime abort (trap 21). `coreclr.dll 0xc0000005` = an exception escaped into native
  code (trap 23), or a CoreCLR-side fault.
- **Crash dumps** are in `%LOCALAPPDATA%\CrashDumps\EscapeFromTarkov.exe.<pid>.dmp`.
  `dotnet tool install -g dotnet-dump`, then:
  ```
  dotnet-dump analyze <dmp> -c clrthreads -c "setthread 0" -c clrstack
  ```
  `clrthreads` shows which thread holds the exception and which were running managed code ("Cooperative"); `clrstack` on
  those names your method.
- BSG obfuscated `GameAssembly.dll`'s export names, so a native offset can't be mapped to a function by export.

### 26. The game's Newtonsoft compiles and fails at runtime

`JObject.Parse(body).Value<int>("seed")` threw `The type initializer for 'MethodInfoStoreGeneric_Value_Public_Virtual_New_T_Object_0`1'
threw an exception`. The game's Newtonsoft is an IL2CPP copy; its generic methods can't be called like this. Use
`System.Text.Json` (`JsonDocument` for ad-hoc replies).

### 27. Some generated interop wrappers have invalid IL

`Mesh.SetVertices/SetColors/SetNormals/SetTangents(array, start, length, flags)` and `SetIndices(...)` throw
`InvalidProgramException` on first call. Every array overload of `SetVertices`/`SetColors` forwards to them. The property
setters work: `mesh.vertices = arr; mesh.colors32 = arr;` (and `SetUVs`, ranged `SetTriangles` are fine).
You can find these without the game: `tools/jitcheck` JIT-compiles every interop method a plugin can reach (following calls
inside the interop) and lists the invalid ones. It found exactly the two that failed in game.
