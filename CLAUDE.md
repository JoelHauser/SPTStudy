# SPTStudy

A public archive on modding SPT 5.x (EFT 1.3.5, Unity 6, IL2CPP), written while porting twelve SPT 4.1 mods. Docs, port
scripts, checkers and templates. Not a mod: nothing here is built into a release.

## Layout

- `docs/01`–`11`: the write-ups in reading order. `04-il2cpp-traps.md` numbers the traps (currently 42); other docs and the
  tools refer to them by number, so append new traps, never renumber.
- `tools/`: Python port scripts (rewrite source in place) and C# checkers (file-based apps, `dotnet run x.cs -- ...`), plus two
  projects: `jitcheck/` (invalid interop IL) and `managedmath/` (Roslyn rewriter, Unity math → `templates/UMath.cs`).
- `templates/`: `Client.csproj` and helper classes. `.cs` templates use `namespace @NAMESPACE@`; the scripts fill it in.

## Rules

- **Public repo.** No personal paths, names, emails or install locations in files. Tools read the install from the
  `SPT5_PATH` env var; examples use `C:\SPT5`. Scan before every push:
  `Select-String` over all files for drive paths, user names and the email.
- **No game, SPT or BepInEx code.** Decompiled or interop-generated code stays out; describe behaviour and link sources instead.
- **Observed vs inferred.** Say which. Anything not run in game goes in `docs/10-open-questions.md` until it has been, then
  move it into the doc it belongs to with what was seen.
- Keep the README index and the "short version" in step with the docs (trap count, new docs).
- Tool changes: update `tools/README.md` (usage line) in the same commit. A new template goes in `templates/README.md`.
- Commit messages end with the Co-Authored-By line; push to `main`.

## Working on the tools

- Checkers need `SPT5_PATH` pointing at an SPT 5 install that has been launched once (`BepInEx\interop` exists), the .NET 10
  SDK, and Python 3.
- `dotnet run --project tools/managedmath -c Release -- <csproj> <Namespace> [--write]` verifies its own rewrite (compile +
  binding check); never write a result that reports errors or mismatches.
- In PowerShell, don't pipe a tool that writes files at the end into `Select-Object -First N`: it kills the process early.
- `bin/` and `obj/` are ignored; don't commit build output.

## Current state (2026-12-10)

- **Docs describe:** first written on SPT 5.0.0 as of 2026-12-03 (be.65, .NET 10.0.12); the README status and the
  `docs/01-what-changed.md` table now give the 2026-12-10 drop (be.77, Il2CppInterop 1.6.19, .NET 10.0.16).
- **Since run in game:** two bleeding-edge drops. 2026-12-09: be.75, Il2CppInterop 1.6.18. 2026-12-10: server 5.0.0 a35a2cb,
  SPTushonka d0cce39, be.77, Il2CppInterop 1.6.19, HarmonyX 2.16.1, Doorstop 4.6.0, .NET 10.0.16. EFT 1.3.5.48982 and Unity
  6000.5.7f1 did not change. Each update rebuilds `BepInEx\interop` on its first launch (Cpp2IL ~10 s). All twelve ports
  rebuild with no source changes and load without errors. The SPTushonka mod API is unchanged, except a refactor of
  `MainThread.TryEnqueue`.
- **Server changes since 2026-12-03** (public API diff; observed): mod content saved when a mod is removed and restored when
  it returns (`DisabledModdedContent`), loose ammo stacks in bot generation, shared trader assort unlocks, a `quest` chat
  command, `LocationConfig.RolledBossWaves`, and four 5.0 profile migrations (`ConvertLegacyProgress`,
  `ClearUnearnedQuestFlags`, `AddMissingTutorialFlag`, `AddMissingProfileFields`). Nine constructors and methods changed
  signature; they matter only to code that constructs services instead of injecting them. The release server writes no log
  files (only `sptLogger.Development.json` ships), so its output is console-only.
- **Done 2026-12-10:** version lines; traps 39–42 from the Smoker port (arm IK batch, throwing wrapper constructor, `+`
  vs `/` icall names, `ResolveICall` stubs), with dated updates on traps 30, 32 and 36 and docs/10.
- **TODO, tools:** `icallcheck.cs` reads `tushonka.log`. Since loader 543eed0 that log lists only names already asked for,
  and "answered from a table" does not prove the call works. So icallcheck now reports false "missing" results. Its limit
  is documented in trap 36 and `tools/README.md`. Rework it around `il2cpp_resolve_icall(name) != 0`, which needs a
  runtime probe (a tiny plugin that checks a name list and logs the result), before quoting its numbers again.

## Where the evidence lives

The ports themselves are separate repos (branch `spt-5.0`, not part of this archive). Numbers quoted in the docs (e.g.
CLASSIFIED's 0.8 → 3.8 ms/frame, ~2,900 math call sites) come from those ports' game logs and tool runs; update the docs when a
new run changes them.
