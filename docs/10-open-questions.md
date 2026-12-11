# 10. Open questions

Things that are assumed, inferred or simply not run yet. If you confirm or refute one, that's worth a PR.

## Not yet seen in game

- **Forecaster applying weather in raid.** The seed and the radar draw are fixed, and a raid ran without errors, but the
  weather replacement is only logged with "Log weather details" on, so whether `IWeatherController.SetWeatherNodes` on 1.3.5
  gives the same result as 4.1's `WeatherController` is still unconfirmed.
- **Blizzard.** 1.3.5 has no snow `StormFactor`. Is there a new switch for heavy snow, or is it gone?
- **Loading-screen step mapping** (ACCESS GRANTED, CLASSIFIED). The steps were mapped from 1.3.5's `MENU LOAD PROFILE` milestones
  and `EMatchingStage`. The order and timing match the log, but whether every stage fires in every raid type (scav, transit,
  offline coop) is unknown.
- **Inventory Walker's input source.** It lifts only the `Common` ignore source. Whether every inventory-type screen uses
  `Common` (and nothing else sets it while you'd want to stay locked) isn't verified.
- **Better BepInEx closing on Esc.** `InputManager.DispatchInput` is inlined, so the menu swallows Esc from
  `InputManager.Update`/`FixedUpdate`. It works for the window, but whether every game screen respects it is unchecked.
- **Name Plate's console hook.** `ConsoleScreen.SetVisible` instead of the inlined `PullUpConsole`. It's the obvious caller, but
  unrun.

- **How much managedmath gives back (trap 28).** The rewrite removed ~2,900 native math call sites from the ports; whether
  CLASSIFIED's terminal returns from 3.8 to its 4.1 cost of ~0.8 ms/frame hasn't been measured yet. Other interop costs
  (setting `TMP_Text.text`, transform reads) remain and may account for part of it.

- **Patching a neighbour instead of an inlined target (trap 32)** assumes 1.3.5 calls them in 4.1's order. For `Player`'s
  IK it partly held: `AdjustElbows` still runs inside `VisualPass` every frame, but the arm solve moved to a batch after it
  (trap 39).
- **An injected subclass of a game class** (`SimpleBuffDescription` with its virtual getters overridden, added to the game's
  own list of effect lines). Il2CppInterop supports overriding virtual methods in injected classes; this one is unrun.
- **Whether the loader's icall table can be completed.** EFT's engine has no plain icall names (trap 36). Unity generates its
  icall registration in a fixed order per module; if the obfuscation kept that order, pairing a stock 6000.5.7f1 player's
  registration tables with EFT's by position would name every icall. Unverified; the 544 names the loader already knows
  would show whether the order holds. *Since SPTushonka `543eed0`* the loader resolves through the game's own resolver and
  more names answer (40 of one mod's 54, trap 36), so this matters less. Why the remaining 14 don't is unknown.

## Seen in game since

- A 2022.3 AssetBundle (clips, materials, the built-in Standard and Legacy Particles shaders) loads in the 1.3.5 client and
  its shaders run as built; no fallback was needed.
- A generic method's patch (trap 34) fires.
- Calling an engine function through `ResolveICall` and a pointer to a module struct (trap 30) runs without errors in game:
  the `ParticleSystem/MainModule` setters, called this way (trap 41).

## Inferences

- **Why `OnPopulateMesh` crashed (trap 23).** The stack shows our override calling `VertexHelper.Clear` on something that
  failed; the explanation (the legacy `OnPopulateMesh(Mesh)` overload dispatching into an injected override) fits the stack,
  but wasn't proven. `UpdateGeometry` avoids the question.
- **Which interop wrappers are broken (trap 27).** `jitcheck` finds methods whose IL doesn't compile. A wrapper can compile and
  still marshal wrongly; that kind of bug only shows in game.
- **`[CallerCount(0)]`** doesn't mean dead code (delegates, virtual calls, Unity messages), and a non-zero count with no
  `[InlinedInto]` still doesn't guarantee every call site goes through the patched pointer.

## Not explored

- The game's own `GameAssembly.dll` code (Ghidra/IDA). Everything here was solved with interop signatures, the 4.1 code and logs.
- `InraidCallbacks.SaveProgress`'s replacement, if any.
- Performance. IL2CPP calls from managed code cost an interop transition each; none of these mods were profiled on 5.x.
- Fika/multiplayer on SPT 5.
- Whether bleeding-edge builds of SPT 5 will rename `SPTushonka.*` before release. If they do, trap 20 again.
