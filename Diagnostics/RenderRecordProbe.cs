// Debug probe ([Debug] ProbeRenderRecords, off by default). READ-ONLY: counts the records in each render
// buffer the native engine hands to GameMap.processTestMap (21 shorts per record, column 0 = type:
// 0 tile, 1 org, 2 unit, 3 fly, 4 building anim, 5 cursor, 51/52/53 unit continuation, ...; see
// docs/RESEARCH.md section on the render pipeline) and logs a per-type summary every 60 s.
// Purpose: find out whether the engine re-sends idle on-screen objects every tick or only changes
// (decides how last-seen snapshots must be built). The buffer is never modified.
using System;
using System.Diagnostics;
using System.Reflection;
using System.Text;
using MonoMod.RuntimeDetour;

namespace CrusaderDEFogOfWar.Diagnostics
{
    public static class RenderRecordProbe
    {
        private delegate void ProcessTestMapDelegate(GameMap self, short[] sourceMap, int numElements, EngineInterface.PlayState state, byte[] radarMap);

        private const int RecordSize = 21;
        private const int MaxType = 256;
        private const long SummaryIntervalMs = 60_000;

        private static Hook _hook;
        private static ProcessTestMapDelegate _trampoline;
        private static bool _faulted;

        private static readonly long[] _total = new long[MaxType];
        private static readonly int[] _maxPerBuffer = new int[MaxType];
        private static readonly int[] _perBuffer = new int[MaxType];
        private static long _buffers;
        private static long _emptyBuffers;
        private static readonly Stopwatch _clock = Stopwatch.StartNew();
        private static long _nextSummaryMs = SummaryIntervalMs;

        public static void Install()
        {
            if (_hook != null) return;
            try
            {
                MethodInfo target = typeof(GameMap).GetMethod("processTestMap", BindingFlags.Public | BindingFlags.Instance,
                    null, new[] { typeof(short[]), typeof(int), typeof(EngineInterface.PlayState), typeof(byte[]) }, null);
                if (target == null)
                {
                    Plugin.Logger.LogWarning("[Probe] GameMap.processTestMap not found; render-record probe disabled.");
                    return;
                }
                _hook = new Hook(target, (ProcessTestMapDelegate)Detour);
                _trampoline = _hook.GenerateTrampoline<ProcessTestMapDelegate>();
                Plugin.Logger.LogInfo("[Probe] Render-record probe on (summary every 60 s).");
            }
            catch (Exception ex)
            {
                Plugin.Logger.LogWarning($"[Probe] Could not install the render-record probe: {ex.Message}");
                _hook = null;
                _trampoline = null;
            }
        }

        private static void Detour(GameMap self, short[] sourceMap, int numElements, EngineInterface.PlayState state, byte[] radarMap)
        {
            if (!_faulted)
            {
                try { Count(sourceMap, numElements); }
                catch (Exception ex)
                {
                    _faulted = true;
                    Plugin.Logger.LogWarning($"[Probe] Render-record probe stopped after an error: {ex.Message}");
                }
            }
            _trampoline(self, sourceMap, numElements, state, radarMap);
        }

        private static void Count(short[] map, int num)
        {
            if (map == null) return;
            int limit = map.Length / RecordSize;
            if (num < 0)
            {
                // Same convention as the game: a negative count means "until a record with type < 0".
                num = 0;
                while (num < limit && map[num * RecordSize] >= 0) num++;
            }
            num = Math.Min(num, limit);

            Array.Clear(_perBuffer, 0, MaxType);
            for (int i = 0; i < num; i++)
            {
                int t = map[i * RecordSize];
                if ((uint)t < MaxType) _perBuffer[t]++;
            }
            _buffers++;
            if (num == 0) _emptyBuffers++;
            for (int t = 0; t < MaxType; t++)
            {
                int c = _perBuffer[t];
                if (c == 0) continue;
                _total[t] += c;
                if (c > _maxPerBuffer[t]) _maxPerBuffer[t] = c;
            }

            if (_clock.ElapsedMilliseconds >= _nextSummaryMs)
            {
                _nextSummaryMs = _clock.ElapsedMilliseconds + SummaryIntervalMs;
                Summarize();
            }
        }

        private static void Summarize()
        {
            var sb = new StringBuilder();
            sb.Append($"[Probe] Render records, last 60 s: {_buffers} buffers ({_emptyBuffers} empty). type: total / avg per buffer / max per buffer ->");
            for (int t = 0; t < MaxType; t++)
            {
                if (_total[t] == 0) continue;
                double avg = _buffers > 0 ? (double)_total[t] / _buffers : 0;
                sb.Append($" [{t}: {_total[t]} / {avg:0.0} / {_maxPerBuffer[t]}]");
            }
            Plugin.Logger.LogInfo(sb.ToString());
            Array.Clear(_total, 0, MaxType);
            Array.Clear(_maxPerBuffer, 0, MaxType);
            _buffers = 0;
            _emptyBuffers = 0;
        }
    }
}
