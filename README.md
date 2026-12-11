# SPTStudy: modding SPT 5.x (IL2CPP)

Notes, tools and templates from porting a dozen SPT 4.1 mods (client and server) to SPT 5.0, the first
SPT on EFT 1.3.5. EFT 1.3.5 runs on Unity 6 with IL2CPP instead of Mono. This is the archive I wish I had
on day one: what changed, what breaks and how to find out before your users do.

> **Status (December 2026).** Everything here was worked out against **SPT 5.0.0 (bleeding edge,
> 2026-12-03) on EFT 1.3.5.1.48982, Unity 6000.5.7f1, BepInEx 6.0.0-be.65 ("BepInXDX") on .NET 10.0.12**.
> It has been rechecked on the **2026-12-10 drop (BepInEx be.77, Il2CppInterop 1.6.19, .NET 10.0.16; same EFT
> and Unity)**: every port rebuilds unchanged and loads without errors. Traps 39–42 come from a later port,
> an animation mod (Smoker), and were all seen in game. The ports build, their tests pass and their patch targets check out against the generated interop
> assemblies. Three of the twelve (Ultrawide Stash, Better BepInEx, CLASSIFIED) were confirmed working in game;
> the crashes and the bugs found in testing are written up in [docs/04](docs/04-il2cpp-traps.md) and
> [docs/09](docs/09-case-studies.md). Where something is inferred rather than observed, it says so, and
> [docs/10](docs/10-open-questions.md) lists what's still unverified.

## Start here

| | |
|---|---|
| [docs/01-what-changed.md](docs/01-what-changed.md) | 4.1 vs 5.x: IL2CPP, BepInEx 6, CoreCLR, the install, the interop assemblies |
| [docs/02-setup.md](docs/02-setup.md) | A working SPT 5 install, the project template, building |
| [docs/03-porting-checklist.md](docs/03-porting-checklist.md) | The order to port a client mod in, step by step |
| [docs/04-il2cpp-traps.md](docs/04-il2cpp-traps.md) | **The bugs that compile.** Read this one even if you read nothing else |
| [docs/05-finding-things.md](docs/05-finding-things.md) | Real names, inlined methods, signatures, reading game logic you can't decompile |
| [docs/06-server-mods.md](docs/06-server-mods.md) | Server mods: mostly a recompile, with three catches |
| [docs/07-eft-1.3.5-api-changes.md](docs/07-eft-1.3.5-api-changes.md) | Concrete game API changes hit while porting (weather, input, loading, UI...) |
| [docs/08-assets-ui-imgui.md](docs/08-assets-ui-imgui.md) | Textures and sprites the mod makes, IMGUI, UGUI, Unity 6 asset files |
| [docs/09-case-studies.md](docs/09-case-studies.md) | Twelve real ports and what each one needed |
| [docs/10-open-questions.md](docs/10-open-questions.md) | Unverified assumptions and things to check in game |
| [docs/11-performance.md](docs/11-performance.md) | What crossing into native code costs, how to find it, and what fixed it |
| [tools/](tools/README.md) | Scripts that do the mechanical part and checkers that catch the silent bugs |
| [templates/](templates/README.md) | Client `.csproj`, IL2CPP helper classes |

## The short version

- **Client mods are BepInEx 6 IL2CPP plugins on .NET 10.** `BaseUnityPlugin` becomes `BasePlugin`, and `Awake` becomes
  `Load`. Unity callbacks move to a small injected `MonoBehaviour`. You compile against the
  **interop assemblies** BepInEx generates in `BepInEx\interop` on the first launch, not `Managed\`.
- **The game keeps its real names.** There are no `GClass1234` names in 1.3.5: classes, fields and methods have BSG's names, so
  far more of your code is checked by the compiler than on 4.1.
- **You can't read game logic any more.** The interop assemblies are signatures over native code. Read the 4.1
  `Assembly-CSharp` for logic, and use the 5.x interop for names and signatures.
- **About 21,000 methods are inlined.** A Harmony patch on them never fires. The generator marks them with `[InlinedInto]`,
  so check before you patch.
- **Many IL2CPP bugs compile cleanly.** C# arrays you pass in get copied, private fields became properties, the game's
  collections aren't C# collections, and names written as strings (`TypeByName`, `AccessTools.Field`, `"_field"`)
  are invisible to the compiler. [docs/04](docs/04-il2cpp-traps.md) lists 42 of them with fixes.
- **Unity math is slow now.** Every `Mathf` call, `Vector`/`Color` operator, even `Vector2.zero`, is a native call with a boxed
  result. One loading screen's per-frame cost went up about 5x with unchanged code. `tools/managedmath` rewrites the math to
  managed copies, verified by the compiler.
- **Some things that were harmless on Mono crash the game.** Unity calls from a worker thread, an exception escaping a Unity
  override, and a few generated interop wrappers with invalid IL all kill the process, often without a log line.
  [docs/04](docs/04-il2cpp-traps.md) covers each one and how to triage a crash dump; `tools/jitcheck` finds the broken
  wrappers before you launch.
- **Server mods are still .NET 10 C#.** Most recompile unchanged, but build them against the install's
  `SPT_Runtime\*.dll`: the NuGet packages are still 4.1 and will make a 4.1 build look like a 5.0 one.

## Layout

```
docs/        the write-ups, in reading order
tools/       port scripts (Python) and checkers (C# file-based apps, `dotnet run x.cs`)
templates/   Client.csproj and helper classes to drop into a mod
```

The tools read your install from the `SPT5_PATH` environment variable (an SPT 5 folder that has been launched
once, so `BepInEx\interop` exists). They need the .NET 10 SDK and Python 3.

No game, SPT or BepInEx code is included. Everything here is my own write-up or tooling, with links to the
public sources it relies on.
