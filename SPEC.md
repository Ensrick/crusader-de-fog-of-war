# Crusader DE Fog of War - design spec

Separate BepInEx mod for Stronghold Crusader: Definitive Edition, built on SHCDE-SE 2.8.0+,
with its own settings file. Author's design, 2026-09-23.

## Scope

- **Player-side only.** The fog changes what the human player sees. AI lords, their decisions,
  pathing and targeting are untouched (the AI keeps full information).
- Separate mod from Crusader DE Tweaker (own GUID, own config, own Nexus/Workshop page).

## Tile states

| State | When | What is shown |
|---|---|---|
| **Unexplored** | never inside the player's vision | black |
| **Explored, no vision** | seen before, not currently in vision | greyed out: the landscape is visible, and enemy units/buildings are shown **as they were last seen** (a remembered snapshot, not live) |
| **In vision** | inside the vision of at least one of the player's units | normal, live |

When vision of an area is lost it keeps showing what was last there until seen again.

## Vision

- **Units provide vision.** Structures provide little or none (setting, default small/zero).
- Vision radius per unit is based on **ranged-unit firing range, plus a margin beyond it**.
  On small maps that means very far sight.
- All radii configurable (global multiplier, margin, per-unit-type overrides, structure radius).

## Settings (own config file, all optional)

- Enable/disable; each tile state's look (black / grey intensity).
- Vision: base radius source (ranged firing range), margin, global multiplier, per-unit-type override, structure vision radius.
- Whether remembered snapshots show enemy units, buildings, or both.
- Minimap fogged too (on/off).
- Update rate (vision recompute frequency) for performance.
- Multiplayer behaviour: visual only per player; must never desync.

## Open questions (research spike, see docs/RESEARCH.md)

1. Where the Unity side renders the map, units, buildings and the minimap (Assembly-CSharp) and how to darken tiles / hide objects there.
2. Ranged firing range per unit type: where the game stores it (SE API or game data).
3. Tile/world coordinates: mapping between native tile ids (SE) and Unity render positions.
4. Performance of a per-tick vision update + overlay on the largest maps.
5. Multiplayer safety of a purely visual change.
