// Owns the VisionGrid for the current session and refreshes it from SHCDE-SE data.
// READ-ONLY against the game: only SE getters are called, nothing is written, so the simulation,
// the AI and multiplayer lockstep see no difference.
//
// Driver: GameTimeManagerAPI.OnTick (fires inside the native sim loop, sim thread, not while paused)
// snapshots the local player's unit positions at most every UpdateIntervalSeconds. The main thread
// (Plugin.Update -> Tick) recomputes the grid from the newest snapshot and hands the changed tiles to
// the renderer. If OnTick never fires in the first seconds of a session, Tick falls back to taking the
// snapshot itself on the main thread (the 0.1.0 behaviour).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using CrusaderDEFogOfWar.Config;
using CrusaderDEFogOfWar.Rendering;
using SHCDESE.API;

namespace CrusaderDEFogOfWar.Vision
{
    public static class VisionTracker
    {
        public static VisionGrid Grid { get; private set; }
        public static int LocalPlayerId { get; private set; } = -1;
        public static bool Active => Grid != null;

        private const float SummaryIntervalSeconds = 30f;
        private const float OnTickGraceSeconds = 15f;

        private static float _nextSummary;
        private static float _sessionStart;
        private static float _nextFallbackPoll;
        private static bool _loggedError;
        private static bool _loggedTickError;
        private static bool _fallbackPolling;
        private static bool _firstPassDone;
        private static bool _tickSubscribed;

        // Sim thread writes, main thread takes. Swapped whole, never mutated after publishing.
        private static List<(int x, int y, int radius)> _pendingObservers;
        private static volatile bool _tickSeen;
        private static readonly Stopwatch _clock = Stopwatch.StartNew();
        private static long _nextSnapshotMs;
        private static int _lastObserverCount;
        private static readonly List<int> _changed = new List<int>(4096);

        /// <summary>Hook OnTick once (game start). Safe to call when disabled: then it does nothing.</summary>
        public static void Install()
        {
            if (_tickSubscribed) return;
            try
            {
                GameTimeManagerAPI.Instance.OnTick += OnSimTick;
                _tickSubscribed = true;
            }
            catch (Exception ex)
            {
                Plugin.Logger.LogWarning($"[Vision] Could not subscribe to GameTimeManagerAPI.OnTick ({ex.Message}); using main-thread polling.");
            }
        }

        /// <summary>Called from the session-start hooks (new game, map load, save load).</summary>
        public static void StartSession(string reason)
        {
            try
            {
                int size = GameTileManagerAPI.Instance.GetCurrentMapSize();
                LocalPlayerId = GamePlayerManagerAPI.Instance.GetLocalPlayerId();
                Alliances.Reset();
                Interlocked.Exchange(ref _pendingObservers, null);
                _tickSeen = false;
                _fallbackPolling = !_tickSubscribed;
                _firstPassDone = false;
                _loggedError = false;
                _loggedTickError = false;
                _nextSummary = 0f;
                _sessionStart = UnityEngine.Time.unscaledTime;
                _nextSnapshotMs = 0;
                Grid = size > 0 ? new VisionGrid() : null;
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
            Interlocked.Exchange(ref _pendingObservers, null);
        }

        // Sim thread. Only reads SE data; the recompute itself runs on the main thread.
        private static void OnSimTick(int tick)
        {
            if (Grid == null || !FogSettings.Enabled.Value) return;
            _tickSeen = true;
            long now = _clock.ElapsedMilliseconds;
            if (now < _nextSnapshotMs) return;
            _nextSnapshotMs = now + (long)(FogSettings.UpdateIntervalSeconds.Value * 1000f);
            try
            {
                Interlocked.Exchange(ref _pendingObservers, CollectObservers());
            }
            catch (Exception ex)
            {
                if (!_loggedTickError) Plugin.Logger.LogError($"[Vision] Unit snapshot failed (logged once per session): {ex}");
                _loggedTickError = true;
            }
        }

        /// <summary>Main thread, every frame (Plugin.Update).</summary>
        public static void Tick(float now)
        {
            var grid = Grid;
            if (grid == null) return;
            try
            {
                if (!_tickSeen && !_fallbackPolling && now - _sessionStart > OnTickGraceSeconds)
                {
                    _fallbackPolling = true;
                    Plugin.Logger.LogWarning($"[Vision] OnTick has not fired in {OnTickGraceSeconds:0} s (game paused, or SE tick unavailable); " +
                                             "polling units from the main thread until it does.");
                }
                if (_fallbackPolling && _tickSeen)
                {
                    _fallbackPolling = false;
                    Plugin.Logger.LogInfo("[Vision] OnTick is firing; main-thread polling off.");
                }
                if (_fallbackPolling && now >= _nextFallbackPoll)
                {
                    _nextFallbackPoll = now + FogSettings.UpdateIntervalSeconds.Value;
                    Interlocked.Exchange(ref _pendingObservers, CollectObservers());
                }

                var observers = Interlocked.Exchange(ref _pendingObservers, null);
                if (observers == null) return;

                _changed.Clear();
                grid.Recompute(observers, _changed);
                _lastObserverCount = observers.Count;
                if (Plugin.ActiveMethod == FogMethod.Overlay) FogOverlay.OnGridUpdated(grid, _changed);
                else FogRenderer.OnGridUpdated(grid, _changed, fullRefresh: !_firstPassDone);
                _firstPassDone = true;

                // Summary every 30 s so a normal session shows tracking is alive; every update only in debug.
                if (FogSettings.DebugLogging.Value || now >= _nextSummary)
                {
                    _nextSummary = now + SummaryIntervalSeconds;
                    Plugin.Logger.LogInfo($"[Vision] {_lastObserverCount} of your units see {grid.VisibleCount} tiles; explored {grid.ExploredCount}; " +
                                          $"{_changed.Count} tiles changed this pass; {Units.EnemyUnitHider.HiddenCount} enemy units hidden; driver {(_fallbackPolling ? "main-thread poll" : "OnTick")}.");
                }
            }
            catch (Exception ex)
            {
                if (!_loggedError) Plugin.Logger.LogError($"[Vision] Update failed (logged once per session): {ex}");
                _loggedError = true;
            }
        }

        private static List<(int x, int y, int radius)> CollectObservers()
        {
            var list = new List<(int x, int y, int radius)>(Math.Max(64, _lastObserverCount + 16));
            var units = GameUnitManagerAPI.Instance;
            // M1: one radius for every unit. Per-unit firing range + margin arrives once the ranges are measured (docs/RESEARCH.md).
            int radius = (int)Math.Round((FogSettings.BaseUnitVisionTiles.Value + FogSettings.VisionMarginTiles.Value) * FogSettings.VisionMultiplier.Value);
            int local = LocalPlayerId;
            Alliances.Refresh(local);
            bool shareAllies = FogSettings.ShareAllyVision.Value;
            foreach (int id in units.GetAllAliveUnits())
            {
                int owner = units.GetOwner(id);
                if (owner != local && !(shareAllies && Alliances.IsFriendly(owner))) continue;
                var p = units.GetCurrentLocalTilePosition(id);
                list.Add((p.X, p.Y, radius));
            }
            // StructureVisionTiles > 0: building positions are wired in a later version.
            return list;
        }
    }
}
