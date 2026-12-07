# 6. Server mods

The 5.x server is the same .NET 10 C# codebase family as 4.1 (`SPT_Runtime\SPTarkov.Server.Core.dll` and friends). Of 13
server projects, 11 recompiled against 5.0 with no source change. Three catches:

## 1. Build against the install, not NuGet

The `SPTarkov.*` NuGet packages (and the community `SPTushonka.Server.Core` package) were still **4.1.x**. A project that
references them builds fine and runs against 4.1's API: it proves nothing about 5.x. Two of my projects looked "compatible"
for that reason and weren't.

Reference the install instead:
```xml
<PropertyGroup>
  <SPTPath Condition="'$(SPTPath)' == ''">$(SPT_PATH)</SPTPath>
  <SPTRuntimePath>$(SPTPath.TrimEnd('\'))\SPT_Runtime</SPTRuntimePath>
</PropertyGroup>
<ItemGroup>
  <Reference Include="SPTarkov.Server.Core"><HintPath>$(SPTRuntimePath)\SPTarkov.Server.Core.dll</HintPath><Private>false</Private></Reference>
  <Reference Include="SPTarkov.Common"><HintPath>$(SPTRuntimePath)\SPTarkov.Common.dll</HintPath><Private>false</Private></Reference>
  <Reference Include="SPTarkov.DI"><HintPath>$(SPTRuntimePath)\SPTarkov.DI.dll</HintPath><Private>false</Private></Reference>
  <Reference Include="SPTarkov.Reflection"><HintPath>$(SPTRuntimePath)\SPTarkov.Reflection.dll</HintPath><Private>false</Private></Reference>
  <Reference Include="SemanticVersioning"><HintPath>$(SPTRuntimePath)\SemanticVersioning.dll</HintPath><Private>false</Private></Reference>
</ItemGroup>
```
Add `SPTarkov.Server.Web`, `0Harmony`, `Spectre.Console` as your code needs them. Test projects that build real server objects
need the same references with `Private="true"` (plus `FastCloner`, `ZLinq`), since the test host has no server around it.

## 2. The version range

```csharp
public SemanticVersioning.Range SptVersion { get; init; } = new("~5.0.0");
```
The loader compares against the plain version `5.0.0` (`ProgramStatics.SptVersion`), so a bleeding-edge build that reports
`5.0.0-BLEEDINGEDGEMODS+...` still satisfies `~5.0.0`. Confirmed: the server log shows
`Mod: ... version: 2.0.0 (... targets SPT: ~5.0.0) ... loaded`.

## 3. API changes found

- **`Item.Location` is `ItemLocationOrIndex?`**, a C# union (`[Union]`, preview language feature) of `ItemLocation` (grid
  position) or `int` (cartridge index in a magazine). 4.1 held a raw `JsonElement` until parsed. Without preview C#:
  ```csharp
  ItemLocation grid = item.Location?.Value as ItemLocation;
  item.Location = new ItemLocationOrIndex(grid);
  ```
  `switch`/pattern-matching on the union type itself needs `<LangVersion>preview</LangVersion>`. A `JsonSerializer` without
  SPT's options can't read `"r": "Vertical"`; that's only relevant in tests.
- **`InraidCallbacks.SaveProgress` is gone** (the in-raid scav save route). Not chased further.
- Everything else these mods used was unchanged: `MatchCallbacks.StartLocalRaidAsync`/`EndLocalRaidAsync`,
  `LauncherV2Controller`, `ProfileCallbacks.RegenerateScav`, `ItemEventCallbacks.HandleEvents`, `DataCallbacks`,
  `InventoryHelper.GetPlayerStashSize`, `HttpResponseUtil.GetStreamedBody`, `RepeatableQuestController`, `PrestigeCallbacks`.

## Database

1.3.5's database is bigger. Examples: 35 dogtag customizations (4.1 had 11: the story-ending, prestige 5/6, `_pve` and
BlackDivision tags are native now), and the stash templates and hideout stash ladder were unchanged. If your mod targets
data by ID, check it against `SPT_Runtime\SPT_Data\database` (Ultrawide Stash has a script that does this).

## Client ↔ server

Routes are unchanged. The client side is `SPTushonka.Common.Http.RequestHandler` (`PostJson`, `GetJson`, async variants).
Parse replies with `System.Text.Json` on the client (trap 26).
