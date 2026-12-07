# SPTStudy

A public archive on modding SPT 5.x (EFT 1.3.5, Unity 6, IL2CPP), written while porting twelve SPT 4.1 mods. Docs, port
scripts, checkers and templates. Not a mod: nothing here is built into a release.

## Layout

- `docs/01`–`11`: the write-ups in reading order. `04-il2cpp-traps.md` numbers the traps (currently 38); other docs and the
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

## Where the evidence lives

The ports themselves are separate repos (branch `spt-5.0`, not part of this archive). Numbers quoted in the docs (e.g.
CLASSIFIED's 0.8 → 3.8 ms/frame, ~2,900 math call sites) come from those ports' game logs and tool runs; update the docs when a
new run changes them.
