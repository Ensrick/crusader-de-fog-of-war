# Fog of war - research spike (2026-09-23, rev 2: SE-first)

Read-only spike. Sources: SHCDE-SE 2.8.0 source (`shcde-script-extender@5b4d48e`, paths relative to
`src/SHCDESE.BepInEx/`) first. The game's Assembly-CSharp (ilspycmd 9.1 into `_decompiled/acs/`,
git-ignored) is used only where SE cannot reach. Nothing was launched.

**Tags:**
- **[SE-only]**: public SE 2.8.0 API or events alone.
- **[overlay]**: a Unity object owned by our plugin, drawn over the map, with no detour on any game
  method. It may *read* public game objects, as SE's own helpers do.
- **[needs game hook]**: a detour on an Assembly-CSharp method. Each one is listed in section 5 as a
  candidate SE API request for Rawra.
- **[unverified]**: inferred and needs a runtime probe.

## TL;DR

| SPEC feature | Tier | How |
|---|---|---|
| Own units/buildings, positions, owner, allies, local player, map size, tick | **SE-only** | `GameUnitManagerAPI.QueryUnits`, `GameBuildingManagerAPI`, `GamePlayerManagerAPI`, `GameTileManagerView.CurrentMapSize`, `GameTimeManagerAPI.OnTick` |
| Ranged firing range per type | **SE-only** (calibration) | No range table exists in SE. Measure it with `ProjectileR3EventHooks.OnProjectileSpawn` |
| Tile -> Unity world position | **SE-only** | `SHCDESE.CoordinateConverter.ConvertLocalTileToCameraWorld` (includes terrain height) |
| Black unexplored / grey explored tiles | **overlay** (approximate) or **needs game hook** (exact) | Row-sorted overlay meshes (section 3). The exact version is a one-line colour multiply inside the `gameTile.setTileColour` detour that SE already owns internally |
| Hide live enemy units outside vision | **SE-only** | Toggle `Chimp.gameObject` inside the `UnitR3EventHooks.OnUnitUnityVisualInterpolate` handler (fires every frame for every rendered unit) |
| Block clicking/targeting hidden enemies | **SE-only** | `GameUnitManagerAPI.SetSelectable(id, false)` filters them out of native troop selection and under-cursor lists |
| Last-seen unit ghosts | **overlay** | Our own SpriteRenderers copying the unit's sprite when vision is lost |
| Last-seen (frozen) enemy buildings | **needs game hook** | Buildings are tile sprites. Freezing them means substituting the sprite in `gameTile.GetTileData`. An overlay can only cover them, not freeze them |
| Hide enemy building animations / projectiles / animals in grey areas | overlay-tier loop (no detour) or **needs game hook** | No SE event. A LateUpdate pass over `GameMap` object dictionaries works without a detour |
| Minimap fog | **overlay** (post-process) + calibration | Darken `GameMap.getRadarTexture()` in our LateUpdate. The pixel<->tile mapping is native and undocumented **[unverified]** |
| AI unaffected, MP-safe | **SE-only** | Never write native memory. The only input-side change is `SetSelectable`, which acts on local input |

Everything except exact tile tinting and frozen building snapshots works without any game hook. Both
of those come down to one SE feature request: a public per-tile colour/sprite override on hooks SE
already has (section 5).

## 1. SE-only findings

### 1.1 Vision sources [SE-only]
- **Units:** `GameUnitManagerAPI.Instance.QueryUnits()` + `ExecuteQuery(results, predicate, AliveState?,
  eChimps?, PlayerRelationship?, povPlayerId)` (`API/GameUnitManagerAPI.cs:1654,1668`).
  `PlayerRelationship` = Any/Allied/Enemy/Own (`Interop/Enums/PlayerRelationship.cs`). Allied gives
  shared ally vision for free (a design choice to make). Per unit: `GetOwner`
  (`r_ControllableForPlayerId`, `:588`), `GetType` -> `eChimps` (`:604`),
  `GetCurrentLocalTilePosition` (native tile x,y, `:1077`), `IsValid` (alive, `:507`). The array has
  10,000 slots (`:40`), and `GetUnitsAsSpan()` (`:309`) gives zero-copy iteration.
