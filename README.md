# Crusader DE Fog of War

Player-side fog of war for Stronghold Crusader: Definitive Edition, as a BepInEx 5 plugin on the
SHCDE Script Extender 2.8.0+. Design: [SPEC.md](SPEC.md). Research notes: [docs/RESEARCH.md](docs/RESEARCH.md).

Status: 0.4.0 tints map tiles by fog state (black / darkened / normal) from a flat per-unit vision
radius, and hides units you do not own while they are outside your vision. Last-seen snapshots, minimap
fog and per-unit firing ranges come later (docs/RESEARCH.md section 9). The one game hook (the tile
colour detour) would move to a public SE API if Rawra adds it: draft request in
[docs/SE_API_REQUEST.md](docs/SE_API_REQUEST.md).

Known limits in 0.4.0:
- Allied units and neutral animals are hidden like enemies outside your vision; allies give you no vision yet.
- Projectiles, fire, building animations and animal effects in fog are drawn normally over the dark ground.
- The hovered tile shows without fog (the game's hover highlight skips the tile colour step).

## In-game test checklist (0.4.0)

`<game>\BepInEx\LogOutput.log` after starting a skirmish:
- `Crusader DE Fog of War 0.4.0 loading`, `[Fog] Tile tint hook installed on gameTile.setTileColour`,
  `[Units] Enemy unit hiding on (SE unit visual events).` and `ready: fog drawing on`.
  SE's own `Created detour [setTileColour]` line appears earlier; both hooks must be present.
- `[Vision] Session start (new game): map NNNxNNN, local player N`.
- Every 30 s once the game runs unpaused: `[Vision] N of your units see N tiles; explored N; N tiles changed this pass; N enemy units hidden; driver OnTick`.
  `driver main-thread poll` means SE's tick did not fire (report it).
- No `[Fog] ... failed`, `[Units] Error while ...` or `[Vision] Update failed` lines. If one appears, that
  part switches itself off and the map / units must look vanilla.

On screen:
- Map is black except a circle (radius BaseUnitVisionTiles + VisionMarginTiles, default 25 tiles) around each of your units, including the lord.
- Walk troops out: new ground turns normal; ground they leave turns darker (explored), never black again.
- Enemy units vanish outside your circles (no weapon, HP bar or flag left behind) and reappear inside them.
  Hovering where a hidden enemy stands shows no attack cursor; a drag-select there picks up nothing of theirs.
- Your own units are always shown, also on dark ground.
- Rotate the map (both directions) and scroll: fog stays on the same ground.
- SE ImGui heat maps (Debug grid / Logic info / Keep proximity): while one is on, its colours show without fog.
- Set `Enabled = false` in `BepInEx\config\CrusaderDEFogOfWar\CrusaderDEFogOfWar.cfg`, restart: vanilla map and units, log says `is disabled ... nothing installed`.
- Optional probes (`[Debug] ProbeRenderRecords` / `ProbeProjectileRanges` = true, restart):
  `[Probe] Render records, last 60 s: ...` (leave the camera still one minute, then scroll one minute, send both lines) and,
  after ranged combat, `[Probe] Projectile ranges, last 60 s ...` per unit type (these become the per-unit vision defaults).

Build: `dotnet build -c Release` (output `bin\Release\`). `GameDir` defaults to the Steam install (Directory.Build.props).
Install: copy `bin\Release\{CrusaderDEFogOfWar.dll, info.json}` to `<game>\BepInEx\plugins\CrusaderDEFogOfWar\` with the game closed.
Settings: `<game>\BepInEx\config\CrusaderDEFogOfWar\CrusaderDEFogOfWar.cfg` (created on first launch).

The mod never writes game state; the AI and multiplayer simulation are unaffected. The only changes are
what your screen draws and which hidden units your own clicks can reach.
