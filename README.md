# Crusader DE Fog of War

Player-side fog of war for Stronghold Crusader: Definitive Edition, as a BepInEx 5 plugin on the
SHCDE Script Extender 2.8.0+. Design: [SPEC.md](SPEC.md). Research notes: [docs/RESEARCH.md](docs/RESEARCH.md).

Status: 0.1.0 tracks vision only (no fog drawn yet).

Build: `dotnet build -c Release` (output `bin\Release\`). `GameDir` defaults to the Steam install (Directory.Build.props).
Install: copy `bin\Release\{CrusaderDEFogOfWar.dll, info.json}` to `<game>\BepInEx\plugins\CrusaderDEFogOfWar\` with the game closed.
Settings: `<game>\BepInEx\config\CrusaderDEFogOfWar\CrusaderDEFogOfWar.cfg` (created on first launch).

The mod only reads game state; it never writes it, so the AI and multiplayer simulation are unaffected.
