0.2.0 - Fog drawn on the map: tile tint (unreleased, 2026-09-23):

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
