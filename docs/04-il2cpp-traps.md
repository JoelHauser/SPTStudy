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
- This fork's interop also generates extension overloads that take managed delegates (e.g.
  `TMPro_EventManager.TEXT_CHANGED_EVENT.Add(OnTextChanged)` via `UnityTextMeshProArgumentExtensions`). They convert on every call,
  but the conversion is cached by method + target, so `Remove(OnTextChanged)` on the same instance does find what `Add` put in.
  A lambda is a new target each time: keep the delegate you added if it's a lambda.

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

### 18. Server mods on the 4.1 NuGet packages, and tests on the 4.1 game

Server mods built against the 4.1 NuGet packages compile and prove nothing about 5.x. See [06](06-server-mods.md).

The same goes for tests. A suite that reads the game's `Assembly-CSharp` as metadata (to check members the compiler can't:
names reached by string, Harmony argument names) still points at 4.1's `EscapeFromTarkov_Data\Managed`, which SPT 5 doesn't have.
In one port 27 such tests had simply stopped running. To port them, read `BepInEx\interop\Assembly-CSharp.dll` with
`System.Private.CoreLib` as the core assembly and resolve against `interop`, `BepInEx\core` and the runtime folder, then expect:
fields as properties of the same name, interfaces as plain classes (check for the handler method, not
`GetInterfaces()`), and `Il2CppSystem.Action` / `Il2CppSystem.Threading.Tasks.Task` where 4.1 had the `System` ones.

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

### 28. Unity math is native, and every result is boxed

Trap 22 is the tip of it. In the interop **every** member of Unity's value types is an `il2cpp_runtime_invoke` whose result
comes back boxed on the IL2CPP heap: `Mathf.Clamp01/Lerp/Max/Sin/Round`, every `Vector2`/`Vector3`/`Color` operator, `.magnitude`,
`.normalized`, `Vector3.Dot`, `Matrix4x4.MultiplyVector`, `Color32 ↔ Color` conversions, even `Vector2.zero`, `Color.white` and
`Rect.width`. Each `a - b` is a native round trip plus a garbage allocation where Mono ran a few instructions. Implicit
conversions hide them: `list.Add(vector2)` into a `Vector3` list is a native call.

Measured: CLASSIFIED's loading terminal went from 0.7–0.8 ms/frame on 4.1 to 3.8 ms/frame on 5.x with the same code. The ports
had ~2,900 such call sites, 1,439 in CLASSIFIED alone.

`tools/callees.cs` shows what an interop method's body calls (NATIVE or managed); `tools/unitymath.cs` counts these call sites
per method of a built plugin. The fix is [`templates/UMath.cs`](../templates/UMath.cs), managed copies of the Unity math
(ported from Unity's C#: same formulas, epsilons, banker's rounding), applied by **`tools/managedmath`**, a Roslyn rewriter
that compiles the mod with its real references, rewrites only what the compiler binds to the Unity members, then recompiles
and checks every rewritten call binds to the UMath overload with exactly the original parameter types:
```
dotnet run --project tools/managedmath -c Release -- src/MyMod/MyMod.csproj MyMod          # report
dotnet run --project tools/managedmath -c Release -- src/MyMod/MyMod.csproj MyMod --write  # rewrite + add UMath.cs
```
It leaves alone lifted (nullable) operators, setters and anything without a managed copy (quaternion construction,
`Bounds.Encapsulate`), and reports those. The same goes for struct *fields*: `v.x` is a plain read and was never the problem.

More on measuring and fixing this kind of cost: [11-performance.md](11-performance.md).

### 29. Reading game objects in a loop allocates

