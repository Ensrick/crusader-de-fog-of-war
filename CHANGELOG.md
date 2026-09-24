0.5.0 - Choice of fog method, allies never hidden (unreleased, 2026-09-23):

       - New setting [Look] FogMethod = TileTint | Overlay (default TileTint), read at game start.
         TileTint: the 0.2.0 tile colour tint (detour on gameTile.setTileColour, chained with SHCDE-SE's, skipped while an SE heat map is shown); the hook is installed only with this method.
         Overlay: the 0.3.0 plugin-drawn row overlay, no game hook (small artifacts next to tall buildings at fog edges).
       - Enemy unit hiding now never hides your own or ALLIED players' units (allied = same team in SE's team list; team 0 counts as no team). Enemies and neutral animals are still hidden outside your vision.
       - New setting [Vision] ShareAllyVision (default true): allied players' units also reveal the map for you.
       - The log lists the teams once per game and whenever they change: "[Vision] Teams (player:team, * = you or allied): ...".
       - ProbeRenderRecords only runs with FogMethod = TileTint (it hooks a game method); ProbeProjectileRanges works with both.

0.4.0 - Tile tint + enemy units hidden outside vision (unreleased, 2026-09-23):

       - Fog on the ground is the 0.2.0 tile tint again (gameTile.setTileColour detour chained with SHCDE-SE's; exact, no overlay artifacts). The 0.3.0 row overlay is removed.
       - Units you do not own are hidden while they stand outside your vision, together with their weapon, HP bar and flag sprites, and cannot be hovered, selected or targeted there (SE OnUnitUnityVisualInterpolate + SetSelectable). Your own units are never hidden. They reappear as soon as they are in vision; everything is restored at map unload, on an error, and when Enabled is switched off.
       - Enabled switched off while the game runs: fog tint removed on the next frame (full redraw), hidden units shown again; switched on again: fog resumes. Enabled = false at game start still installs nothing.
       - Probes unchanged from 0.2.0 ([Debug] ProbeRenderRecords, ProbeProjectileRanges; both off by default, read-only).
       - Known: allied units and neutral animals are hidden like enemies outside your vision, and allies give you no vision yet. Projectiles, fire, building animations and animals' effects in fog are drawn normally over the black/grey ground.
       - NOT YET: last-seen snapshots (ghosts / frozen buildings), minimap fog, per-unit firing-range vision, building vision.

0.3.0 - SE-only fog: overlay + enemy unit hiding (unreleased, superseded by 0.4.0, 2026-09-23):

       - (Superseded: the tile tint detour was kept after all; only the unit hiding carried over.)
       - Replaces the 0.2.0 tile-colour detour: this build hooks NO game method. Vision comes from SHCDE-SE data, the fog is drawn by the mod's own overlay, enemy units are hidden through SE's unit visual events.
       - Fog overlay: one layer per screen row, sorted just above that row's ground, buildings and units and below every row in front. Never seen = black, seen before = darkened by ExploredDarkness, in vision = clear. Rows are redrawn when fog changes, all rows on map rotation, plus a slow rolling redraw for terrain height and new building art.
       - Units you do not own are hidden while they stand outside your vision (with their weapon, HP bar and flag sprites) and cannot be hovered, selected or targeted there (SE SetSelectable). They reappear as soon as they are in vision again; everything is restored at map unload or when Enabled is switched off.
       - Removed the 0.2.0 render-record probe (it hooked a game method). ProbeProjectileRanges stays (read-only SE event, off by default).
       - Known overlay artifacts: at the fog edge a fogged tall building or cliff can darken a strip of the visible row behind it (the cover is a rectangle, not the sprite outline); the hovered-tile highlight and effects/animals/projectiles in fog are not covered individually.
       - NOT YET: last-seen snapshots (ghosts), minimap fog, per-unit firing-range vision, building vision, allied shared vision.

0.2.0 - Fog drawn on the map: tile tint (unreleased, superseded by 0.3.0, 2026-09-23):

       - (Superseded: the user chose SE-only over game hooks.) Tinted tiles through a detour on gameTile.setTileColour chained with SHCDE-SE's.
       - Map tiles are tinted by fog state: never seen = black, seen before = darkened by ExploredDarkness, in vision = normal. Only tiles whose state changed are redrawn (one full redraw when a game starts).
       - Hook on the game's tile colour method (gameTile.setTileColour), chained with SHCDE-SE's own detour on the same method (same MonoMod library). SE's heat-map visualizers are shown untouched while active.
       - Vision updates are now driven by SE's game tick (unit positions snapshotted on the sim tick, grid rebuilt on the main thread); falls back to polling if the tick does not fire.
       - Fix: the vision grid now uses the game's 800 x 800 tile coordinates on every map size (0.1.0 indexed by map size, which put vision in the wrong place on maps smaller than 800).
       - Fail-safe: any error in drawing logs once and switches the fog off (map renders normally). Enabled = false installs no hooks at all.
       - New [Debug] settings, both off by default and read-only: ProbeRenderRecords (render-list record counts per type, every 60 s) and ProbeProjectileRanges (shooter-to-target distance per unit type, min / median / max every 60 s).
       - NOT YET: hiding enemy units, last-seen snapshots, minimap fog, per-unit firing-range vision, building vision. Units standing in fog are still drawn (only the ground is tinted).

0.1.0 - Vision tracking skeleton (unreleased, 2026-09-23):

       - Plugin skeleton on SHCDE-SE 2.8.0 (hard dependency with a 2.8.0 floor in both the BepInEx attribute and info.json).
       - Settings file BepInEx\config\CrusaderDEFogOfWar\CrusaderDEFogOfWar.cfg: Enabled, vision radius (base + margin, multiplier, structure vision), look (explored darkness, remember enemy buildings / units, fog minimap), update interval, debug logging.
       - Per-tile vision grid for the local player (unexplored / explored / visible), rebuilt every UpdateIntervalSeconds from the local player's live units via read-only SE calls. Reset on new game, map load and save load.
       - NOT YET: fog rendering, per-unit firing-range vision, building vision, minimap. Explored area is not stored in saves.
