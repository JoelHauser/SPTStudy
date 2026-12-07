# 11. Performance on IL2CPP

On Mono, game code and mod code lived in the same runtime: reading a field, calling `Mathf.Clamp01` or adding two vectors were
a few instructions. On SPT 5 your mod runs on CoreCLR and the game runs as native code, and **every crossing costs**: a native
call through `il2cpp_runtime_invoke`, often a boxed result on the IL2CPP heap, and a new managed wrapper object for anything
reference-typed that comes back. Code that was fine on 4.1 can be several times slower on 5.x without a single change.

The measurement that started this: CLASSIFIED's loading terminal logs its own work per frame. Same code, 4.1: **0.7–0.8 ms/frame**.
5.x: **3.8 ms/frame**.

## What costs what

| on 5.x | cost | fix |
|---|---|---|
| struct field `v.x`, `rect.m_Width` | plain memory read | none needed |
| `Mathf.*`, `Vector2/3/4`, `Color` operators and statics, `Rect`/`Bounds` properties, `Color32 ↔ Color` | native call + boxed result | [`UMath`](../templates/UMath.cs) via `tools/managedmath` (trap 28) |
| `new Vector3(x, y, z)`, `new Color32(...)` | native call | object initializer, `tools/structctors.py` (trap 22) |
| game object field of a reference type (`textInfo.characterInfo`) | native read + new wrapper object | read once outside the loop (trap 29) |
| `TMP_Text.text` read | native string copied to a new managed string | compare only after a `TEXT_CHANGED` |
| `TMP_Text.text = s` | managed string copied to a new native one | set only when it changed |
| array a C# `T[]` is passed as | full copy (trap 3) | keep an IL2CPP array (`Il2CppStructArray<T>`) and reuse it |
| Unity message (`Update`, `LateUpdate`, `OnGUI`) on an injected class | native → managed transition per object per frame | disable components that have nothing to do; keep `OnGUI` on its own component, enabled only while drawing |
| `Mesh.vertices = buffer` | uploads the *whole* array | size buffers to what's drawn (below) |

## Finding the hot spots without a profiler

1. **Measure in the mod.** A `Stopwatch` around your per-frame work, logged as ms/frame at the end of a run, is what showed the
   5x above. Cheap, and it compares 4.1 against 5.x directly.
2. **Count native math.** `dotnet run tools/unitymath.cs -- bin/Release/MyMod.dll` lists Unity math call sites per method. Call
   sites aren't executions: a 10-site method in a per-vertex loop matters more than a 50-site layout method run once.
3. **Ask what a call really does.** `dotnet run tools/callees.cs -- UnityEngine.CoreModule Vector2 ^op_` prints NATIVE or
   managed for each method body. Point it at your own DLL to see what a method of yours calls.
4. **Read the per-frame paths** (`Update`, `LateUpdate`, `OnGUI`, anything they call, mesh/texture rebuilds) for loops over game
   objects.

## Patterns that worked

- **Rewrite the math mechanically.** `tools/managedmath` took ~2,900 native call sites across ten mods down to 20, with the
  compiler checking each one; hand edits at that scale would have broken something.
- **Hoist reads out of loops.** Name Plate's per-letter colour animation read `textInfo.characterInfo`, `characterCount` and
  `meshInfo[mesh].colors32` per letter: hundreds of wrapper objects per animated name per frame. Read once per pass, with the
  per-mesh arrays cached, it's a handful.
- **Cache string checks.** The same code compared the label's text every frame (a native string copy each time). It now
  compares once after each `TEXT_CHANGED` event, which TextMeshPro fires on every rebuild.
- **Size mesh buffers to what's drawn.** The ranged `Mesh.SetVertices` overloads are broken (trap 27), so the property setters
  upload the whole backing array. A hologram allocated 16,384 slots up front and uploaded all of them on every rebuild; starting at
  1,024 and doubling keeps the upload within 2x of the real peak. The vertex, colour and UV buffers must grow in step so their
  lengths match.
- **Throttle scene searches.** `FindObjectsOfType` crosses into native code and walks the scene; on a timer it shows up as a
  periodic hitch. Search on events (a scene load, a setting change) and cache the result.

## Not a problem

- Equality and hashing of game objects is by native pointer (trap 6), so `Dictionary<Sprite, …>` and `Array.IndexOf` are fine.
- Delegates converted from the same method on the same object are cached by Il2CppInterop (`DelegateSupport.ConvertDelegate`
  keys on method + target), so repeated `Add(OnTextChanged)` / `Remove(OnTextChanged)` hand back the same IL2CPP delegate.
- Worker threads still need `MainThread.AttachToIl2Cpp()` (trap 21) if anything in them touches Unity or the game, but once their
  math is UMath it runs as plain managed code. (The attach itself is once per job; it wasn't measured separately.)
