# Testing Completionist's Compass

Two layers. Layer 1 runs in CI and does not need the game. Layer 2 launches a real windowed copy of Hollow Knight 1.5.78.11833.

## Layer 1: save replay

Fixtures live in `tests/fixtures/saves/<name>/`:

- `save.json` — decrypted save
- `user2.modded.json` — matching mod save, when one exists
- `expectations.json` — steps done and not done, selected step, manual overrides that still disagree with the save, and route assertions

Run:

```bash
dotnet build tools/RouteReachability/RouteReachability.csproj -c Release
python3 tools/run_layer1.py
```

Each route assertion names a start scene and a target step, then checks the scene sequence. Named corridors also check that the drawn line stays inside the room shape and that a straight line would leave that shape.

### Add a bug-report save

```bash
tools/add-fixture path/to/user2.dat --name user2-report --modded path/to/user2.modded.json
```

The script strips the 22-byte header, reads the varint length, base64-decodes the rest, and decrypts AES-256-ECB with key `UKu52ePUBwetZ9wNX88o54dnfKRu0T1l`. It writes a fixture skeleton under `tests/fixtures/saves/`. Build the route tool first if you want the selected-step route filled in.

## Layer 2: windowed game

The test install needs Hollow Knight 1.5.78.11833, the Modding API, and `CompletionistsCompass.dll`. No other mod is required. MapChanger, MagicUI, Satchel, and Vasi are not dependencies. If MapChanger, VanillaMapMod, or AdditionalMaps are installed in a normal game, the compass still draws on the vanilla map and does not load those mods.

Put `steam_appid.txt` containing `367520` next to `hollow_knight.exe`, and set `SteamAppId=367520` and `SteamGameId=367520`. Without those, the game prints `Application was not launched through Steam! Shutting down`. `Run-CompassTest.ps1` writes the file and sets the variables.

If mod init fails in test mode, the game writes `results.json` with `ok: false` and the error, then quits.

Test mode stays off unless the game is launched with `-ccTest <planfile>` or `CompassTest.json` sits next to `CompletionistsCompass.dll`.

When it is on, the mod:

1. Loads slot 4 only, unless the plan starts with `newGame`. Slots 1 to 3 are refused. `newGame` creates a Normal save in slot 4 and tries to skip the intro into King's Pass.
2. Waits for the load, optionally teleports with the game's own `BeginSceneTransition`, waits, and records done steps, the selected step, route scenes, the route polyline, and whether a segment leaves room bounds.
3. Can write a `ScreenCapture` PNG per record.
4. Writes `results.json` and `compass-test.log` to the plan's results folder.
5. Quits, or quits anyway when the hard timeout expires.

It does not save unless the plan sets `"allowSave": true`. It blocks achievement awards while test mode is active.

### Window

Use a normal window:

```text
-screen-fullscreen 0 -screen-width 960 -screen-height 540
```

Do not pass `-popupwindow`.

### Runner

On the Windows machine that has the test install:

```powershell
powershell -File tools/Run-CompassTest.ps1 `
  -InstallPath "D:\HK-test" `
  -PlanFile "D:\HK-test\plan.json" `
  -SaveFile "D:\saves\user4.dat" `
  -ResultsDir "D:\compass-results" `
  -MonitorX -1080 `
  -MonitorY -480
```

The runner refuses to start if `hollow_knight.exe` is already running. It zips `%USERPROFILE%\AppData\LocalLow\Team Cherry\Hollow Knight` first, copies the given save to `user4.dat`, and launches the test install windowed. `-WindowMode portrait` is the default: 960x540 on the portrait monitor. `-WindowMode main` opens 1280x720 centered on the primary monitor. After the game exits, or after the timeout, it restores every `*.GlobalSettings.json` and the user1 through user3 files from that zip.

`-KeepTestSave` copies `user4.dat` and its other `user4*` files into the results folder after the run. The next run with the same switch restores those files before launch, unless the plan starts with `newGame`. A `newGame` plan clears slot 4 and does not need `-SaveFile`.

Compare a clean run with a modded run:

```bash
python3 tools/compare_compass_results.py clean/results.json modded/results.json
```

### walkRoute

`walkRoute` selects `targetStep`, plans the route, and moves the Knight with the abilities that save has. In test mode only, damage is ignored. Each room records `ok` or `stuck`, the Knight's path, stuck points, and places where that path left the drawn line. A stuck point is logged after 4 seconds without progress.

Kingdom's Edge camp to the Colosseum:

```json
{
  "slot": 4,
  "resultsDir": "D:/compass-results",
  "timeoutSeconds": 240,
  "allowSave": false,
  "screenshot": true,
  "steps": [
    { "action": "waitLoad", "waitSeconds": 4 },
    { "action": "teleport", "scene": "Deepnest_East_11", "gate": "left1", "waitSeconds": 3 },
    { "action": "walkRoute", "targetStep": 178, "maxSeconds": 120, "label": "ke-camp-to-colosseum" }
  ]
}
```

Crossroads well to Resting Grounds, step 71:

```json
{
  "slot": 4,
  "resultsDir": "D:/compass-results",
  "timeoutSeconds": 240,
  "allowSave": false,
  "screenshot": true,
  "steps": [
    { "action": "waitLoad", "waitSeconds": 4 },
    { "action": "teleport", "scene": "Crossroads_01", "gate": "top1", "waitSeconds": 3 },
    { "action": "walkRoute", "targetStep": 71, "maxSeconds": 120, "label": "crossroads-well-to-resting-grounds" }
  ]
}
```

### Plan file

```json
{
  "slot": 4,
  "resultsDir": "D:/compass-results",
  "timeoutSeconds": 180,
  "allowSave": false,
  "screenshot": true,
  "steps": [
    { "action": "waitLoad", "waitSeconds": 3 },
    { "action": "teleport", "scene": "Deepnest_East_11", "gate": "left1", "waitSeconds": 3, "label": "camp" },
    { "action": "selectStep", "step": 178, "waitSeconds": 1 },
    { "action": "openMap", "waitSeconds": 2 },
    { "action": "record", "label": "colosseum", "waitSeconds": 1 }
  ]
}
```

### playRoute

A same-scene target, such as Fury of the Fallen in `Tutorial_01`, uses an in-room path built from the scene's breakables and the shiny. Only a path blocker counts: a Breakable Wall, break wall, or Tute Door with a solid terrain collider. Health plants, statues, poles, and grass are ignored. A break is done when that collider is gone or the Knight has walked past it. Layer-8 terrain is sampled into walkable surfaces, then A* follows walk, jump, and drop edges that use the Knight's run speed and jump height. If the Knight stalls, the walk dumps nearby objects into `results.json` and leaves out the Knight's own children. Terrain is classified as a ceiling, a wall, or a ledge only when a layer-8 raycast hits. A missed raycast, a scripted intro pause, or grass does not count as stuck. A breakable blocks only while it is active and its solid collider lies between the Knight and the next waypoint. Otherwise the walk marks it passed and continues. Each replan rechecks the blocker instead of retrying the same target. An enemy within 3 units on the path is fought with the nail, and a drop ahead is walked off. A higher ledge uses a full jump hold of about 0.35 to 0.45 seconds while holding toward the ledge. Three failed jumps back up for a running start. Bouncing in place with x unchanged triggers a replan after 4 seconds. Terrain raycasts and dumps include layer 8, layer 18, and tilemap edge or composite colliders. The Knight walks to a breakable until the facing collider edge is within 1.2 units, then swings, and keeps walking if it is still short. A final failure writes the stuck dump and the replan action list. A ceiling recovery backs out 1 to 3 units, then jumps with a full hold, or drops if the floor ahead is lower. Nail swings are used only when a breakable is ahead. `tools/IntraSceneTest` replays `tests/fixtures/tutorial01-colliders.json` and checks that the Knight can pass x=166. `tests/fixtures/tutorial01-geometry.json` checks that A* from the spawn reaches the Fury shiny, the path passes x>170, no jump is planned under a ceiling, and the eastern spike pit is crossed with pogo edges and no dash or claw. Spike colliders are hazards: standing nodes are not placed on them. A downslash pogo uses `BOUNCE_VELOCITY` and `BOUNCE_TIME`. If the goal is disconnected, the walk follows A* to the nearest reachable node and logs that the goal is disconnected. A hazard respawn clears the current path and the walk retries. At the start of step 1 the walk logs the Fury shiny coordinate and the nav node path. The follower drives walk, drop, and jump edges explicitly and logs position, move input, and velocity. An edge with no movement for 2 seconds is recorded in `failedEdges` and A* reruns. The nav graph is limited to the scene bounds, and the room result dumps the planned path plus nodes within 10 units of the failure point. Jump arcs are sampled with layer-8 raycasts before a jump is chosen. `playRoute` writes a screenshot every 5 seconds. Test mode writes a screenshot about every 10 seconds and at each action change. Held InControl actions are reapplied with the tick InControl is updating. A walk fails if that path is empty or the Knight does not move. Test mode reapplies held InControl actions after the game updates them, waits until the Knight accepts input and is not control-relinquished, and starts `playRoute` by holding right for 1 second. If x does not increase by more than 1, the run fails with `movement input not applied`. Stuck detection waits 8 seconds in a room. Test mode does not call `SaveGame` away from a bench.