- **Buildings (structure vision):** `GameBuildingManagerAPI.GetAllAliveBuildings/GetOwner/GetType/
  GetBeginTileId/GetOccupyTileGridSize` (`API/GameBuildingManagerAPI.cs:508,904,937,985,1004`). The
  `BuildingR3EventHooks` spawn/delete events can rebuild the static structure-vision layer only on change.
- **Local player / teams:** `GamePlayerManagerAPI.GetLocalPlayerId()` (`API/GamePlayerManagerAPI.cs:1584`),
  `GetPlayerTeam(id)` (`:1742`).
- **Map size:** `GameTileManagerAPI.Instance.TileManager.CurrentMapSize` (`Interop/GameTileManagerView.cs:221`).
  Sizes run 160..800. Native tile coords span 0..799, and SE packs grids as
  `tileId = x + MapRowLookupTable[3*y]` (`API/GameTileManagerAPI.cs:507`, 320,800 cells).
- **Terrain data for later line-of-sight:** `GetHeightLayer()`, `GetLogicLayer()`, etc.
  (`API/GameTileManagerAPI.cs:179-320`), read-only live spans.
- **Tick:** `GameTimeManagerAPI.Instance.OnTick` (`API/GameTimeManagerAPI.cs:137`) fires inside the
  native sim loop (sim thread, `Detours/BulkTimeDetours.cs:36-62`) and not while paused. Snapshot
  own-unit positions there (read-only), compute vision off-thread, and hand Unity work to
  `UnityMainThreadDispatcher.Instance.Enqueue` (`API/UnityMainThreadDispatcher.cs`) or our own
  MonoBehaviour.

### 1.2 Ranged firing range [SE-only via calibration]
SE has ranged *damage* tables (`GameGlobals/GameGlobalsManager.cs:99-102`) and
`AssassinDetectionRange` (`:184`), but **no firing-range data**. Assembly-CSharp and the game's
`Assets/` have none either, so the value lives in native CrusaderDE.dll **[unverified]**.
SE-only route: subscribe to `ProjectileR3EventHooks.OnProjectileSpawn`
(`EventAPI/Projectiles/ProjectileSpawnEventArgs.cs`: `SourceUnitId`, `SourceWorldTileX/Y`,
`TargetWorldTileX/Y`, `ProjectileType`). Resolve the shooter type with `GetType(SourceUnitId)`, log the
max distance per `eChimps` in a debug build, and ship the results as config defaults (world tiles = 8
per local tile, `GameUnitManagerAPI.cs:449`). If live values are ever needed (other mods changing
ranges), that is an SE request: expose the native range immediates the way SE exposes
`AssassinDetectionRange`.

### 1.3 Coordinates [SE-only]
- Native tile (x,y) == SE local tile == `GameMapTile.gameMapX/Y`. SE's own tile visualizer relies on
  this (`ImMenu/Visualizers/DebugGridVisualizer.cs:405` -> `GetTileId(x,y)`).
- Tile -> Unity world: `SHCDESE.CoordinateConverter.ConvertLocalTileToCameraWorld(Vector2 localTile)`
  (`Math/CoordinateConverter.cs`, public static). It is rotation-aware and adds terrain height.
  Reverse (screen centre -> tile): `GamePlayerManagerAPI.GetScreenCenterTilePosition()`
  (`API/GamePlayerManagerAPI.cs:668`). Map rotation: `GetMapRotation`-style accessors at `:1053-1063`.
- Store fog in native coords (`byte[800*800]`) so map rotation never invalidates it.

