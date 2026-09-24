# Draft issue for SHCDE-SE (GitLab, rawra-stronghold-crusader/shcde-script-extender)

Status: DRAFT, not filed. The user decides whether and when to file it.

---

**Title:** Public tile/radar render hooks for fog-of-war mods

**Body:**

Building a player-side fog-of-war plugin on SE 2.8.0. Vision data, unit hiding (`OnUnitUnityVisualInterpolate`) and input filtering (`SetSelectable`) already work through the public API, so thank you for those. The exact map tint currently needs our own MonoMod detour on `gameTile.setTileColour`, stacked on SE's detour and checking SE's visualizer flags so the heat maps stay untouched; the hook-free alternative is a per-row overlay mesh with edge artifacts. These are the hooks that would let fog mods use the public API instead:

- **H1** `gameTile.setTileColour(GameMapTile, Vector3Int, int)`: SE already detours this for the ImGui visualizers (`GameTile_Hooks.cs`). Request: a public colour-modifier callback `(tileX, tileY, Color) -> Color`, plus a public per-tile `RefreshTileVisual(x, y)` that wraps `TilemapManager.triggerTMTileRefresh`. Today the only refresh is `triggerTMFullRefresh`, which redraws all 801 row tilemaps.
- **H2** `gameTile.GetTileData`: a sprite-override callback, to show buildings "as last seen".
- **H3** `GameMap.addUpdateBuildingAnim / addUpdateFly / addUpdateOrg / addUpdatePixie`: spawn/update events like `OnUnitUnityVisualSpawn`.
- **H4** `GameMap.ApplyRadarMap`: a pre-apply event with the BGRA buffer, plus a radar pixel <-> tile helper.
- **H5** (optional) Per-unit ranged firing range getter, like `AssassinDetectionRange`.

None of these write simulation state, so they are lockstep-safe.