`newGame` starts a Normal save in slot 4, lets the opening play, and skips it with the game's skip input. It waits until `Tutorial_01` is loaded, the scene transition is finished, and the Knight is spawned and accepting input. It does not teleport out of `Opening_Sequence`, and it does not save slot 4 before the Knight exists. `playRoute` then plays route steps in order. Each step walks with the abilities the save has, then uses real input: nail attacks for fights, interact or attack for pickups, and the shop menu for purchases. The run stops at the first hard failure, writes the step, the reason, and a screenshot, and saves slot 4.

Test mode may call `HeroController.AddGeo` before a shop step when the save has less Geo than the item price. The top-up is the missing price plus 10 Geo, and the log records `geo granted`. The purchase itself still goes through the shop UI. No other stat, item, or flag is granted.

`tests/plans/newgame-start.json` creates the save and plays 10 steps. `tests/plans/continue.json` loads the kept slot 4 save and plays 15 steps. `tests/plans/newgame-dumpscene.json` creates the save, waits until the Knight is ready, and writes `scene-Tutorial_01.json` with every Collider2D, the hero spawn and collider size, physics constants, and the Fury shiny state.

A walkable sample is dropped when it sits on the scene outer boundary or when terrain is immediately above it, which means the point is the underside of a collider. If the Knight stays inside a 2 unit x range for 4 seconds and is not at the goal, the walk replans. Two pacing replans on the same node mark the current edge failed. Hazard respawn is recognized from the Knight hazard state, not from ordinary movement.

`walkRoute` can still record `skipped after stuck` and move to the next room. `playRoute` does not teleport past a stuck walk.

### Limits

Scene teleport uses `GameManager.BeginSceneTransition`. That is the game's own load, and it does not need keyboard input. It has not been run against a live 1.5 install from this environment, so a closed gate, a missing entry gate, or a scene the save has not unlocked may still fail to place the Knight. The log records the scene the game actually entered.

The first 0.1.22 live `newgame-start` run never spawned the Knight: the opening was still on `Opening_Sequence`, a teleport left `Tutorial_01` half-loaded, and `results.json` was not written. 0.1.23 waits for the real new-game load and always writes `results.json` when the run stops.

The fight and pickup controllers drive the Knight with simulated input. Fury of the Fallen is collected by walking to the shiny and pressing interact. Leaving King's Pass uses the Dirtmouth exit, and the Dirtmouth well is a one-way drop into the Crossroads. A shop menu, stag menu, or boss arena that does not respond to that input stops the run instead of marking the step done.

Opening the map from test mode refreshes the overlay on the vanilla map. If the map was never opened, the polyline can be empty even when the route scene list is present.

Room-bounds checks use each route room's map sprite rectangle, with a small margin. They catch a line drawn across empty map space. They do not replace the in-room silhouette path.