### 1.4 Unit hiding + ghosts [SE-only]
- `UnitR3EventHooks.OnUnitUnityVisualInterpolate` (Pre) carries the `Chimp` (`EventAPI/Units/
  UnitUnityVisualInterpolateEventArgs.cs`). SE raises it from its detour on `GameMap.interpChimp`
  (`ManagedHooks/GameMap_Hooks.cs:16`). The game calls that for **every Unity-side unit every frame**
  via `lerpChimps` (game `GameMap.cs:2529`). In the handler: `chimp.gameObject.SetActive(visible)`.
  All sub-sprites (weapon, HP bar, siege flag) are children of `chimp.gameObject` (game
  `GameMap.cs:2066,2109`), so this hides the whole unit. The game's pool re-activates objects on reuse
  (game `ObjectPool.cs:~240`), so hidden state cannot leak into recycled sprites.
  `chimp.objectID` == native unit id -> `GetOwner`.
- `OnUnitUnityVisualSpawn` (`SpriteRenderer` + GameObject) and `OnUnitUnityVisualRemove` cover
  spawn and removal (restore state, drop ghosts).
- `GameUnitManagerAPI.SetVisualHidden(id, bool)` (`:1227`) also exists, but it only disables the main
  `sprRenderer` (children stay visible), so the event route above is better.
- Ghosts (last-seen units) [overlay]: when a visible enemy's tile leaves vision, copy
  `sprRenderer.sprite/color/sortingOrder` + `chimp.position` into our own pooled SpriteRenderer.
  Destroy the ghost when that tile is seen again. SE's `GameAfterImageManager`
  (`API/GameAfterImageManager.cs`) is a working example of cloning unit sprites.

### 1.5 Click/cursor leak [SE-only]
`GameUnitManagerAPI.SetSelectable(unitId, false)` (`:1494`) zeroes those ids in the selected,
under-cursor and on-screen lists of the native `DLL_TroopSelection` call (`Detours/BulkUnitDetours.cs:
1177-1197`). Hidden enemies can then be neither hovered (no attack cursor) nor targeted. That function
is the Unity->native *input* entry point, so filtering it only changes what this player orders. The
order still goes out as a lockstep chore, so peers stay in sync.

### 1.6 Settings UI [SE-only]
`GameXAMLManagerAPI.RegisterLobbyModSettings(plugin, name, viewModel, xaml)` (`API/GameXAMLManagerAPI.cs:182`)
plus `SyncSettingsToNewPlayer`. This could let the host enforce "fog on for everyone" in MP lobbies.
It is optional; the SPEC wants per-player visuals.

## 2. Overlay: can a plugin-owned layer darken tiles by state?

**Yes, approximately, with no game hook.** How the map is drawn (read from the decompile, read-only):
- The camera is orthographic 2D (`CameraControls2D.cs:214`). Terrain + buildings are Unity Tilemaps,
  one per screen row, with `sortingOrder = -20000 + row*49` (`TilemapManager.cs:209`). Units use the
  same band: `-20000 + row*49 + 8..45` (`GameMap.cs:1851,1863`). Cursor = 32000, HP bars up to 32767.
- So each screen row owns a 49-wide sorting band. A plugin mesh at `-20000 + row*49 + 48` draws over
  that row's ground, buildings and units, and **under** every row in front of it. Occlusion is correct
  without touching game code.

Design [overlay]:
- One plugin MeshRenderer per on-screen row (rows the camera shows ~ `GameMap.ScreenTilesHigh`, a
  few hundred at most), Sprites-Default material, vertex colours (black alpha 1 / black alpha 0.5).
- Quads: the tile diamond (1 x 0.5 world units, centred at `ConvertLocalTileToCameraWorld`, with
  height). For tiles with a building/cliff sprite, extend the quad up to the sprite top
  (`GameMapTile.tileImage.rect.height`, or `buildingHeight`), so tall art is covered too.
- Rebuild only the rows whose fog changed or that scrolled into view. Camera moves can be detected
  from `Camera.main.transform.position` (no hook).

