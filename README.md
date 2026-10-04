# Crusader DE Fog of War

> **ON HOLD since 2026-09-24.** 0.5.0 failed the author's test (the map went all black) and the plugin is uninstalled. The description below is what 0.5.0 was designed to do; the state, evidence and leads are in [docs/STATUS.md](docs/STATUS.md). Part of the Byzantine project; shared rules in ../shcde-byzantine-mod/CONVENTIONS.md.

Player-side fog of war for Stronghold Crusader: Definitive Edition, as a BepInEx 5 plugin on the
SHCDE Script Extender 2.8.0+. Design: [SPEC.md](SPEC.md). Research notes: [docs/RESEARCH.md](docs/RESEARCH.md).

Status: 0.5.0 draws fog of war from a flat per-unit vision radius (black = never seen, darkened = seen
before, normal = in vision) and hides enemy units outside your vision. Your own and allied units are never
hidden, and allies share their vision with you (setting). Last-seen snapshots, minimap fog and per-unit
firing ranges come later (docs/RESEARCH.md section 9).

Two fog methods, `[Look] FogMethod` (read at game start):
- `TileTint` (default): recolours the map tiles themselves. Exact. Uses one game hook
  (gameTile.setTileColour), stacked with the Script Extender's own hook on that method; while an SE heat
  map is shown, the fog tint is skipped. Would move to a public SE API if Rawra adds one
  ([docs/SE_API_REQUEST.md](docs/SE_API_REQUEST.md), draft, not filed).
- `Overlay`: the mod draws its own dark layer over each map row. No game hook. Known artifacts: at a fog
  edge a fogged tall building or cliff can darken a strip of visible ground just behind it.

Known limits in 0.5.0:
- Neutral animals are hidden like enemies outside your vision.
- Projectiles, fire and building animations in fog are drawn normally over the dark ground (TileTint)
  or dimmed with their row (Overlay).
- TileTint: the hovered tile shows without fog (the game's hover highlight skips the tile colour step).
- Allies are players on the same non-zero team in SE's team list. If the log's team line shows everyone
  on team 0 in a team game, allies are treated as enemies (report it).

## Deploy (game closed)

1. Make sure Stronghold Crusader DE is not running.
2. Back up the installed build: copy `<game>\BepInEx\plugins\CrusaderDEFogOfWar\{CrusaderDEFogOfWar.dll, info.json}`
   to `<game>\BepInEx\plugins_archive\CrusaderDEFogOfWar.bak.v<installed version>\` (the version is in the installed `info.json`).
3. Copy `bin\Release\{CrusaderDEFogOfWar.dll, info.json}` into `<game>\BepInEx\plugins\CrusaderDEFogOfWar\`.
4. Do not touch `<game>\BepInEx\config\`: new settings (FogMethod, ShareAllyVision) are added to the existing
   `CrusaderDEFogOfWar.cfg` with their defaults on the next launch.

## In-game test checklist (0.5.0)

`<game>\BepInEx\LogOutput.log` after starting a skirmish:
- `Crusader DE Fog of War 0.5.0 loading`, `[Units] Enemy unit hiding on (SE unit visual events).` and
  `ready: fog method TileTint (hook on gameTile.setTileColour)` (or `Overlay (no game hook)`).
- TileTint only: `[Fog] Tile tint hook installed on gameTile.setTileColour`, after SE's own `Created detour [setTileColour]`.
- Overlay only: `[Fog] Overlay ready: NNN row layers, shader ...` once the map is up.
- `[Vision] Session start (new game): map NNNxNNN, local player N` and `[Vision] Teams (player:team, * = you or allied): ...`.
- Every 30 s once the game runs unpaused: `[Vision] N of your units see N tiles; explored N; N tiles changed this pass; N enemy units hidden; driver OnTick`.
  `driver main-thread poll` means SE's tick did not fire (report it).
- No `[Fog] ... failed`, `[Fog] Error while ...`, `[Units] Error while ...` or `[Vision] Update failed` lines. If one
  appears, that part switches itself off and the map / units must look vanilla.

On screen (repeat with `FogMethod = Overlay` for the second method):
- Map is black except a circle (radius BaseUnitVisionTiles + VisionMarginTiles, default 25 tiles) around each of your units, including the lord.
- Walk troops out: new ground turns normal; ground they leave turns darker (explored), never black again.
- Enemy units vanish outside your circles (no weapon, HP bar or flag left behind) and reappear inside them.
  Hovering where a hidden enemy stands shows no attack cursor; a drag-select there picks up nothing of theirs.
- Your own units are always shown. In a team game, allied units are always shown and their surroundings are revealed too (ShareAllyVision = true).
- Rotate the map (both directions) and scroll: fog stays on the same ground.
- TileTint: SE ImGui heat maps (Debug grid / Logic info / Keep proximity) show their colours without fog while on.
- Overlay: no dark seams between rows in visible areas; hills, walls and tall buildings in fog fully covered.
- `Enabled = false` in `BepInEx\config\CrusaderDEFogOfWar\CrusaderDEFogOfWar.cfg`, restart: vanilla map and units, log says `is disabled ... nothing installed`.
- Optional probes (`[Debug] ProbeRenderRecords` (TileTint only) / `ProbeProjectileRanges` = true, restart):
  `[Probe] Render records, last 60 s: ...` (leave the camera still one minute, then scroll one minute, send both lines) and,
  after ranged combat, `[Probe] Projectile ranges, last 60 s ...` per unit type (these become the per-unit vision defaults).

Build: `dotnet build -c Release` (output `bin\Release\`). `GameDir` defaults to the Steam install (Directory.Build.props).
Settings: `<game>\BepInEx\config\CrusaderDEFogOfWar\CrusaderDEFogOfWar.cfg` (created on first launch).

The mod never writes game state; the AI and multiplayer simulation are unaffected. The only changes are
what your screen draws and which hidden units your own clicks can reach.
