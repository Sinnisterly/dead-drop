# Dead Drop

Drop-in mod menu for Escape From Duckov. Put one file (`version.dll`) next to `Duckov.exe` and you're done. You don't need a mod loader, and it works alongside your other mods.

- **Version:** 0.0.2
- **Game:** Escape From Duckov 2.3.30 on Windows
- **Open menu:** F8 (you can change it on the Hotkeys tab)

![The Combat tab, with weapon settings and the gun you are holding](assets/screenshots/combat.jpg)

## What you get

| Tab | What's in it |
| --- | --- |
| Home | Last raid, last backup, favorites, presets and undo |
| Player | Health, stamina, movement, stealth, flight, effects and camera |
| Combat | Weapon stats, aim assist, bullet effects and a gun lab |
| Teammates | Recruit units, give them orders and take them on raids |
| ESP | Enemies, loot, exits and a radar |
| Loot scout | See which containers nearby are worth opening, or change how much loot you find |
| Travel | Teleport, save spots, find exits and unlock doors or maps |
| Raids | Reports and stats from your raids, plus gear you lost |
| Items | Spawn items, open your warehouse from anywhere and save kits |
| Shops | Open shops from anywhere, restock them and unlock their goods |
| Planner | Items you still need for quests, buildings and perks |
| Progress | Level, money, quests, talents and recipes |
| Base | Buildings, skill trees, crafting, the garden and the Bitcoin miner |
| World | Time, weather, raid settings, vehicles and fishing |
| Units | Change, control or spawn units |
| Difficulty | Change damage, enemies and raid rules |
| Saves | Make, name, lock and restore backups |
| Hotkeys | Set keys and pin things to the quick panel |
| Settings | Menu options, languages and a list of your mods |

Most features have a short description in the menu. Rest your mouse on something to see more.

If a game update breaks something, only that feature turns off. The menu shows what's missing, and there's more info in the log.

## Showcase

Click any picture to see it full size.

<table>
  <tr>
    <td width="50%"><b>Home</b><br><a href="assets/screenshots/home.jpg"><img src="assets/screenshots/home.jpg" alt="Home tab with the last raid, last backup and favorites"></a></td>
    <td width="50%"><b>Player</b><br><a href="assets/screenshots/player.jpg"><img src="assets/screenshots/player.jpg" alt="Player tab with survival and movement settings"></a></td>
  </tr>
  <tr>
    <td width="50%"><b>Comparing items</b><br><a href="assets/screenshots/items.jpg"><img src="assets/screenshots/items.jpg" alt="Items tab with a card comparing two helmets"></a></td>
    <td width="50%"><b>ESP</b><br><a href="assets/screenshots/esp.jpg"><img src="assets/screenshots/esp.jpg" alt="ESP tab with enemy settings and what is in range"></a></td>
  </tr>
  <tr>
    <td width="50%"><b>Loot scout</b><br><a href="assets/screenshots/loot-scout.jpg"><img src="assets/screenshots/loot-scout.jpg" alt="Loot scout tab with nearby containers"></a></td>
    <td width="50%"><b>Raid trends</b><br><a href="assets/screenshots/raids.jpg"><img src="assets/screenshots/raids.jpg" alt="Raids tab with a chart of past raids"></a></td>
  </tr>
</table>

## Install