Every read of a reference-typed field or property of a game object (`textInfo.characterInfo`, `meshInfo[i].colors32`) makes a new
wrapper object; non-blittable structs (TextMeshPro's `TMP_CharacterInfo`, `TMP_MeshInfo`) come back as wrappers too, and
`TMP_Text.text` copies the native string into a new managed one each read. Code that read these per character per frame on Mono
(cheap field access) allocates hundreds of objects per frame on IL2CPP. Read them once outside the loop, cache per-mesh
arrays, and compare strings only when something changed (TextMeshPro's `TEXT_CHANGED` event tells you).

### 30. Whole Unity types can be stripped

Unity strips what the game's own code never calls, and sometimes that is a whole type. EFT 1.3.5 has no
`ParticleSystem.ShapeModule`, `ColorOverLifetimeModule`, `SizeOverLifetimeModule` or `TextureSheetAnimationModule` in the
interop, and `ParticleSystem.shape`/`.colorOverLifetime`/... are gone with them. `Renderer.GetClosestReflectionProbes` and the
generic `AssetBundle.LoadAllAssets<T>()` are gone too. Il2CppInterop "unstrips" some members of types that survive (you'll see
`..._InjectedDelegate` fields), but never a type that is missing.

The engine's native code is all still there. Call it the way the unstripped members do: `IL2CPP.ResolveICall<TDelegate>(name)`.
The names and signatures are in the Unity reference assemblies BepInEx downloads for the game's exact version
(`BepInEx\unity-libs\UnityEngine.*.dll`): read them as metadata (e.g. with `MetadataLoadContext`); methods marked
`InternalCall` are the native entry points. For a module struct, `this` is a pointer to the struct, whose only field is the
`ParticleSystem`'s IL2CPP object pointer; curve and gradient setters take `MinMaxCurveBlittable`/`MinMaxGradientBlittable`
(both survive in the interop) by pointer, with `AnimationCurve.m_Ptr` / `Gradient.m_Ptr` as the handles:
```csharp
delegate void SetBool(IntPtr self, byte value);
var setEnabled = IL2CPP.ResolveICall<SetBool>("UnityEngine.ParticleSystem/ShapeModule::set_enabled");
var self = ps.Pointer;
setEnabled((IntPtr)(&self), 1);
```
Resolve lazily and treat a failure as "leave the default": a renamed icall then costs a log line, not the plugin. *Observed:*
the types are missing and the signatures above are what `unity-libs` declares. *Inferred:* the calling convention, copied from
the interop's own unstripped delegates (`set_prewarmDelegate.Invoke(IntPtr @this, bool value)`); not yet run in game.

**Observed later (trap 36):** on EFT 1.3.5 none of these module icalls resolve: the loader can't name them. The
technique stands for icalls it can name; check with `tools/icallcheck.cs` first.

**Observed later still (traps 41, 42), on loader `d0cce39`:**
- "Treat a failure as leave the default" catches nothing. `ResolveICall` never fails; the failure comes at the first call.
  Test with `il2cpp_resolve_icall` first (trap 42).
- `ShapeModule::set_enabled`, the example above, still doesn't resolve.
- `ShapeModule::set_angle`, `set_radius` and `set_shapeType` do resolve now, and so do the `MainModule` setters when written
  with `/`.

The generic `LoadAllAssets<T>` is the easy case: `bundle.LoadAllAssets(Il2CppType.Of<T>())`, then `TryCast<T>()` each result.

### 31. Patch signatures aren't checked by the compiler

A Harmony patch method is matched to its target by parameter name and type at patch time, so everything 1.3.5 changed in a
signature compiles and then fails, silently or with an exception that a per-class try/catch swallows:
- `___field` injection (trap 16);
- `float? amount` where the target now takes `Il2CppSystem.Nullable<float>`;
- `ref Task<GameObject> __result` where the target returns an `Il2CppSystem.Threading.Tasks.Task<GameObject>`;
- a `typeof(float?)` in a `TargetMethods()` type list, which then finds nothing.

`tools/patchsig.cs` checks every `[HarmonyPatch]` patch in a built plugin against the interop: the target exists and is one
overload, `__instance` fits, `__result` is the return type, each named argument exists with that type. It found five of
these in a port that built cleanly. It can't see patches made in code (`harmony.Patch(...)`, `ModulePatch`, `TargetMethod`):
read those by hand with `sigs.cs`.

### 32. An inlined target usually has a patchable neighbour

Before giving up on an `[InlinedInto]` target, look at what it does and where it sits:
- **Its body may be a virtual or interface call**, which survives inlining. `HealthEffectsComponent.UseTime` is inlined into
  three callers, but its body is `_template.UseTime` through an interface, so a postfix on `FoodDrinkTemplate`'s explicit
  implementation (`"EFT.InventoryLogic.IHealthEffectsComponentTemplate.get_UseTime"`) sees every read.
- **Its neighbours in the caller may not be inlined.** `Player.IkProcess` (sets the IK targets) is inlined into `VisualPass`,
  but in 4.1's `VisualPass` it is followed by `AdjustElbows` and `IkApply` (the solve) and preceded by
  `PlayerBones.RotateHead`, all still real calls on 1.3.5. A prefix on `AdjustElbows` is where an `IkProcess` postfix was; a
  `RotateHead` postfix (filtered to the right player's bones) is where its prefix was. Read the order from the 4.1 IL
  (Mono.Cecil over the 4.1 `Assembly-CSharp`), and check each neighbour isn't inlined itself.
- **A base method inlined into one override**: `ItemView.UpdateStaticInfo` lives on in `GridItemView.UpdateStaticInfo`.

*Inferred:* that 1.3.5 calls them in the same order as 4.1. The neighbours' caller counts (1, from `VisualPass`) fit it.

*Observed since:* a per-stage trace showed the `AdjustElbows` prefix running every frame, inside `VisualPass`. For the
arms, though, it is not where 4.1's solve reads the targets any more. 1.3.5 moved arm IK into a native batch after
`VisualPass`, so targets set there are lost. See trap 39.

### 33. Finding a target by reading its IL doesn't work any more

Some 4.1 mods found a compiler-generated method by scanning its IL (say, the closure that calls `string.IndexOf`), because its
generated name changes between game versions. Interop method bodies are trampolines: the scan finds nothing, and the patch
quietly isn't applied. Read the 4.1 IL to learn the closure's *shape* (its fields, which of its lambdas does what), then find the
1.3.5 closure by shape in the interop: field names and types (interop exposes them as properties), parameter and return types,
and the order of its `_b__N` lambdas. One flea-market closure kept its layout but its search text changed from a `string value` to
a `SearchQuery query` struct (text in `_text`).

### 34. Generic methods may not patch

A Harmony patch on a generic method's instantiation (`Setup<T>`, through `MakeGenericMethod`) goes through the IL2CPP
detour for one native method that is shared by every reference-type `T`. Whether Il2CppInterop's Harmony support accepts it
isn't settled here. Keep the patch in its own try/catch and add a fallback on the first non-generic call that follows it
(`MedsController.Spawn` after `Setup<T>`), guarded so it only acts when the generic patch didn't run. *Observed:* `MedsController.Setup<T>` patched through
`MakeGenericMethod` fired in game (Il2CppInterop warns that the patch covers every instantiation sharing the body); the
fallback never ran.

### 35. A generic your plugin creates may not exist natively

`new Il2CppSystem.Collections.Generic.List<AnimatorClipInfo>()` compiles, but IL2CPP only has native code for the
instantiations the game itself used. For a value-type argument there is no shared fallback (reference types share one
`__Canon` instantiation, so `List<SomeGameClass>` is safe). Prefer the API's array or indexer overloads:
`animator.GetCurrentAnimatorClipInfo(layer)` returns an array; `overrideController[clip] = newClip` instead of building the
`List<KeyValuePair<AnimationClip, AnimationClip>>` that `GetOverrides`/`ApplyOverrides` want. *Inferred* from how IL2CPP
generates generics; the safe overloads were used instead of testing it.

### 36. "Unstripped" members fail unless the loader can name their icall

Il2CppInterop rebuilds Unity members the game never compiled (you'll see an `<icall>DelegateField` in the interop type instead
of a `NativeMethodInfoPtr_...`). Their bodies call the engine through `IL2CPP.ResolveICall("UnityEngine.X::Y")`. EFT 1.3.5's
engine has no plain icall names at all (`UnityPlayer.dll` contains none); the loader answers a name only if it is in its
table (logged at start-up in `tushonka.log`, "answered from a table" / "replaced under": 544 names) or the game compiled
the wrapper that calls it. Everything else compiles, passes `jitcheck`, and throws at its first call:
```
System.Exception: ICall with signature UnityEngine.Texture2D::SetPixelDataImplSpan_Injected was not resolved
```
*Observed* on: `AnimatorOverrideController` creation and `SetClip` (no runtime clip overrides at all),
`RuntimeAnimatorController.animationClips`, `Texture2D.SetPixelData`, `Gradient.SetKeys`, the four stripped particle
modules (trap 30), several `ParticleSystem.MainModule` and `ParticleSystemRenderer` setters, `Renderer.GetPropertyBlock`,
lighting reads (`RenderSettings.sun/ambientProbe`, `LightProbes.GetInterpolatedProbe`), `ReflectionProbe` setters.

`tools/icallcheck.cs` lists every such icall a built plugin can reach, against the table in your `tushonka.log`. Fixes, in
order of preference: a member the game compiled (`SetPixels32` for `SetPixelData`, `colorKeys`/`alphaKeys` for `SetKeys`); a
different API that is native (Playables for clip playback: `PlayableGraph`, `AnimationClipPlayable`, `AnimationMixerPlayable`,
`AnimationPlayableOutput` all are); assets set up in a bundle instead of from code; or asking for the name to be added to the
loader's table. Guard what's left so a missing icall degrades a feature instead of aborting the method around it.

**Update (SPTushonka `543eed0` and later; observed).** The loader now resolves icalls through the game's own resolver, and
`tushonka.log` lists a name only once something has asked for it. That changes three things:
- **The list above is out of date.** Of the 54 icalls one mod checks at start-up, 40 resolve on `d0cce39` (tested with
  `il2cpp_resolve_icall`, trap 42). They include `AnimatorOverrideController` `Internal_Create`/`SetClip`,
  `Gradient.SetKeys`, `RuntimeAnimatorController.animationClips`, `RenderSettings.sun` and the `ParticleSystem/MainModule`
  setters. Fourteen still don't: `ShapeModule::set_enabled`, the `ColorOverLifetimeModule` setters,
  `TextureSheetAnimationModule` `numTilesX/Y`, `LightProbes.GetInterpolatedProbe`, `RenderSettings.ambientProbe`,
  `Texture2D.SetPixelDataImplSpan`, the `Renderer` property-block reads, `ReflectionProbe` `boxProjection`/`farClipPlane`,
  `Mesh.FromInstanceID` and `SphericalHarmonicsL2.Evaluate`.
- **A name that resolves can still fail through the interop.** Nested types are named with `+` there and `/` by the game
  (trap 41).
- **`tools/icallcheck.cs` now reports false "missing" results.** It compares against `tushonka.log`, which no longer
  holds the whole table, and an "answered from a table" line in it doesn't prove the call works either. Test at runtime
  instead (trap 42).

### 37. One native body can serve hundreds of methods

The IL2CPP build folds identical method bodies. Every `return false;` virtual shares one body, so a patch on
`MedsController.CanInteract` also runs for ~930 other methods (bot AI checks, `GraphManager.IsInVR`, ...), with
`__instance` of whatever type called it. Il2CppInterop says so at patch time:
```
[Warning:Il2CppInterop] virtual bool EFT.Player+MedsController::CanInteract() shares its native body with 931 other methods
and the detour runs for all of them ... Patch a method with its own body instead
```
Read the load log for that warning after every new patch. If there is no other place to patch, make the patch cheap and safe:
compare `__instance.Pointer` against a pointer you set elsewhere, and touch no field of `__instance` before that test (reading
a field through the wrong type reads arbitrary memory).

### 38. Interop instance methods beat your extension methods

An extension method only binds when no instance method of that name fits. The interop adds members you won't expect
(unstripped ones, trap 36): `AssetBundle` has an instance `LoadAll<T>()`, so an extension `LoadAll<T>(this AssetBundle)` is
silently never called, and the instance one returned `null` in game. Give helpers names the interop doesn't use
(`LoadAllOf<T>`), and check what a call binds to when it behaves oddly.

### 39. Arm IK runs in a native batch: steer it after `IkApply`

On 4.1 you moved a hand by setting the FinalIK limb solver's target before the solve (an `IkProcess` postfix). On 1.3.5,
`IkProcess` is inlined (trap 32), and the FinalIK `LimbIK` components on the arms are disabled. The arms are solved in a
batch on `Player`. One frame for the local player, traced stage by stage (*observed*):

1. `VisualPass` (`AdjustElbows` runs inside it, and `EnqueueLocalSceneIkPlayer` queues the player's limbs into static
   native arrays).
2. `ExecuteLocalSceneIkBatch` solves all queued limbs. It **recomputes each target from the weapon's hand markers inside
   the solve**, and resets the "interaction" fields.
3. `ApplyLocalSceneIkPostBatch` writes the solved bones and calls `Player.IkApply`.
4. `EndLocalSceneIkLateUpdate` rescales the first-person hands.
5. Render. All of this runs on the main thread.

So anything written before step 2 is thrown away. None of these moved the hand:
- the solver's `target`/`IKPosition` (from an `AdjustElbows` prefix, `IKSolverLimb.PrepareParallelSolve` or
  `OnUpdateVirtual`);
- the batch's own target and interaction arrays, written before `ExecuteLocalSceneIkBatch`.

What works is solving the arm yourself in an **`IkApply` postfix**: after the batch has posed it, and after the game has
finished the hands. FinalIK's static `IKSolverTrigonometric.Solve(upper, fore, hand, target, bendNormal, 1f)` is native and
does the same two-bone math 4.1's limb solver did. Then set the hand rotation, then any finger pose. Fingers posed earlier
get re-gripped to the weapon.

To find a stage like this, write a trace patch. Postfix every candidate method, log the bone you care about after each
one for a single frame, and compare. One traced frame showed which stage moved the palm.

### 40. A wrapper constructor that throws crashes the game later

`new Il2CppReferenceArray<AnimationEvent>(n)` hit a case where `il2cpp_array_new` returned null. Il2CppObjectBase's
constructor then threw a `NullReferenceException` while creating the GC handle. The managed object already existed by
then, so it still had a finalizer. Some time later the .NET finalizer thread ran it, freed GC handle 0, and the game died
with an access violation in `coreclr.dll`. The stack had nothing to do with the code that caused it, and the managed log
had no line about it. (*Observed*, from a crash dump.)

- **Triage:** in `dotnet-dump analyze`, `clrthreads` marks the Finalizer thread; `setthread` to it, then `clrstack`
  (trap 25). A finalizer frame in `Il2CppObjectBase` means a wrapper was half-built earlier.
- **Fix:** don't construct the wrapper that fails, because catching the exception doesn't stop its finalizer. Here,
  `AnimationClip.events` was replaced by reading each event through its pointer (`GetEventsInternal`, then
  `PointerToAnimationEvent` per event), and clearing with `SetEventsInternal(null, 0)`.
- *Inferred, untested:* where you must build such an array, call `IL2CPP.il2cpp_array_new` yourself, check it for zero,
  and only then wrap the pointer.

### 41. Interop icall names use `+` for nested types; the game wants `/`

The interop's unstripped members of a nested type resolve their icall with C#'s nested-type separator:
`UnityEngine.ParticleSystem+MainModule::set_simulationSpace`. Unity's own name, the one the game answers, is
`UnityEngine.ParticleSystem/MainModule::set_simulationSpace`. So `ps.main.simulationSpace = ...` throws "ICall ... was not
resolved", even though the same native function resolves under `/`. (*Observed*, for `MainModule`'s `simulationSpace`,
`scalingMode` and `playOnAwake` setters.)

The fix is to resolve the `/` name yourself and call it through a pointer to the module struct, as in trap 30. Called that
way, the three setters ran in game without errors. Any nested Unity type is suspect: `ParticleSystem` modules, `Rendering` nested
structs.

### 42. `IL2CPP.ResolveICall` never fails at resolve time

For an icall the game doesn't have, `IL2CPP.ResolveICall<T>(name)` doesn't throw and doesn't return null. It returns a
delegate stub that throws `ICall with signature ... was not resolved` **when you call it**. That has two consequences:
- A try/catch around resolution catches nothing.
- Setup code that resolves at the start and calls later fails halfway through. In one port, the hands' prop setup threw
  partway through, and the half-built state then showed the wrong item in game.

Test whether the name exists instead:
```csharp
static bool HasICall(string name) => IL2CPP.il2cpp_resolve_icall(name) != IntPtr.Zero;
```
Check every engine function the mod needs once at start-up, log the missing ones in one line, and switch those features
off. Neither "it compiled", "ResolveICall returned", nor an "answered" line in `tushonka.log` shows that a call will work
(trap 36). Only this check or an actual call does. (*Observed*: on loader `d0cce39` it reports 14 of 54 missing. The
calls the mod made through names it reported present, the `MainModule` setters among them, ran in game without errors.)

