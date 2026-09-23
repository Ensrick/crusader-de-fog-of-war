0.1.0 - Vision tracking skeleton (unreleased, 2026-09-23):

       - Plugin skeleton on SHCDE-SE 2.8.0 (hard dependency with a 2.8.0 floor in both the BepInEx attribute and info.json).
       - Settings file BepInEx\config\CrusaderDEFogOfWar\CrusaderDEFogOfWar.cfg: Enabled, vision radius (base + margin, multiplier, structure vision), look (explored darkness, remember enemy buildings / units, fog minimap), update interval, debug logging.
       - Per-tile vision grid for the local player (unexplored / explored / visible), rebuilt every UpdateIntervalSeconds from the local player's live units via read-only SE calls. Reset on new game, map load and save load.
       - NOT YET: fog rendering, per-unit firing-range vision, building vision, minimap. Explored area is not stored in saves.
