# 1. What changed between SPT 4.1 and SPT 5

| | SPT 4.1.x | SPT 5.0 |
|---|---|---|
| EFT client | 0.16.9.40743 | 1.3.5.1.48982 |
| Unity | 2022.3.43f1 | 6000.5.7f1 |
| Scripting backend | Mono (JIT) | **IL2CPP** (native, ahead of time) |
| Mod loader | BepInEx 5.4.23 | BepInEx 6.0.0-be.77 (logs as "BepInXDX"), IL2CPP mode; Il2CppInterop 1.6.19, HarmonyX 2.16.1 |
| Plugin runtime | Mono (.NET Framework 4.x profile) | **CoreCLR, .NET 10.0.16**, hosted by Doorstop 4.6.0 |
| What plugins compile against | `EscapeFromTarkov_Data\Managed\*.dll` | `BepInEx\interop\*.dll` (generated) |
| SPT client library | `spt-common`, `spt-reflection`, ... (`BepInEx\plugins\spt`) | `SPTushonka.Common`, `SPTushonka.Reflection`, ... (`BepInEx\plugins\sptushonka`) |
| Config menu | ConfigurationManager 18.x (`plugins\spt`) | ConfigurationManager 19.0 IL2CPP build (`plugins\sptushonka\ConfigurationManager`) |
| Server | .NET 10 C# (`SPT_Runtime`) | .NET 10 C# (`SPT_Runtime`), same codebase family |

The SPT 5 column is the bleeding-edge drop of 2026-12-10 (server `a35a2cb`, SPTushonka `d0cce39`). The docs were first
written on the 2026-12-03 build (BepInEx be.65, Il2CppInterop 1.6.8, .NET 10.0.12). Two drops came after it, on
2026-12-09 and 2026-12-10. EFT and Unity didn't change in either. After each one, all twelve ports rebuilt with no source
changes and loaded without errors, and the SPTushonka mod API stayed the same.

## The install

An SPT 5 install is the **live 1.3.5 client, unchanged**, with SPT 5 laid over it. The SPT launcher then patches two files on
first start (keeping the originals as `.spt-bak`):

- `GameAssembly.dll`: the game's compiled code (it replaces `Managed\Assembly-CSharp.dll`, which no longer exists)
- `EscapeFromTarkov_Data\il2cpp_data\Metadata\global-metadata.dat`: names and types for that code

The loader is "Single Player Tushonka": a `version.dll` proxy plus Doorstop's `winhttp.dll`. Its log is
`tushonka.log` in the game folder. Strings in the loader, and its log, show it deciphers `GameAssembly.dll` at load time
(`sptushonka: GameAssembly .text entropy 6.37, decrypted`), hooks a few Unity imports, and hands off to Doorstop,
which starts CoreCLR from the install's `dotnet\` folder and runs `BepInEx\core\BepInEx.Unity.IL2CPP.dll`.

**Installer trap.** One community installer (for 4.1) copies the live client and **downgrades** it 48982 → 40743.
Laying SPT 5 on top of that gives a 0.16.9 Mono game with an SPT 5 launcher, and the launcher fails with
`Could not find file '...\GameAssembly.dll'`. If your SPT 5 folder has `EscapeFromTarkov_Data\Managed\Assembly-CSharp.dll`
and no `GameAssembly.dll`, that's what happened. Start again from a copy of the live client.

## The first launch

BepInEx 6 builds the interop assemblies on the first launch (and again after any game or BepInEx update):

1. Cpp2IL reads `GameAssembly.dll` + `global-metadata.dat` and writes "dummy" assemblies (types and signatures, no code).
2. Il2CppInterop turns those into **interop assemblies** in `BepInEx\interop`. These are real .NET assemblies whose
   methods call into the native game through `il2cpp_runtime_invoke`.

On the reference machine this took about 25 s on be.65 and produced 188 assemblies. On be.77, Cpp2IL took 9.5 s and the
generator produced 185. `Assembly-CSharp.dll` was 66 MB with 18,556 types on both.
The generator also reported: `21013 methods marked as inlined into named functions and 22330 small methods as never
called directly`. Those marks matter a great deal; see [05-finding-things.md](05-finding-things.md).

Logs: `BepInEx\LogOutput.log` (plugins, interop generation, Unity log lines), `BepInEx\ErrorLog.log`,
`tushonka.log` (loader), and the usual `Player.log` in `%USERPROFILE%\AppData\LocalLow\Battlestate Games\EscapeFromTarkov`.

## What that means for a mod

- **Names are real.** 1.3.5's metadata isn't obfuscated, so `EFT.Player._characterController`,
  `TarkovApplication.StartMenuFirstBatchNetworkLoad` and the rest come through by name. The 4.1 remap
  (`GClass`, `method_54`, `CG_Awake`) is gone, and code that resolved things by string only because the Mono assembly
  on disk might be the unpatched one can now just use the types.
- **There are no method bodies.** You can't decompile game logic from the interop. For logic, read 4.1's Mono
  `Assembly-CSharp`; much of 0.16.9's logic carries over, though not all (see [07](07-eft-1.3.5-api-changes.md)). For
  new code there's Cpp2IL's disassembly or Ghidra/IDA on `GameAssembly.dll`.
- **No game-IL rewriting.** Preloader patchers that edit `Assembly-CSharp` (adding enum values, changing method
  bodies) have nothing to edit. Transpilers likewise: there is no IL.
- **No hot reload.** The BepInEx 5 ScriptEngine approach doesn't apply, and IL2CPP can't unload injected classes.
  Every test is a restart.
- **Your code runs on CoreCLR, not Mono**, so modern .NET 10 APIs are available in the plugin itself. Game objects
  are reached through interop wrappers, which is where the traps are.
