# Fog of war - research spike (2026-09-23)

Read-only spike against Stronghold Crusader: Definitive Edition (Assembly-CSharp decompiled with
ilspycmd 9.1 into `_decompiled/acs/`, git-ignored) and SHCDE-SE 2.8.0 source
(`shcde-script-extender@5b4d48e`). Citations: `<file>:<line>` in the decompile (paths relative to
`_decompiled/acs/`) or in `shcde-script-extender/src/SHCDESE.BepInEx/`. **[unverified]** = inferred,
needs a runtime probe. Nothing was launched.

## TL;DR

The Unity side is a **pure renderer** fed a one-way render list from the native lockstep sim, and
every terrain/building tile passes through one private method (`gameTile.setTileColour`) that SE
already detours for its debug heat maps. Tile darkening, unit hiding, and remembered snapshots can
all be done on the Unity side, with no writes to native memory. That keeps the change
multiplayer-safe by construction. The hard parts are the minimap pixel mapping, ranged-range data
(it is not in managed code or SE), and plugging the information leaks outside the map view.

## 1. Rendering

### Pipeline
- Sim runs on its own thread: `Director.runSimTickTest` -> `EngineInterface.run` ->
  native `DLL_RunTick(short* data, byte* radarMap, ..., scrBoundsLeft/Right/Top/Bottom)`
  (`Director.cs:389-447`, `EngineInterface.cs:3837,6761-6783`). Native fills a `MemoryBuffers.MemBuffer`
  (`short[] memory`, `byte[] radarMap`, `PlayState gameState`).
- Main thread: `Director.Update` (`Director.cs:471-529`) pulls up to 3 buffers per frame and calls
  `GameMap.processTestMap(short[] sourceMap, int numElements, PlayState, byte[] radarMap)`
  (`GameMap.cs:891`), then `GameMap.ApplyRadarMap()` and `TilemapManager.endTileRefresh()`.
- `processTestMap` walks 21-short records (`GameMap.cs:57-99` column constants). Column 0 is the
  record type: **0 = terrain/building tile**, 1 = Org (`addUpdateOrg`), 2 = Chimp (unit, with
  continuation records 51/52/53), 3 = Fly (`addUpdateFly`), 4 = BuildingAnim, 5 = cursor sprite,
  6..25 = misc (walls, pixies, whitecaps, UI events). Coords (cols 1,2) are native tile coords,
  mapped with `mapGameTileToTilemapCoord` (`GameMap.cs:3773`). A `file==0` record deletes the object,
  which points to a **diff/update stream** rather than a full redraw each tick. Native also receives
  the screen render bounds (`cachedRenderBounds*`, `GameMap.cs:4270-4320`), so it probably streams only
  objects near the camera. **[unverified: whether idle on-screen units are re-sent every tick]**

### Terrain and buildings = Unity Tilemaps
- `TilemapManager` (`TilemapManager.cs`) holds one `UnityEngine.Tilemaps.Tilemap` **per screen row**
  (`rowTileMaps`, up to 801), all using one custom `TileBase` subclass `gameTile`
  (`gameTile.cs`). Cell z=0 = tile sprite, z=1 = cliff "chevron" edge.
- `gameTile.GetTileData` (`gameTile.cs:117`) reads the backing `GameMapTile` (`GameMapTile.cs`:
  `tileImage`, `chevronImage`, `height`, `light`, `floatColour`, **`gameMapX/gameMapY` = native tile
  coords**, `tilemapRef`) and calls private `setTileColour(GameMapTile, Vector3Int, int light)`
  (`gameTile.cs:6`), which does `tile.tilemapRef.SetColor(location, <shade>)`.
- **Buildings are tile sprites**, not separate objects: record type 0 sets
  `SpriteMapping.setGenericBuildingTileGraphic(mapTile, file, image, light)` (`GameMap.cs:926-960`), so a
  keep or tower is a tall sprite on its anchor tile. Animated parts (flags, smoke, workers in
  buildings) are `BuildingAnim` sprites. Walls add `WallFillin`.
- Re-render one tile: `TilemapManager.triggerTMTileRefresh(Vector2Int tilemapXY, row, column, heightDiff)`
  (`TilemapManager.cs:306`) marks it dirty, and `endTileRefresh` refreshes dirty tiles in visible rows
  only. Off-screen dirty tiles stay queued (`dirtyTiles`) until their row is shown. `triggerTMFullRefresh`
  (`TilemapManager.cs:333`) calls `RefreshAllTiles` on every row tilemap (expensive).

