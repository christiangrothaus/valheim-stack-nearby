# Stack Nearby

A Valheim BepInEx mod: press a hotkey to do the game's own **"Place stacks"** action on every chest around you, not just the one you have open.

- Items only go into chests that **already contain that item**. Nothing gets put into a chest that doesn't already hold it.
- Only chests within a set **radius** (10 m by default, 30 m at most).
- **Keep list:** hover an item in your inventory and press the toggle key. Items of that type are never deposited, and an orange frame marks them.
- Equipped items and, by default, your hotbar (top row) are never deposited.
- An orange particle stream flows from you to every chest that received items. The more items a chest got, the thicker the stream.
- **Works on servers.** Each chest is filled through Valheim's own stack request, the same one the game sends when you place stacks. Only clients need the mod. Servers and other players can run unmodded.

## Controls

| Action | Default | Config key |
|---|---|---|
| Stack into nearby chests | `H` | `Hotkeys.StackNearbyKey` |
| Toggle "keep" on hovered inventory item | Middle mouse | `Hotkeys.ToggleKeepKey` |

The hotkeys work while you hold other keys, so you can use them while moving. To make them work only when nothing else is held, set `Hotkeys.RequireNoOtherKeys = true`.

## Configuration

`BepInEx/config/com.cgrothaus.stacknearby.cfg` (or in-game with [Configuration Manager](https://thunderstore.io/c/valheim/p/Azumatt/Official_BepInEx_ConfigurationManager/), F1):

| Setting | Default | Description |
|---|---|---|
| `Radius` | 10 | Search radius in meters (1–30) |
| `IncludeCarts` | true | Stack into carts |
| `IncludeShips` | false | Stack into ship storage |
| `SkipHotbar` | true | Never deposit hotbar items when stacking nearby |
| `SkipEquipped` | true | Never deposit equipped items when stacking nearby. If off, they're unequipped and deposited. |
| `ApplyKeepToVanillaStack` | true | The game's own single-chest "Place stacks" also respects the keep list |
| `ShowKeepMarker` | true | Show the marker on kept items |
| `ShowDepositParticles` | true | Show an orange particle stream from you to each chest that received items. More items make a thicker stream. |
| `KeepItems` | *(empty)* | Comma-separated item prefab names (for example `Wood,Stone`). Filled in by the in-game toggle. |

Chests that are skipped: tombstones, dungeon/world loot chests, private chests you don't own, chests inside a ward you can't access, and chests another player has open.

## Building

Requirements: .NET SDK 6+ and Valheim with BepInEx 5 installed.

```sh
dotnet build -c Release
```

The Valheim path defaults to `E:\SteamLibrary\steamapps\common\Valheim`. To use another path, do one of these:
- set the `VALHEIM_DIR` environment variable,
- pass `-p:ValheimDir="C:\path\to\Valheim"`, or
- create `Directory.Build.user.props` (git-ignored) with `<Project><PropertyGroup><ValheimDir>…</ValheimDir></PropertyGroup></Project>`.

The build copies `StackNearby.dll` to `<Valheim>\BepInEx\plugins\StackNearby\`. To turn that off, pass `-p:DeployToGame=false`.

## Releasing

1. Bump the version in `src/StackNearby/Plugin.cs` (`Version`) and `manifest.json` (`version_number`). They must match. Commit and push.
2. On GitHub, go to **Actions → Release → Run workflow**. You can mark the release as a pre-release or a draft.

The workflow downloads the free Valheim dedicated server through SteamCMD and BepInEx from Thunderstore, then builds against them. It creates the tag `v<version>` and a GitHub release with `StackNearby.dll` and `StackNearby-<version>.zip` attached (extract the zip into the Valheim folder). If the tag already exists, the workflow stops with an error.

Game assemblies are publicized at build time with `BepInEx.AssemblyPublicizer.MSBuild`, so the mod can call private game members directly.
