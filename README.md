# Completionist's Compass

An in-game Hollow Knight mod that walks you through an optimized **112%** completion route. It is built for Hollow Knight **1.5.78.11833** and hk-modding Modding API **v77**.

The checklist, auto check-off, and map route all run inside the game. There is no desktop overlay and no spreadsheet sync.

## Features (v0.1)

- In-game checklist of the 200-step optimized 112% route, with phase, area, category, percent value, location, and notes.
- Current step plus the next few steps. Completion percent out of 112 and steps done.
- Keybinds to toggle the panel, mark Done, Undo, jump to the next or previous not-done step, and hide completed steps.
- Next/Prev only land on not-done steps and will not skip ahead of the earliest unfinished step.
- Auto check-off from PlayerData (charms, abilities, bosses, grubs, masks, vessels, and related flags). Auto-check only marks steps done; it never unchecks them.
- Vanilla map overlay via MapChanger: a pin on the current step and a room-by-room route from your current room, using transitions your current abilities can take.
- If the target is only partly reachable, the overlay shows the reachable prefix and names the missing ability when it can.
- Player start uses the current room, then the interior entrance, then the last entrance, then the bench. The game's Knight compass marker stays the player position.
- Per-save progress through Modding API local settings. Global settings cover keybinds, the panel, and the map route.

## Dependencies

Install these first (Lumafly will pull them in once this mod is listed):

- MapChanger
- MagicUI
- Satchel
- Vasi

Optional: AdditionalMaps, if you want White Palace and Godhome map coverage.

## Install with Lumafly

Once the mod is listed on ModLinks:

1. Open Lumafly.
2. Search for **Completionist's Compass**.
3. Install it and its dependencies.
4. Launch Hollow Knight.

This repository does not tag a release yet. Until then, use the manual install below with a CI or local build.

Offline save replay and the windowed game test are described in [TESTING.md](TESTING.md).

## Manual install

1. Install the Modding API and the dependencies above.
2. Build `CompletionistsCompass.dll`, or download the zip from a GitHub Actions artifact / later release.
3. Copy the mod folder to:
   - Windows: `Hollow Knight/hollow_knight_Data/Managed/Mods/CompletionistsCompass/`
   - The folder should contain `CompletionistsCompass.dll`.
4. Start the game, load a save, and press **F6** if the checklist is hidden.

## Keybinds

Defaults, remappable in **Options → Mods → Completionist's Compass**:

| Action | Default |
| --- | --- |
| Toggle checklist | F6 |
| Mark current step done | F7 |
| Undo current step | F8 |
| Next not-done step | Page Up |
| Previous not-done step | Page Down |
| Hide / show done steps | F11 |
| Sync checklist with save | F12 |

Page Up replaces the old F9 default, because DebugMod uses F9 for the enemy panel. Existing saves that still have next step on F9 are moved to Page Up. The same menu has toggles for the checklist panel, checklist side, checklist height, checklist opacity, background opacity, the map route, showing the checklist on the map, keeping the checklist matched to the save, auto check-off, and hiding done steps. **Resync checklist from save** rechecks every step that the save can confirm and unchecks ones the save does not support. Pickup steps use the world pickup flag, so a spent Pale Ore or Simple Key still counts as collected. If **Keep checklist matched to save** is on and the save disagrees, press the done key twice to keep that step as a manual check. While the map is open, the full checklist stays hidden unless **Show checklist on map** is on, and a one-line current-step banner is shown instead. The route pin and line appear only while the map is open. The line starts at the Knight's live map position and, inside each room, follows the room's drawn shape from the entry to the exit that leads to the next route room. The last room ends at the pin.

MapChanger must be enabled for the pin and route highlight. If Vanilla Map Mod is also installed, switch MapChanger's mode to **Compass** (or disable Vanilla Map Mod) so this mod's room highlight is active.

## Building

You need the .NET SDK and a Hollow Knight `Managed` folder that already contains the Modding API plus the dependency mods.

```bash
dotnet build CompletionistsCompass/CompletionistsCompass.csproj -c Release -p:HollowKnightRefs=/path/to/Managed
```

Release builds write `dist/CompletionistsCompass/CompletionistsCompass.zip` and `SHA.txt`.

GitHub Actions downloads the pinned Modding API release, dependency mod releases, and Unity/PlayMaker compile references from GitHub, retries failed downloads with backoff, checks SHA256, and caches those files. It builds the DLL, and on a `v*` tag publishes the zip and SHA256. Game DLLs are never committed.

## Credits

- Hollow Knight is by **Team Cherry**.
- Modding API and ModLinks are maintained by **hk-modding**.
- Map overlay support uses **MapChanger** by syyePhenomenol, following the same in-game map approach as **Vanilla Map Mod**.
- MapChanger depends on **MagicUI** (BadMagic100), **Satchel**, and **Vasi**.
- Room-to-room logic is adapted from the Hollow Knight Randomizer transition graph (RandomizerMod / community logic data).
- Route text and step order come from Travis Koltermann's 112% checklist.

## License

MIT. See [LICENSE](LICENSE).
