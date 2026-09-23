# Crusader DE Fog of War

Player-side fog of war for Stronghold Crusader: Definitive Edition, as a BepInEx 5 plugin on the
SHCDE Script Extender 2.8.0+. Design: [SPEC.md](SPEC.md). Research notes: [docs/RESEARCH.md](docs/RESEARCH.md).

Status: 0.2.0 draws the fog on map tiles (black / darkened / normal) from a flat per-unit vision radius.
Units, animals and effects inside the fog are still drawn; hiding them, last-seen snapshots, minimap fog
and per-unit firing ranges come later (docs/RESEARCH.md section 9).

## In-game test checklist (0.2.0)

`<game>\BepInEx\LogOutput.log` after starting a skirmish:
- `Crusader DE Fog of War 0.2.0 loading` and `ready: fog drawing on`.
- `[Fog] Tile tint hook installed on gameTile.setTileColour` (SE's own line `Created detour [setTileColour]` appears earlier; both must be present).
- `[Vision] Session start (new game): map NNNxNNN, local player N`.
- Every 30 s: `[Vision] N of your units see N tiles; explored N; ... driver OnTick`. `driver main-thread poll` means SE's tick did not fire (report it).
- No `[Fog] ... failed` or `[Vision] Update failed` lines. If one appears, the fog switches itself off and the map must look vanilla.

On screen:
- Map is black except a circle (radius BaseUnitVisionTiles + VisionMarginTiles, default 25 tiles) around each of your units, including the lord.
- Walk troops out: new ground turns normal; ground they leave turns darker (explored), never black again.
- Buildings and cliff edges in fog are tinted with their tile; units and animals in fog are NOT hidden yet.
- Rotate the map (both directions) and scroll: fog stays on the same ground.
- SE ImGui heat maps (Debug grid / Logic info / Keep proximity): while one is on, its colours show without fog.
- Set `Enabled = false` in `BepInEx\config\CrusaderDEFogOfWar\CrusaderDEFogOfWar.cfg`, restart: vanilla map, log says `is disabled ... nothing installed`.
- Optional probes (`[Debug] ProbeRenderRecords` / `ProbeProjectileRanges` = true, restart): `[Probe] Render records, last 60 s: ...` and, after ranged combat, `[Probe] Projectile ranges, last 60 s ...` per unit type. For the render probe, leave the camera still for one minute and then scroll for one minute, and send both lines.

Build: `dotnet build -c Release` (output `bin\Release\`). `GameDir` defaults to the Steam install (Directory.Build.props).
Install: copy `bin\Release\{CrusaderDEFogOfWar.dll, info.json}` to `<game>\BepInEx\plugins\CrusaderDEFogOfWar\` with the game closed.
Settings: `<game>\BepInEx\config\CrusaderDEFogOfWar\CrusaderDEFogOfWar.cfg` (created on first launch).

The mod only reads game state; it never writes it, so the AI and multiplayer simulation are unaffected.
