// Owns the VisionGrid for the current session and refreshes it from SHCDE-SE data.
// READ-ONLY against the game: only SE getters are called, nothing is written, so the simulation,
// the AI and multiplayer lockstep see no difference.
using System;
using System.Collections.Generic;
using CrusaderDEFogOfWar.Config;
using SHCDESE.API;

namespace CrusaderDEFogOfWar.Vision
{
    public static class VisionTracker
    {
        public static VisionGrid Grid { get; private set; }
        public static int LocalPlayerId { get; private set; } = -1;
        public static bool Active => Grid != null;

        private static float _nextUpdate;
        private static float _nextSummary;
        private const float SummaryIntervalSeconds = 30f;
        private static bool _loggedError;
        private static readonly List<(int x, int y, int radius)> _observers = new List<(int, int, int)>(512);

        /// <summary>Called from the session-start hooks (new game, map load, save load).</summary>
        public static void StartSession(string reason)
        {
            try
            {
                int size = GameTileManagerAPI.Instance.GetCurrentMapSize();
                LocalPlayerId = GamePlayerManagerAPI.Instance.GetLocalPlayerId();
                Grid = size > 0 ? new VisionGrid(size) : null;
                _nextUpdate = 0f;
                _nextSummary = 0f;
                _loggedError = false;
                Plugin.Logger.LogInfo($"[Vision] Session start ({reason}): map {size}x{size}, local player {LocalPlayerId}. " +
                                      "Explored area starts empty (it is not stored in saves yet).");
            }
            catch (Exception ex)
            {
                Grid = null;
                Plugin.Logger.LogError($"[Vision] Could not start a session ({reason}): {ex.Message}");
            }
        }

        public static void EndSession(string reason)
        {
            if (Grid != null) Plugin.Logger.LogInfo($"[Vision] Session end ({reason}).");
            Grid = null;
            LocalPlayerId = -1;
        }

        /// <summary>Called every frame from Plugin.Update; recomputes at most every UpdateIntervalSeconds.</summary>
        public static void Tick(float now)
        {
            if (Grid == null || !FogSettings.Enabled.Value || now < _nextUpdate) return;
            _nextUpdate = now + FogSettings.UpdateIntervalSeconds.Value;
            try
            {
                CollectObservers();
                Grid.Recompute(_observers);
                // Summary every 30 s so a normal session shows tracking is alive; every update only in debug.
                if (FogSettings.DebugLogging.Value || now >= _nextSummary)
                {
                    _nextSummary = now + SummaryIntervalSeconds;
                    Plugin.Logger.LogInfo($"[Vision] {_observers.Count} of your units see {Grid.VisibleCount} tiles; explored {Grid.ExploredCount} of {Grid.Size * Grid.Size}.");
                }
            }
            catch (Exception ex)
            {
                if (!_loggedError) Plugin.Logger.LogError($"[Vision] Update failed (logged once per session): {ex}");
                _loggedError = true;
            }
        }

        private static void CollectObservers()
        {
            _observers.Clear();
            var units = GameUnitManagerAPI.Instance;
            // 0.1.0: one radius for every unit. Per-unit firing range + margin arrives once the ranges are located (docs/RESEARCH.md).
            int radius = (int)Math.Round((FogSettings.BaseUnitVisionTiles.Value + FogSettings.VisionMarginTiles.Value) * FogSettings.VisionMultiplier.Value);
            foreach (int id in units.GetAllAliveUnits())
            {
                if (units.GetOwner(id) != LocalPlayerId) continue;
                var p = units.GetCurrentLocalTilePosition(id);
                _observers.Add((p.X, p.Y, radius));
            }
            // StructureVisionTiles > 0: building positions are wired in a later version.
        }
    }
}