### Units and other sprites = pooled GameObjects
- `GameMap.chimps/flies/orgs/buildingAnims/wallFillins/pixies` dictionaries (`GameMap.cs:31-41`) of
  `GameSprite` subclasses (`GameSprite.cs`: `objectID`, `gameObject`, `sprRenderer`, `mapX/mapY` =
  tilemap cell, `row/column`). For chimps, `objectID` == native unit id (SE relies on this:
  `API/GameUnitManagerAPI.cs:1227-1245`).
- A chimp's sub-sprites (weapon, siege flag, HP bar, oil, target marker) are **children** of
  `chimp.gameObject` (`GameMap.cs:~2063-2232`, `transform.parent = chimp.gameObject.transform`), so
  `chimp.gameObject.SetActive(false)` hides the whole unit. The pool calls `SetActive(true)` on reuse
  (`ObjectPool.cs:~240`), so leftover hidden state cannot leak into recycled objects.
- Row culling: `ObjectPool.filterRows` (`ObjectPool.cs:280`) toggles row containers on/off.

### Minimap (radar)
- The native sim draws it into `buffer.radarMap` (BGRA, `RADAR_TEXTURE_SIZE`^2). `ApplyRadarMap`
  (`GameMap.cs:1609`) does `radarTexture.SetPixelData(lastRadarMap)` + `Apply()`. It is shown via Noesis
  (`MainViewModel.cs:39635`). Size is 124 px (zoomed, follows the camera) up to `tilemapSize-4`
  (whole map) (`GameMap.cs:507-584`). Clicks go to native (`GameActionCommand.RadarClicked = 1028`).
  **The radar pixel -> tile mapping is native and undocumented [unverified]**.

### Existing concepts
- There is **no fog, shroud, or explored concept** in Assembly-CSharp (grep for fog/shroud/explored/
  IsVisible found only UI hits). The nearest things: native assassin invisibility
  (`GameUnit.r_IsInvisible`, `GameGlobalsManager.AssassinDetectionRange`, sim state: do NOT touch)
  and SE's Unity-only `SetVisualHidden(unitId)` (`API/GameUnitManagerAPI.cs:1212-1245`, re-applied on
  `OnUnitUnityVisualSpawn` at `:271-282`).
- Precedent: SE already detours `gameTile.setTileColour` for three debug visualizers
  (`ManagedHooks/GameTile_Hooks.cs`, `ImMenu/Visualizers/DebugGridVisualizer.cs:405`), keyed by
  `tile.gameMapX/Y` -> `GameTileManagerAPI.GetTileId`. This is the same overlay mechanism fog needs.

