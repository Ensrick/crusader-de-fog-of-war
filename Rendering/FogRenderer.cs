// Draws the fog by tinting map tiles: unexplored = black, explored = darkened by ExploredDarkness,
// visible = untouched. Everything here is Unity-side colour only; nothing reaches the simulation.
//
// Hook: gameTile.setTileColour(GameMapTile tile, Vector3Int location, int light) (private). The game calls
// it from gameTile.GetTileData for every tile sprite (z=0) and cliff edge (z=1) it (re)draws, and it
// ends with tile.tilemapRef.SetColor(location, shade). We run the original, then multiply that colour.
//
// Chaining with SHCDE-SE: SE detours the same method (ManagedHooks/GameTile_Hooks.cs, created at SE load
// via ManagedDetour = MonoMod.RuntimeDetour.Hook). We use MonoMod.RuntimeDetour.Hook from the same
// BepInEx\core assembly, so MonoMod's DetourManager stacks both detours on one method instead of one
// overwriting the other. Ours is installed later (LibraryLoaded, after SE's Awake), so it is the outer
// one: our trampoline calls SE's hook, which calls the game (or applies SE's heat-map colour). While
// any SE tile visualizer is active we skip the tint, so SE's heat maps always show unmodified.
//
// Fail-safe: any exception logs once, turns the tint off for the rest of the process and redraws all
// tiles so no stale fog remains. If the hook cannot be installed, the game renders as vanilla.
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using CrusaderDEFogOfWar.Config;
using CrusaderDEFogOfWar.Vision;
using MonoMod.RuntimeDetour;
using UnityEngine;

namespace CrusaderDEFogOfWar.Rendering
{
    public static class FogRenderer
    {
        private delegate void SetTileColourDelegate(gameTile self, GameMapTile tile, Vector3Int location, int light);

        // Above this many changed tiles in one pass, one full redraw is cheaper than per-tile refreshes.
        private const int FullRefreshThreshold = 40000;

        private static Hook _hook;
        private static SetTileColourDelegate _trampoline;
        private static volatile bool _faulted;
        private static volatile bool _pendingClearRefresh;
        private static bool _seVisualizerCheckBroken;

        public static bool Installed => _hook != null;

        public static void Install()
        {
            if (_hook != null) return;
            try
            {
                MethodInfo target = typeof(gameTile).GetMethod("setTileColour", BindingFlags.NonPublic | BindingFlags.Instance,
                    null, new[] { typeof(GameMapTile), typeof(Vector3Int), typeof(int) }, null);
                if (target == null)
                {
                    Plugin.Logger.LogError("[Fog] gameTile.setTileColour(GameMapTile, Vector3Int, int) not found (game update?). Fog drawing disabled; the map renders normally.");
                    return;
                }
                _hook = new Hook(target, (SetTileColourDelegate)Detour);
                _trampoline = _hook.GenerateTrampoline<SetTileColourDelegate>();
                Plugin.Logger.LogInfo("[Fog] Tile tint hook installed on gameTile.setTileColour (chained with SHCDE-SE's detour).");
            }
            catch (Exception ex)
            {
                Plugin.Logger.LogError($"[Fog] Could not install the tile tint hook ({ex.Message}). Fog drawing disabled; the map renders normally.");
                try { _hook?.Dispose(); } catch { }
                _hook = null;
                _trampoline = null;
            }
        }

        private static void Detour(gameTile self, GameMapTile tile, Vector3Int location, int light)
        {
            var tramp = _trampoline;
            if (tramp == null) return; // only during the install microsecond, before any map is drawn
            tramp(self, tile, location, light);

            if (_faulted || !FogSettings.Enabled.Value) return;
            var grid = VisionTracker.Grid;
            if (grid == null || tile == null) return;
            try
            {
                if (SeVisualizerActive()) return;
                TileState state = grid.Get(tile.gameMapX, tile.gameMapY);
                if (state == TileState.Visible) return;
                float f = state == TileState.Unexplored ? 0f : 1f - FogSettings.ExploredDarkness.Value;
                var tilemap = tile.tilemapRef;
                if (tilemap == null) return;
                Color c = tilemap.GetColor(location);
                tilemap.SetColor(location, new Color(c.r * f, c.g * f, c.b * f, c.a));
            }
            catch (Exception ex)
            {
                Fault("tile tint", ex);
            }
        }

        // Separate, non-inlined: if a future SE renames the visualizers, only this check breaks (logged once)
        // and the fog keeps working; SE's heat maps would then show fog-tinted.
        private static bool SeVisualizerActive()
        {
            if (_seVisualizerCheckBroken) return false;
            try { return AnySeVisualizerActive(); }
            catch (Exception ex)
            {
                _seVisualizerCheckBroken = true;
                Plugin.Logger.LogWarning($"[Fog] Cannot read SHCDE-SE visualizer state ({ex.GetType().Name}); SE heat maps will show with fog tint.");
                return false;
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool AnySeVisualizerActive()
        {
            var a = SHCDESE.ImMenu.Visualizers.DebugGridVisualizer.Instance;
            if (a != null && a.IsActive) return true;
            var b = SHCDESE.ImMenu.Visualizers.LogicDebugInfoVisualizer.Instance;
            if (b != null && b.IsActive) return true;
            var c = SHCDESE.ImMenu.Visualizers.KeepProximityVisualizer.Instance;
            return c != null && c.IsActive;
        }

        /// <summary>Main thread. Redraw the tiles whose fog state changed (or everything on a session's first pass).</summary>
        public static void OnGridUpdated(VisionGrid grid, List<int> changed, bool fullRefresh)
        {
            if (_hook == null || _faulted) return;
            try
            {
                var tm = TilemapManager.instance;
                var map = GameMap.instance;
                if (tm == null || map == null) return;

                if (fullRefresh || changed.Count > FullRefreshThreshold)
                {
                    tm.triggerTMFullRefresh();
                    return;
                }

                int n = grid.Size;
                for (int k = 0; k < changed.Count; k++)
                {
                    int idx = changed[k];
                    map.mapGameTileToTilemapCoord(idx % n, idx / n, out int tx, out int ty);
                    GameMapTile mt = map.getMapTile(tx, ty);
                    if (mt == null) continue;
                    // chevronChanged makes endTileRefresh redraw the cliff edge (z=1) as well as the tile (z=0).
                    mt.chevronChanged = true;
                    tm.triggerTMTileRefresh(new Vector2Int(tx, ty), mt.row, mt.column);
                }
            }
            catch (Exception ex)
            {
                Fault("tile refresh", ex);
            }
        }

        /// <summary>Queue one full redraw on the next frame (Enabled switched at runtime).</summary>
        public static void RequestFullRedraw() => _pendingClearRefresh = true;

        /// <summary>Main thread, every frame (Plugin.Update): performs a queued full redraw (after a fault or an Enabled switch).</summary>
        public static void Update()
        {
            if (!_pendingClearRefresh) return;
            _pendingClearRefresh = false;
            try
            {
                var tm = TilemapManager.instance;
                if (tm != null) tm.triggerTMFullRefresh();
            }
            catch (Exception ex) { Plugin.Logger.LogError($"[Fog] Clean redraw after fault failed: {ex.Message}"); }
        }

        private static void Fault(string where, Exception ex)
        {
            if (_faulted) return;
            _faulted = true;
            Plugin.Logger.LogError($"[Fog] {where} failed; fog drawing is OFF for the rest of this game run (map renders normally). {ex}");
            // Not inline: a fault can happen inside the game's own tile refresh (GetTileData), where a full redraw would re-enter it.
            _pendingClearRefresh = true;
        }
    }
}