1. Close the game.
2. Get `version.dll` from [Releases](https://github.com/Sinnisterly/dead-drop/releases), or build it yourself (see below).
3. Put it in the game folder, next to `Duckov.exe`.
4. Start the game and press **F8**. **F7** shows or hides the quick panel.

You don't need the `.pdb` files to play, but they make error logs more useful. If you use them, put them in the same folder.

To uninstall, close the game and delete `version.dll`. You can also delete any leftover `DeadDrop` files and folders, but **your save backups are in `DeadDrop\backups`**, so move any you want to keep first.

Settings, logs, kits and backups go in the game folder. If Dead Drop can't save there, look in `%AppData%\DeadDrop`.

## Co-op

You can use Dead Drop solo or as the co-op host. If you join someone else's game, its features turn off. A few only work solo, and the menu tells you which ones.

World changes affect everyone in the session, so the menu warns you about them. I don't make features that target or hurt other players.

## Build it yourself

You'll need:

- Windows and your own copy of the game
- [.NET SDK](https://dotnet.microsoft.com/download) 8 or newer
- [Visual Studio](https://visualstudio.microsoft.com/downloads/) 2022 (17.4) or newer, or its Build Tools. Install **Desktop development with C++** and leave its CMake tools checked.

Open PowerShell in this folder and run this with your own game path:

```powershell
.\build.ps1 -GamePath "D:\SteamLibrary\steamapps\common\Escape from Duckov"
```

You can leave out `-GamePath` if the game is in Steam's default folder. To save a different path, set a `GamePath` environment variable or edit `DeadDrop.csproj`. Your first build needs internet to download Harmony.

If Windows blocks the script, use this instead:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -GamePath "D:\SteamLibrary\steamapps\common\Escape from Duckov"
```

You'll find `version.dll` and both `.pdb` files in the `out` folder. `version.dll` is the whole mod. The script builds the loader in a temporary folder to keep your Windows username out of the `.pdb` files.

## Change the code

`version.dll` loads with the game, waits for it to start, then runs the C# code stored inside it. The C# code looks up game code by name, so there are no fixed addresses to update. If another mod already loaded Harmony, Dead Drop uses that copy.

| Folder | What's in it |
| --- | --- |
| `loader` | The C code that loads the mod |
| `src/DeadDrop/Core` | Settings, hotkeys, logs, translations and backups |
| `src/DeadDrop/Game` | Features and game hooks |
| `src/DeadDrop/UI` | The menu and everything else on screen |
| `src/DeadDrop/Locales` | English text |
| `assets` | Icons, the logo and README images |

### Add a switch or slider

1. Add the game code it needs to `Game/Targets.cs`.
2. Make it with `Tweaks.Toggle` or `Tweaks.Range` in a feature file. It can have hotkeys, and its value saves for you. Add `world: true` if co-op guests will see the change.
3. Put its name (`f.<id>`) and description (`f.<id>.d`) in `Locales/en.json`.
4. Add it to a page with `FeatureRows.Switch` or `FeatureRows.Slider`.

For a new feature file, call its `Init` in `Host.cs`. If it has hooks, call its `Patch` there too. `Game/StealthFeatures.cs` is a good one to copy from, and `UI/PlayerPage.cs` shows how to add it to the menu.

### Add or move a page

Edit the list in `UI/Pages.cs`. New tabs and pages also need names in `en.json` (`tab.<id>` and `part.<tab>.<page>`).

### Translate the menu

Click **Export English** in Settings. Copy `Locales\en.json` and name the copy after your language, like `de.json`. Translate the text on the right side of each line, then pick your language in Settings. Anything you skip stays in English.

## Contributing

Bug reports, ideas, translations and code are all welcome.

**Found a bug?** [Open an issue](https://github.com/Sinnisterly/dead-drop/issues) and include:

- What you did, what happened and what you expected
- Your game version, and whether you were solo, hosting or a guest
- A support zip from Settings (**Make support zip**). It has your logs, settings, a feature list and a list of your mods. It removes your Windows username, but check the files before you post them.

**Want to send code?** For anything big, open an issue first so we can talk about it. Then:

1. Fork the repo and make a branch.
2. Stick to one fix or feature per pull request.
3. Build it and test it in game. Use a spare save slot for anything that changes your save.
4. Open a pull request. Say what you changed and how you tested it. Add a screenshot if you changed the menu.

A few rules:

- Don't add anything that targets or hurts other players. Features have to stay off for co-op guests.
- Back up the save before making permanent changes to it.
- Use your own code. Don't add game files or code copied from the game or other mods.
- Keep menu text and comments short and easy to understand.

Translations can go in a pull request too. Add your file to `src/DeadDrop/Locales`. For now, the mod only includes English, so players have to copy your file into the `Locales` folder next to `Duckov.exe`.

Anything you contribute will use the same GPL 3.0 license as the rest of the project.

## Disclaimer

This is an unofficial fan project. It isn't approved, supported by or affiliated with the game's developer or publisher, or with Unity.

I don't own Escape From Duckov or the Unity engine, or any of their code, art or trademarks. Those belong to their owners, and Dead Drop's license doesn't cover them. This repo doesn't include any game or engine files, so you need your own copy of the game. Game art in the screenshots belongs to its owners.

Use Dead Drop at your own risk, and back up your saves. Game updates can break things.

## Credits

- [Harmony](https://github.com/pardeike/Harmony) by Andreas Pardeike (MIT License)

## License

Copyright (C) 2026 Loathe. Dead Drop uses the GNU General Public License v3.0. See [LICENSE](LICENSE).