Limits of the overlay (why it is "approximate"):
- Rectangular or diamond cover, not the sprite silhouette. At fog edges, a tall visible building next
  to a fogged tile can be partly darkened, or a fogged tall sprite's edge can show. This is cosmetic.
- Grey "explored" is a dark tint *over live content*. Live enemy buildings under grey would still update
  (new building visible, destroyed one vanishes). A true frozen snapshot of buildings is **not reachable
  by overlay**.
- The mesh code is ~300-500 lines, against a ~20-line colour multiply if the tile colour were hookable.

## 3. Minimap [overlay + calibration]
- `GameMap.getRadarTexture()` is public (game `GameMap.cs:586`). The game rewrites it each frame in
  `Director.Update` -> `ApplyRadarMap` (game `Director.cs:511`). A plugin `LateUpdate` can darken
  that texture after the game writes it (GetPixelData -> multiply -> Apply) with no hook. Cost is up to
  800x800x4 bytes per frame at the fully zoomed-out radar. Throttle it to radar-changed frames.
- **Blocker [unverified]:** native code draws the radar (`DLL_RunTick(..., radarMap, radarMapWidth,
  radarMapHeight, radarZoom, ...)`), and SE has no radar API. Radar pixel <-> tile mapping per zoom
  (124 px camera-following vs full-map) and per rotation must be calibrated at runtime (e.g. paint our
  keep's tiles in a test pattern and compare).
- Noesis alternative: `GameXAMLManagerAPI.FindGlobalElement("RefRadarMapGrid"...)` (`:962`) to lay a
  Noesis Image over the radar. It has the same mapping problem, so the texture post-process is simpler.

## 4. Multiplayer [SE-only rule]
The sim is native lockstep: inputs become chores (`Platform_Multiplayer.SendChores`, `DLL_ReceiveChore`),
there is CRC/resync, and Unity only consumes a one-way render buffer (game `Director.cs:471-529`,
`EngineInterface.cs:3837`). Rule: **the fog mod never writes native memory** and never uses
`SetIsInvisible`, `SetVisualHidden` on native state, grid writes, or native detours. Allowed:
Unity objects, reading SE spans, `SetSelectable` (local input filter). Vision depends only on
`GetLocalPlayerId()` (+ allies if chosen).

## 5. Needs game hook: minimal list (candidate SE API requests for Rawra)

| # | What | Game method (Assembly-CSharp) | SE already hooks it? | Suggested SE API |
|---|---|---|---|---|
| H1 | Exact tile tint (black/grey) | `gameTile.setTileColour(GameMapTile, Vector3Int, int light)` (private, `gameTile.cs:6`) | **Yes**: `ManagedHooks/GameTile_Hooks.cs`, used internally by 3 ImGui visualizers | `GameTileManagerAPI.RegisterTileColorModifier(Func<int x,int y,Color,Color>)`, applied after vanilla colour, plus public `RefreshTileVisual(x,y)` / `RefreshTileVisuals(IEnumerable)` wrapping `TilemapManager.triggerTMTileRefresh` (the only public route today is the internal `triggerTMFullRefresh`, which redraws all 801 row tilemaps) |
| H2 | Frozen last-seen buildings | `gameTile.GetTileData(Vector3Int, ITilemap, ref TileData)` (`gameTile.cs:117`) | No | `RegisterTileSpriteOverride(Func<int x,int y,Sprite?>)`: return the remembered sprite for fogged tiles |
| H3 | Hide non-unit sprites (building anims, flies, orgs, pixies) | `GameMap.addUpdateBuildingAnim/addUpdateFly/addUpdateOrg/addUpdatePixie` (`GameMap.cs:3419,2863,3284,3576`) | No | `OnBuildingAnimUnityVisualSpawn` etc., mirroring `OnUnitUnityVisualSpawn`, or one generic `OnSpriteUnityVisualUpdate(kind, id, mapX, mapY, GameObject)`. *Workaround without a hook:* a LateUpdate loop over `GameMap.instance.buildingAnims/flies/orgs` toggling `gameObject.SetActive` (reads private fields via the publicized assembly SE ships with). |
| H4 | Minimap fog without per-frame texture read-back | `GameMap.ApplyRadarMap()` (`GameMap.cs:1609`) | No | `OnRadarApply(byte[] bgra, int size, zoom, rotation)` before `SetPixelData`, plus a documented radar pixel <-> tile helper (the mapping is the real ask) |
| H5 | Live firing ranges (optional) | native, not Assembly-CSharp | n/a | `GameUnitManagerAPI.GetRangedAttackRange(eChimps)`, like `AssassinDetectionRange` |

With H1 alone, the tile part of M1 becomes trivial and exact. H2 is needed only for the frozen-building
part of the snapshot feature. H3 and H4 have hook-free workarounds.

## 6. Performance
- Fog grid `byte[640000]` (native coords) with generation stamps (no per-pass clear). Vision pass cost
  ~ units x pi*R^2. R=40 (~5k cells) x 500 own units ~ 2.5M writes ~ 5-15 ms on Mono **[estimate]**.
  Run it at 4-5 Hz off the main thread from the `OnTick` snapshot. Group units into 4x4 tile cells
  (one disc per occupied cell at max radius) and precompute disc row-spans. Structures go in a static
  layer rebuilt on building events.
- The main thread gets only the changed-tile diff. Overlay: rebuild affected on-screen row meshes (each
  ~ up to a few hundred quads). H1 route: refresh changed tiles individually.
- Unit hiding: O(1) grid lookup per rendered unit per frame inside the SE event.

## 7. Leaks outside the map view (scope for the author)
Battle SFX positioned in fog (`SFXManager`), the native hover tooltip/cursor, HUD panels and
`OnScreenText` warnings. These are out of scope for M1 and listed for later.

## 8. Risks
1. Radar mapping (native, undocumented) needs runtime calibration.
2. Ranges exist only through calibration until SE exposes them.
3. Overlay visual quality at fog edges on tall sprites (cosmetic). It can be removed later if H1/H2 land.
4. **[unverified]** The render buffer looks like a diff stream (a `file==0` record deletes an object,
   and native gets the camera bounds). None of the SE-only/overlay designs drop game records, so this
   only matters for H2.
5. SE version churn. Depend only on public SE API plus the few public `GameMap` reads above, and fail
   soft (log, disable the feature) if a member is missing.

## 9. First milestone (SE-only + overlay, zero game hooks)

**M1 - "vision darkening", single-player:**
1. BepInEx 5 plugin `CrusaderDEFogOfWar`, depends on SHCDESE (same csproj pattern as
   `crusader-de-tweaker-se28`), own TOML config: `Enabled`, `UpdateRateHz`=5, `VisionRadius`=30 (flat),
   `ExploredAlpha`=0.5, `UnexploredAlpha`=1.0.
2. `GameTimeManagerAPI.OnTick` every N ticks: snapshot alive own units (`QueryUnits`, Own, local player).
3. Worker: compute `state[800*800]` (0/1/2) and diff it.
4. Main thread: per-row overlay meshes (section 2) for on-screen rows, rebuilt on fog diff or camera move.
5. `OnUnitUnityVisualInterpolate`: hide enemy chimps on non-visible tiles, and call `SetSelectable(false)`
   for them.
6. Debug-only probe: `OnProjectileSpawn` range logger -> fills `VisionRadius` per type for M2.

Done when a skirmish shows black except around the lord and troops, grey explored areas, enemies
hidden and unclickable outside vision, no log errors, and a measured frame-time delta on a 400 map.

**Next:** M2 per-type radii from the calibration. M3 unit ghosts [overlay]. M4 radar fog
[overlay + calibration]. M5 frozen buildings (wait for H2 or accept "dimmed live" buildings). In
parallel: send Rawra the H1-H4 requests.
