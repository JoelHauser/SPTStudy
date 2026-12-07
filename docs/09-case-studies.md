# 9. Case studies: twelve ports

The mods, roughly from simplest to hardest. "In game" means a player ran it on SPT 5.0 at the time of writing. Everything else
builds, passes its tests, and has every patch target checked against the 1.3.5 interop, and nothing more.

| mod | kind | 4.1 → 5.0 | in game |
|---|---|---|---|
| Unlock All Dogtags | server | 1.1.0 → 2.0.0 | not yet |
| Realistic Insurance | server + small client | 0.2.x → 0.3.0 | not yet |
| Inventory Walker | client | 0.3.0 → 0.4.0 | not yet |
| Healthy Inventory | client | 1.0.0 → 2.0.0 | not yet |
| Plate Durability | client | 1.0.0 → 2.0.0 | not yet |
| Cabinet Looter | client | 1.0.x → 2.0.0 | not yet |
| Better BepInEx | client (IMGUI) | 1.0.x → 2.0.0 | **works** |
| Ultrawide Stash | server + client | 1.1.x → 2.0.0 | **works** (after two fixes) |
| CLASSIFIED | client (loading screen) | 0.1.x → 2.0.0 | **works** (after the crash fixes) |
| ACCESS GRANTED | client (loading screen) | 1.0.0 → 2.0.0 | crash fixed, retest pending |
| Forecaster | server + client | 1.1.0 → 2.0.0 | seed and mesh fixed, retest pending |
| Name Plate | server + client + editor tool | 1.2.x → 2.0.0 | not yet |

## Unlock All Dogtags (server only)

Recompiled unchanged once it referenced `SPT_Runtime`. Only the comments changed: on 4.1 the story-ending and
prestige 5/6 tags came from a content-backport mod; 1.3.5 ships them (35 dogtag customizations, 4.1 had 11).

## Realistic Insurance

The server recompiled. The small client plugin had one IL2CPP bug: LINQ straight over a game enumerable (trap 5).

## Inventory Walker

Lets you walk with the inventory open. 4.1's ignore-input bool is gone. In 1.3.5 the lock is
`GamePlayerOwner._ignoreInputSource` (`EIgnoreInputSource`), and the mod lifts only a screen's lock (`Common`), never the
tutorial's. A game `Action` callback needed the `(System.Action)` lambda conversion (trap 14). Identity checks between game
objects kept working because equality is by native pointer (trap 6).

## Healthy Inventory, Plate Durability

Both were UI placement mods, and both hit trap 3: `GetWorldCorners` into a C# array silently returned zeros, so everything
would have been placed at the screen origin. Plate Durability also used Harmony `___field` injection (trap 16); 1.3.5 named
the tooltip types it needed, so it uses them directly. Its first game run showed the detailed tooltip patch failing with an
ambiguous match: `MultiLineTooltip.Show` and the base class's `Tooltip.Show` (see [07](07-eft-1.3.5-api-changes.md)).
Healthy Inventory's in-raid layout check passed on the first run.

## Cabinet Looter

1.3.5 added a parameter to `ItemUiContext.Configure` and removed one from `SimpleStashPanel.Show`; overloads are picked by
parameter name now (trap 1). It also had corner buffers (trap 3) and an interface `as` (trap 4).

## Better BepInEx (F12 menu replacement)

An IMGUI window. Two problems:

- **It didn't load at all.** `Config.Bind<Color>` throws on BepInEx 6 (trap 24), and a throw in `Load` kills the plugin.
  The fix was a `TomlTypeConverter` for `Color`.
- `GUI.WindowFunction` delegates are cached in fields (see [08](08-assets-ui-imgui.md)).

## Ultrawide Stash (server + client)

The one that taught the most, because the first build "worked" and didn't:

1. The server had been built against the 4.1 NuGet packages (trap 18). Against `SPT_Runtime` it needed the
   `ItemLocationOrIndex` change, and its tests needed updating too (291 tests and 19 database checks pass).
2. The client looked up `SPT.Common.Http.RequestHandler` by name: wrong namespace on 5.x. Even with the right name,
   `TypeByName` failed because the plugin loads before SPT's. Fixed by referencing the type directly (trap 20).
3. `SimpleStashPanel.Show` lost `inRaid`; `TraderDealScreen.Show` gained two parameters.
4. An `ItemFactory` constructor patch caught the interop's `IntPtr` constructor too; now it patches only the game's.
5. Untyped reflection over game collections (`as IDictionary`, `as Array`) returned null and was replaced by typed code.

