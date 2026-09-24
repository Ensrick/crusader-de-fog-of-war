# Crusader DE Fog of War

Player-side fog of war for Stronghold Crusader: Definitive Edition, as a BepInEx 5 plugin on the
SHCDE Script Extender 2.8.0+. Design: [SPEC.md](SPEC.md). Research notes: [docs/RESEARCH.md](docs/RESEARCH.md).

Status: 0.3.0 draws the fog as the mod's own overlay (black / darkened / clear) from a flat per-unit
vision radius, and hides units you do not own while they are outside your vision. It hooks no game
method: vision comes from SHCDE-SE data, units are hidden through SE's unit events. Last-seen snapshots,
minimap fog and per-unit firing ranges come later (docs/RESEARCH.md section 9). SE features that would
make the fog exact are drafted in [docs/SE_API_REQUEST.md](docs/SE_API_REQUEST.md).

Known overlay artifacts (by design in 0.3.0):
- At a fog edge, a fogged tall building or cliff can darken a strip of the visible ground just behind it
  (the cover is a rectangle up to the sprite's top, not its outline).
- Animals' shadows, projectiles, fire and building animations in the fog are covered only by the fog
  layer of their own row; when that layer is the grey "explored" tint they show through dimmed.
- Units of allies and neutral animals are treated like enemies (hidden outside your vision) and do not
  give you vision.

## In-game test checklist (0.3.0)

`<game>\BepInEx\LogOutput.log` after starting a skirmish:
- `Crusader DE Fog of War 0.3.0 loading` and `ready (no game hooks; SE data + overlay)`.
- `[Units] Enemy unit hiding on (SE unit visual events).`
- `[Vision] Session start (new game): map NNNxNNN, local player N`.
- `[Fog] Overlay ready: NNN row layers, shader Universal Render Pipeline/2D/Sprite-Unlit-Default, cell basis ...`.
- Every 30 s: `[Vision] N of your units see N tiles; explored N; N tiles changed this pass; N other units hidden; driver OnTick`.
  `driver main-thread poll` means SE's tick did not fire (report it).
- No `[Fog] Error while ...`, `[Units] Error while ...` or `[Vision] Update failed` lines. If one appears, that
  part switches itself off and the map / units must look vanilla.

On screen:
- Map is black except a circle (radius BaseUnitVisionTiles + VisionMarginTiles, default 25 tiles) around each of your units, including the lord.
- Walk troops out: new ground clears; ground they leave turns dark grey (explored), never black again.
- Enemy units (and animals) vanish when they are outside your circles, reappear inside them. Hovering the
  spot where a hidden enemy stands shows no attack cursor, and a drag-select over it selects nothing of theirs.
- Your own units, buildings and ground inside vision look exactly vanilla (no dark seams between rows).
- Hills, walls and tall buildings in fog are fully covered (report any bright slivers with a screenshot position).
- Rotate the map (both directions) and scroll: fog stays on the same ground within a second.
- Set `Enabled = false` in `BepInEx\config\CrusaderDEFogOfWar\CrusaderDEFogOfWar.cfg`, restart: vanilla map and units, log says `is disabled ... nothing installed`.
- Optional probe (`[Debug] ProbeProjectileRanges = true`, restart): after ranged combat, `[Probe] Projectile ranges, last 60 s ...` lists min / median / max tiles per unit type. Send those lines; they become the per-unit vision defaults.

Build: `dotnet build -c Release` (output `bin\Release\`). `GameDir` defaults to the Steam install (Directory.Build.props).
Install: copy `bin\Release\{CrusaderDEFogOfWar.dll, info.json}` to `<game>\BepInEx\plugins\CrusaderDEFogOfWar\` with the game closed.
Settings: `<game>\BepInEx\config\CrusaderDEFogOfWar\CrusaderDEFogOfWar.cfg` (created on first launch).

The mod never writes game state; the AI and multiplayer simulation are unaffected. The only changes are
what your screen draws and which hidden units your own clicks can reach.