### Best hook points
| Need | Hook | Notes |
|---|---|---|
| (a) darken tiles | MonoMod detour on `gameTile.setTileColour` (private): call trampoline, then `SetColor(loc, GetColor(loc) * fogTint[gameMapX,gameMapY])` | Chains with SE's detour. When a tile's fog state changes, call `triggerTMTileRefresh` for it plus its +x/+y neighbours (their chevrons). Hovered tiles (`mouseOver`) skip setTileColour: minor. |
| (a') last-seen building snapshot | detour `gameTile.GetTileData`: for explored-not-visible tiles, substitute the remembered `tileImage` | Snapshot is a `Sprite` ref taken when the tile was last visible. The native stream keeps updating `tileImage` underneath. |
| (b) hide enemy units | postfix `GameMap.processTestMap` (or `LateUpdate`): for each `chimps`/`flies`/`buildingAnims` entry not on a visible tile, `gameObject.SetActive(false)`. Also restore in SE `OnUnitUnityVisualRemove` | Owner via `GameUnitManagerAPI.GetOwner(objectID)` (`r_ControllableForPlayerId`). |
| (b') unit ghosts | own GameObjects copying `sprite`, `color`, `sortingOrder`, `position` when a seen enemy leaves vision; destroyed when its tile is seen again | Never touches the game's pool. |
| (b'') click/cursor leak | postfix `GameMap.grabTroopsOnScreen` (`GameMap.cs:4048`): strip hidden ids from the result and `chimpsUnderCursor` | Otherwise the attack cursor reveals hidden enemies and you can target them. |
| (c) minimap | prefix/replace `GameMap.ApplyRadarMap`: copy `lastRadarMap`, multiply by fog mask in radar space, `SetPixelData(copy)` | Needs a calibrated pixel<->tile mapping per zoom and rotation. |

## 2. Data

- **Player's units:** `GameUnitManagerAPI.Instance.QueryUnits()` / `GetUnitsAsSpan()` over the native
  array (10,000 slots, `API/GameUnitManagerAPI.cs:40,309`). Per unit: `r_AliveState`,
  `r_ControllableForPlayerId` (owner, `:588-596`), type (`GetType` -> `eChimps`),
  `r_CurrentTilePositionX/Y` (native "local" tile coords, `Interop/GameUnit.cs:74-75`). Local player:
  `GamePlayerManagerAPI.Instance.GetLocalPlayerId()` (`API/GamePlayerManagerAPI.cs:1584`). Buildings:
  `GameBuildingManagerAPI.GetAllAliveBuildings/GetOwner/GetType/GetBeginTileId` (`API/GameBuildingManagerAPI.cs:508,904,937,985`).
- **Tick:** `GameTimeManagerAPI.Instance.OnTick` fires inside the native sim loop (sim thread,
  `Detours/BulkTimeDetours.cs:36-62`), not when paused. That is the consistent point to snapshot
  own-unit positions (read-only). Unity work must go through `UnityMainThreadDispatcher` or a main-thread
  poll.
- **Coordinates:** native tile (x,y) in 0..799 == `GameMapTile.gameMapX/gameMapY` == SE local tile
  coords (proven by SE's visualizer lookup). SE packs native grids by
  `tileId = x + MapRowLookupTable[3*y]` (`API/GameTileManagerAPI.cs:507`, 320,800 cells,
  `Interop/GameTileManagerView.cs:20`). Native -> Unity tilemap cell:
  `GameMap.mapGameTileToTilemapCoord(gx, gy, out tx, out ty)` (rotation-aware; the map is centred in
  800-space with offset `(800 - tilemapSize)/2`). Unity cell -> world:
  `MainControls.instance.getCellCentre(x,y)` (used by `getSpritePosVector`, `GameMap.cs:1664`). Map sizes
  160..800 (`MainViewModel.cs:39138-39146`). **Store fog in native coords** (`byte[800*800]`) so map
  rotation does not matter. Only the Unity refresh needs the conversion.

## 3. Ranged firing range per unit type

**Not found in managed code or SE.** Assembly-CSharp has no range table (grep), `Assets/` holds only
GUI/Text, and SE exposes ranged *damage* tables (`GameGlobalsManager.cs:99-102,375-410`) and
`AssassinDetectionRange` (`:184,1865`) but no firing range. The value lives in native CrusaderDE.dll,
probably as immediates in the unit behaviour/targeting code. **[unverified]**

Options, in order:
1. **Empirical calibration (recommended, cheap):** subscribe to `ProjectileR3EventHooks.OnProjectileSpawn`
   (`EventArgs`: `SourceUnitId`, `SourceWorldTileX/Y`, `TargetWorldTileX/Y`, `ProjectileType`) and log
   max distance per shooter `eChimps` in a debug build. Ship those as config defaults.
2. RE the native targeting function in Ghidra (next to `c_game_unit_behaviour_handler`, where SE
   found the assassin range) and add an SE-style signature. Only needed for live values if other mods
   change ranges.
Unit types that need defaults: archer, crossbowman, arab bow, slinger, horse archer, skirmisher
(javelin), fire thrower (grenadier), bedouin ranged units, plus siege (catapult, trebuchet, mangonel,
fire ballista), which should probably get their own override. Melee and workers use the margin only.
**All numbers [unverified] until the calibration run.**

## 4. Performance

- Largest map 800: ~320k tiles. Fog grid `byte[640000]` (native coords) + generation-stamped
  visibility so no per-pass clear.
- Vision pass cost ~ units x pi*R^2. With R=40 tiles (~5,000 cells) and 500 own units that is about
  2.5M cell writes. On Mono that is ~5-15 ms **[estimate]**, which is too much per frame but fine at
  4-5 Hz. Cuts:
  - **Coalesce by cell:** bucket units into 4x4 tile cells and stamp one disc per cell with the max
    radius. An army standing in a blob costs about as much as one unit.
  - Precompute per-radius **row-span tables** (a disc = list of x-spans per dy). This avoids sqrt and
    branches in the inner loop.
  - Structures (small or zero radius) change rarely: stamp them into a static layer only on
    build/destroy events.
  - Compute off the main thread from a position snapshot taken in `OnTick`. Only the diff
    (tiles whose state changed) goes to the main thread.
- Overlay update: only tiles whose state changed get `triggerTMTileRefresh` (plus 2 chevron
  neighbours). Never call `triggerTMFullRefresh` per pass (it refreshes all 801 row tilemaps). On the first
  pass after map load, a full refresh is fine. Off-screen dirty tiles are deferred by the game's
  own row visibility.
- Unit hiding: one pass over `GameMap.chimps` (on-screen only, low hundreds) per render frame, O(1)
  grid lookup each.
- Setting: `UpdateRateHz` (default 5), `VisionCellSize` (default 4).

## 5. Multiplayer

- The sim is native and lockstep: player input becomes chores (`Platform_Multiplayer.SendChores`,
  `DLL_ReceiveChore`, `EngineInterface.cs:3773`), there is a CRC/resync path (`DLL_CRC`,
  `Platform_Multiplayer.resyncing*`, `HUD_MPResync`), and the Unity side only *consumes* render buffers.
  So visual-only changes (tile colour, sprite enable, own ghost objects, a radar pixel copy) cannot
  diverge sim state. **Rule: the fog mod never writes native memory** (no `SetIsInvisible`, no grid
  writes, no native detours that alter return values).
- What does feed back into the sim is local input. Mouse tile/depth and `selectedChimps` go into
  `DLL_RunTick`, and `grabTroopsOnScreen` reads Unity chimp positions. Filtering hidden enemies out of
  selection/targeting only changes which command *this* player issues, and that command is still sent
  as a chore to every peer. This is the same as a player not clicking there, so it cannot desync.
- Any vision computation must depend only on the local player (`GetLocalPlayerId`). It can use any
  thread and timing, because nothing it produces reaches the sim.

## 6. Leaks outside the map view (scope decision for the author)
The game still shows information that fog hides on the map: battle SFX positioned in fog
(`SFXManager`), native cursor/hover info (record type 5, building-name tooltips), HUD panels
(lords/allies panel, `OnScreenText` messages like attack warnings), and the radar until it is fogged.
Recommend: radar = in scope (SPEC setting). The others are follow-ups.

## 7. Top risks
1. **Radar mapping** (pixel <-> tile, per zoom level and rotation) is native. It needs a calibration
   probe (e.g. paint a known tile set and compare). It could slip, but it is isolated to one feature.
2. **Ranged ranges** are not available in data. They depend on the projectile calibration run.
3. **Diff stream semantics [unverified]:** if native only re-sends a tile or unit when it changes,
   snapshot logic must never *drop* records (it should substitute at draw time instead, which is
   the design above). Probe: count records per type per buffer with the camera idle.
4. **Hook overlap with SE:** SE already detours `setTileColour` and `interpChimp/deleteChimp`. MonoMod
   chaining works, but when an SE visualizer is active it `return`s without calling the trampoline, so
   fog is off during SE debug overlays (acceptable).
5. **Tall sprites:** a building or unit in fog can visually overlap a visible tile. This is cosmetic.
6. SE is updated often (the author tracks the latest). The fog mod depends only on public SE API plus
   Assembly-CSharp member names, and it should fail soft if a hook target is missing.

## 8. First milestone (proves the approach)

**M1 - "vision darkening", single-player, no snapshots:**
1. Plugin `CrusaderDEFogOfWar` (BepInEx 5, depends on SHCDESE, same csproj pattern as
   `crusader-de-tweaker-se28`: MonoMod `Hook`, Tomlyn config). Config file: `Enabled`, `UpdateRateHz`,
   `VisionRadius` (flat, e.g. 30), `ExploredBrightness` (0.5), `UnexploredBrightness` (0.0).
2. On `GameTimeManagerAPI.OnTick` every N ticks: snapshot `(x,y)` of alive units owned by
   `GetLocalPlayerId()`.
3. Compute `state[800*800]` (0 unexplored / 1 explored / 2 visible) with span-table discs, then diff
   against the previous pass.
4. Main thread: for each changed tile, convert with `mapGameTileToTilemapCoord` and
   `getMapTile(...).row/column`, then `triggerTMTileRefresh`. Detour `gameTile.setTileColour` to multiply by
   the state tint.
5. Done when: in a skirmish, black map except around the lord/troops, explored areas grey, and it
   recolours as troops walk. No log errors. Frame time delta measured at 5 Hz on a 400 map.

**M2:** hide enemy chimps/flies/buildingAnims outside vision + `grabTroopsOnScreen` filter.
**M3:** last-seen snapshots (GetTileData sprite substitution for buildings, ghost sprites for units).
**M4:** radar fog (after calibration). **M5:** per-type radii from the projectile calibration.
Debug harness in M1: log the record-type counts per buffer (risk 3) and the projectile distance
logger (risk 2). Both are read-only.
