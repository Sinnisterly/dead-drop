# Dead Drop

A mod menu for **Escape From Duckov**, by Loathe. It's a single `version.dll` that goes in the game folder. You don't need a mod loader.

Built for game version 2.3.30. If a game update breaks a feature, only that feature turns off. The menu and the log say why.

## Features

| Tab | What it has |
| --- | --- |
| Home | Last raid, last backup, what's on, favorites, presets and undo |
| Player | Health, stamina, movement, stealth, flight, effects and camera |
| Combat | Weapons, aim, bullets and the gun lab |
| Teammates | Recruit units and give them commands |
| ESP | People, loot, places and radar |
| Loot scout | Find containers and change loot amounts |
| Travel | Teleports, exits, locked doors and destinations |
| Raids | Raid reports, trends and lost gear |
| Items | Item catalog, full warehouse access and saved kits |
| Shops | Open any known shop, and change its goods |
| Planner | What you still need for quests, buildings and perks |
| Progress | Level, money, quests, talents and recipes |
| Base | Buildings, skill trees, crafting, garden and miner |
| World | Time, weather, raid, vehicles and fishing |
| Units | Change, control and spawn units |
| Difficulty | Damage, enemies and rules |
| Saves | Save backups with names and locks |
| Hotkeys | Set a key for almost anything in the menu |
| Settings | Menu options, language and loaded mods |

### Co-op

Features work in solo, or for the host in co-op. They're off for guests. World changes affect what everyone sees, so the menu warns you first. Nothing targets or hurts other players.

## Install

1. Close the game.
2. Copy `version.dll` to the game folder, next to `Duckov.exe`. The `.pdb` files are optional. They add details to error reports.
3. Start the game. Press **F8** for the menu and **F7** for the quick panel. You can change both keys.

To remove it, close the game and delete `version.dll`.

Settings, logs, backups and kits are saved in the game folder. If Dead Drop can't write there, they go in `%AppData%\DeadDrop`. The loader's own messages are only logged in the game folder.

## Build

You need:
- Windows and a copy of the game
- The [.NET SDK](https://dotnet.microsoft.com/download), version 8 or newer
- [Visual Studio](https://visualstudio.microsoft.com/downloads/) 2022 (17.4) or newer, or its Build Tools, with **Desktop development with C++**. Keep its CMake tools checked.
- Internet for the first build, to download Harmony

In PowerShell, open this folder and run:

```powershell
.\build.ps1 -GamePath "D:\SteamLibrary\steamapps\common\Escape from Duckov"
```

Change the path to your game folder. You don't need `-GamePath` if the game is in Steam's default folder. You can also set a `GamePath` environment variable, or change the path in `DeadDrop.csproj`.

If Windows blocks the script, run it this way:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -GamePath "D:\SteamLibrary\steamapps\common\Escape from Duckov"
```

The finished files go in `out`:
- `version.dll`: the whole mod, and the only file you need
- `version.pdb`: debug info for the loader
- `DeadDrop.pdb`: debug info for the C# code

The loader is built in a temporary folder in `C:\ProgramData`. This keeps your Windows username out of the PDB. The folder is deleted afterward.

## How it works

1. The game loads `version.dll`, which passes the normal calls to the real Windows file.
2. The loader waits for the game to be ready, then loads the C# code stored inside it.
3. Dead Drop finds each part of the game it needs by name, with no fixed addresses.
4. It uses another mod's copy of Harmony if one is loaded. If not, it uses its own.

| Folder | What's in it |
| --- | --- |
| `loader` | The C code for `version.dll` |
| `src/DeadDrop/Core` | Settings, hotkeys, logs, language and backup files |
| `src/DeadDrop/Game` | Features and game hooks |
| `src/DeadDrop/UI` | The menu, its pages and the overlays |
| `src/DeadDrop/Locales` | English text |
| `assets` | Tab icons and the logo |

## Change it

**Add a switch or slider:**
1. List the game members it uses in `Game/Targets.cs`.
2. Create it with `Tweaks.Toggle` or `Tweaks.Range` in a feature file. This also adds its hotkeys and saves its value. Use `world: true` if it changes what co-op guests see. If you make a new feature file, call its `Init` in `Host.cs`. If it has hooks, add its `Patch` there too.
3. Add its name (`f.<id>`) and description (`f.<id>.d`) to `Locales/en.json`.
4. Show it on a page with `FeatureRows.Switch` or `FeatureRows.Slider`.

`Game/StealthFeatures.cs` is a good example. `UI/PlayerPage.cs` puts it in the menu.

**Add or move a page:** change the list in `UI/Pages.cs`. New tabs and pages also need names in `en.json` (`tab.<id>` and `part.<tab>.<page>`).

**Add a translation:** in Settings, click **Export English**. Copy the new `Locales\en.json` and name it after your language, like `de.json`. Translate the text on the right side of each line, then pick the language in Settings. Anything missing stays in English.

## Disclaimer

Dead Drop is an unofficial fan project. It isn't affiliated with or endorsed by the game's developer, its publisher or Unity.

Escape From Duckov, the Unity engine, and their code, art and trademarks belong to their owners. Dead Drop doesn't claim ownership of any of them. This repo doesn't include any game or engine files. You need your own copy of the game, and Dead Drop's license doesn't cover the game or engine.

## Credits

- [Harmony](https://github.com/pardeike/Harmony) by Andreas Pardeike, under the MIT License

## License

Copyright (C) 2026 Loathe. Dead Drop is licensed under the GNU General Public License v3.0. See [LICENSE](LICENSE).
