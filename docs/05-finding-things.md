# 5. Finding things in a game you can't decompile

## What the interop assemblies give you

`BepInEx\interop\Assembly-CSharp.dll` has every class, field (as a property), method and enum with BSG's real names, and their
signatures. It has **no game logic**: method bodies are stubs that call `il2cpp_runtime_invoke`.

Il2CppInterop also writes attributes on each method:

- `[CallerCount(n)]`: how many places in native code call it directly. `0` usually means it's reached through a delegate,
  a virtual call or a Unity message, all of which a patch still catches.
- `[InlinedInto(...)]`: the body was compiled into its callers, so **a patch never runs** from those call sites.
  Sometimes it lists the callers (`ConsoleScreen.PullUpConsole` → `PrintUnityLog`); sometimes it's empty.
- `[CachedScanResults(...)]`: internal to the generator.

## Reading logic

1. **The 4.1 Mono `Assembly-CSharp`** (ILSpy/dnSpy). 0.16.9 logic often survives in 1.3.5; names differ only where 4.1 had
   `GClass`/`method_N`/`CG_*` remaps.
2. **The 5.x interop** for current names and signatures. A 4.1 `GClass` can often be identified by finding the 5.x type with
   the same members.
3. **Cpp2IL's disassembly or Ghidra/IDA** on `GameAssembly.dll` for code that's new in 1.3.5. Note the loader deciphers
   `GameAssembly.dll` at load time; I didn't need to go this far.

## The tools (tools/, `dotnet run x.cs -- ...`, `SPT5_PATH` set)

| tool | what it answers |
|---|---|
| `sigs.cs Type[,Type2] [regex]` | members of a type with full signatures, properties, constructors |
| `sigall.cs Type Method` | the same method across all interop assemblies (types outside Assembly-CSharp, e.g. `Diz.Jobs.JobScheduler`) |
| `tagged.cs Type [regex]` | every method with its caller count and INLINED mark |
| `inlined.cs Type Method` | the raw attributes, including what it was inlined into |
| `find.cs <dll> "Type::Method regex" n` | search all types for a member name pattern |
| `paramtype.cs TypeName` | every method taking or returning a type (how I found where `WeatherNode[]` goes in 1.3.5) |
| `retsig2.cs ParamType [ReturnType]` | methods by parameter/return type (how I found an anonymous lambda by its shape) |
| `enumv.cs <dll> Enum` | enum values (e.g. `EIgnoreInputSource`, `EMatchingStage`, `EEnvironmentUIType`) |
| `defaults.cs Type Method` | parameter default values (preserved in the interop) |
| `fullnames.cs list.txt` | do these full type names exist in 5.x? |
| `resolve.cs <dir> targets.json` | for a list of `Type::Method` targets: ok / INLINED / METHOD MISSING / TYPE MISSING |
| `jitcheck` | which interop methods a built plugin can reach have invalid IL |

## Techniques that worked

- **Search by shape, not name.** The profile-icon label in 1.3.5 is a lambda named
  `Method_Internal_String_EMemberCategory_PDM_0`, which isn't a name to hard-code. "The only method in `GameSettingsTab`'s
  nested types taking an `EMemberCategory` and returning `string`" finds it and survives renames.
- **Follow the data.** "Who takes `WeatherNode[]`?" turned up `IWeatherController.SetWeatherNodes` and its two
  implementations after `WeatherController.SetWeatherNodes` disappeared.
- **Unity messages are patch-safe.** If the method you want is inlined, a `Update`/`FixedUpdate`/`LateUpdate` on the same
  object runs before or after it and can't be inlined away (Unity calls it through the method pointer the patch replaces).
- **The game's own logs.** 1.3.5 logs a `MENU LOAD PROFILE` with milestones (`LoadMenuSecondBatchCold_WhenAll`,
  `RunProfile_Main`, `MainMenu_Total`...), which tells you the order of the new loading steps without reading code.
- **SPT's own client plugins** (`BepInEx\plugins\sptushonka\*.dll`) are ordinary .NET assemblies: decompile them to see how SPT
  itself patches 1.3.5 and which helpers it uses.