## CLASSIFIED and ACCESS GRANTED (loading-screen overlays)

Sister mods with a lot of shared code: animated UGUI overlays, a custom `Graphic`, background texture work.

- **Crash 1:** `0x80000003` in `GameAssembly.dll`, no log. Worker threads built textures with `Color32`/`Mathf`, which are native
  calls on IL2CPP (trap 21). Fixed with `MainThread.AttachToIl2Cpp()` in every worker.
- **Crash 2:** `0xc0000005` in `coreclr.dll`, an `ExecutionEngineException` from `Shape.OnPopulateMesh` → `VertexHelper.Clear`
  (trap 23). `OnPopulateMesh` was replaced by `UpdateGeometry` + `canvasRenderer.SetMesh`, and every override got try/catch.
  714 struct constructors became object initializers (trap 22).
- **Crash 3:** `InvalidProgramException` from `Mesh.SetVertices` (trap 27). Fixed with the property setters. This is the bug that
  produced `tools/jitcheck`.
- Load-progress hooks moved: the raid load reports an `EMatchingStage`, `MatchmakerTimeHasCome.Show` takes a controller,
  `PrepareGameJob` is inlined (patch `PrepareGame`).

CLASSIFIED was confirmed working after these fixes; ACCESS GRANTED shares them and awaits a retest.

## Forecaster (weather radar)

- 1.3.5 made `WeatherController` an interface with two implementations, and `SetWeatherNodes` takes an IL2CPP array.
- The snow `StormFactor` is gone; blizzard has no visual effect on 5.x.
- `Camera.onPreCull` subscription through `Delegate.Combine/Remove` (trap 14).
- The radar texture is built on worker threads (trap 21) and drawn with a mesh (trap 27).
- **Broken in the first test:** the weather seed came from the server reply through the game's Newtonsoft
  `Value<int>()`, which threw at runtime (trap 26). Replaced with `System.Text.Json`.

## Name Plate (profile icon / name plate customizer)

- Hooks moved: `ChatSpecialIcon.Show` and `PlayerNamePanel.Set` gained `EGameMode` (and an account level), the settings
  label is a lambda found by shape, `ConsoleScreen.PullUpConsole` is inlined (hook `SetVisible`), and the stats window's
  `Show` has 11 parameters.
- The client's settings file is parsed with `System.Text.Json`, configured to be as lenient as Newtonsoft was.
- **Found in the first game run:** sharing was off. It still looked up `SPT.Common.Http.RequestHandler` by name, the exact bug
  already fixed in Ultrawide Stash (trap 20). One warning line was the only sign.
- The **editor tool** extracts the game's icons with AssetsTools.NET, which can't read Unity 6000.5 `Sprite`/`SpriteAtlas` out of
  the box, and most icons are atlas-packed. See [08](08-assets-ui-imgui.md). After the fix it extracts all 1,775 sprites.

## The review pass (after the first game runs)

Once the ports ran, a review of all twelve for bugs and performance found:

| mod | found | fixed by |
|---|---|---|
| all ten client mods | ~2,900 Unity math call sites, each native and boxed (trap 28); CLASSIFIED's terminal 0.8 → 3.8 ms/frame vs 4.1 | `tools/managedmath` → 20 left, all rare paths |
| CLASSIFIED | hologram uploaded a 16,384-slot vertex buffer on every rebuild | buffers start at 1,024 and grow ([11](11-performance.md)) |
| Name Plate | animated names: new wrappers per letter per frame, a native string copy per frame (trap 29) | reads hoisted, text compared after `TEXT_CHANGED` only |
| Healthy Inventory | 27 game-shape tests silently not running (they read 4.1's `Managed` folder) | ported to the interop; 147/147 pass (trap 18) |
| Realistic Insurance | five server patch targets looked up by name | checked against SPT 5's server: all present, argument names match |

Checked and fine: worker threads all attach before touching Unity; no scene searches per frame; Better BepInEx enables its
`OnGUI` host only while open; Name Plate's `TEXT_CHANGED` unsubscribe finds its delegate (trap 14); `jitcheck` clean.

## Patterns

- Every client mod needed the plugin/runner split and component registration; the small ones needed little more than that
  and the mechanical rewrites.
- Every crash was in the loading-screen mods, the ones doing texture/mesh work and threading. If your mod does neither, the
  likely failures are silent ones: hooks that never fire, zeros, nulls.
- Every "it doesn't work" in testing came from something the compiler couldn't see: a name in a string, a config type,
  the game's Newtonsoft.
