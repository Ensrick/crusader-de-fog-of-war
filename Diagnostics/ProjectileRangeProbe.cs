// Debug probe ([Debug] ProbeProjectileRanges, off by default). READ-ONLY: for every projectile the game
// actually spawns (SE ProjectileR3EventHooks.OnProjectileSpawn, Post phase) it records the shooter's unit
// type and the shooter -> target distance, and logs min / median / max per type every 60 s.
// Distances are Euclidean in map tiles = world tiles / 8 (SE GameUnitManagerAPI: 1 local tile = 8 world
// tiles). The max per type approximates the firing range that per-unit vision will be based on.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using R3;
using SHCDESE.API;
using SHCDESE.EventAPI;
using SHCDESE.EventAPI.Projectiles;
using SHCDESE.Interop;

namespace CrusaderDEFogOfWar.Diagnostics
{
    public static class ProjectileRangeProbe
    {
        private const long SummaryIntervalMs = 60_000;
        private const int MaxSamplesPerType = 4000;

        private sealed class Bucket
        {
            public readonly List<float> Tiles = new List<float>();
            public int MaxRawWorld;
            public int Seen;
            public int MaxSourceElevation;
        }

        private static readonly object _lock = new object();
        private static readonly Dictionary<eChimps, Bucket> _buckets = new Dictionary<eChimps, Bucket>();
        private static readonly Stopwatch _clock = Stopwatch.StartNew();
        private static long _nextSummaryMs = SummaryIntervalMs;
        private static int _noShooter;
        private static bool _installed;
        private static bool _faulted;

        public static void Install()
        {
            if (_installed) return;
            try
            {
                ProjectileR3EventHooks.OnProjectileSpawn.Observable
                    .Where(a => a.Phase == EventHookPhase.Post)
                    .Subscribe(OnSpawn);
                _installed = true;
                Plugin.Logger.LogInfo("[Probe] Projectile range probe on (summary every 60 s, only when shots were fired).");
            }
            catch (Exception ex)
            {
                Plugin.Logger.LogWarning($"[Probe] Could not install the projectile range probe: {ex.Message}");
            }
        }

        // Runs on whatever thread SE raises the event on (native sim). Reads only.
        private static void OnSpawn(ProjectileSpawnEventArgs e)
        {
            if (_faulted) return;
            try
            {
                int dx = e.TargetWorldTileX - e.SourceWorldTileX;
                int dy = e.TargetWorldTileY - e.SourceWorldTileY;
                double world = Math.Sqrt((double)dx * dx + (double)dy * dy);
                bool summarize;
                lock (_lock)
                {
                    if (e.SourceUnitId > 0)
                    {
                        eChimps type = GameUnitManagerAPI.Instance.GetType(e.SourceUnitId);
                        if (!_buckets.TryGetValue(type, out var b)) _buckets[type] = b = new Bucket();
                        b.Seen++;
                        if (b.Tiles.Count < MaxSamplesPerType) b.Tiles.Add((float)(world / 8.0));
                        b.MaxRawWorld = Math.Max(b.MaxRawWorld, (int)Math.Round(world));
                        b.MaxSourceElevation = Math.Max(b.MaxSourceElevation, e.SourceElevation);
                    }
                    else _noShooter++;
                    summarize = _clock.ElapsedMilliseconds >= _nextSummaryMs;
                    if (summarize) _nextSummaryMs = _clock.ElapsedMilliseconds + SummaryIntervalMs;
                }
                if (summarize) Summarize();
            }
            catch (Exception ex)
            {
                _faulted = true;
                Plugin.Logger.LogWarning($"[Probe] Projectile range probe stopped after an error: {ex.Message}");
            }
        }

        private static void Summarize()
        {
            var sb = new StringBuilder("[Probe] Projectile ranges, last 60 s (tiles, shooter->target): ");
            lock (_lock)
            {
                if (_buckets.Count == 0 && _noShooter == 0) return;
                foreach (var kv in _buckets)
                {
                    var t = kv.Value.Tiles;
                    if (t.Count == 0) continue;
                    t.Sort();
                    sb.Append($"\n    {kv.Key}: n={kv.Value.Seen} min={t[0]:0.0} median={t[t.Count / 2]:0.0} max={t[t.Count - 1]:0.0} " +
                              $"(raw max {kv.Value.MaxRawWorld} world tiles, max shooter elevation {kv.Value.MaxSourceElevation})");
                }
                if (_noShooter > 0) sb.Append($"\n    (no shooter unit, e.g. towers/engines without a unit id): {_noShooter}");
                _buckets.Clear();
                _noShooter = 0;
            }
            Plugin.Logger.LogInfo(sb.ToString());
        }
    }
}
