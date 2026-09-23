// Per-tile fog state for the LOCAL player only. Pure data: no game writes, so the AI and the
// simulation are unaffected (SPEC.md "Scope"). The renderer reads States; Recompute() owns it.
using System;
using System.Collections.Generic;

namespace CrusaderDEFogOfWar.Vision
{
    public enum TileState : byte
    {
        Unexplored = 0, // never seen: black
        Explored = 1,   // seen before, no vision now: greyed, last-seen snapshot
        Visible = 2,    // inside a unit's vision now: live
    }

    public sealed class VisionGrid
    {
        public int Size { get; }
        public TileState[] States { get; }
        public int VisibleCount { get; private set; }
        public int ExploredCount { get; private set; }

        public VisionGrid(int size)
        {
            if (size <= 0) throw new ArgumentOutOfRangeException(nameof(size));
            Size = size;
            States = new TileState[size * size];
        }

        public TileState Get(int x, int y) =>
            (uint)x < (uint)Size && (uint)y < (uint)Size ? States[y * Size + x] : TileState.Unexplored;

        /// <summary>
        /// Rebuild vision from the given observers (tile x, tile y, radius in tiles).
        /// Previously Visible tiles decay to Explored; Explored never returns to Unexplored.
        /// </summary>
        public void Recompute(IEnumerable<(int x, int y, int radius)> observers)
        {
            var s = States;
            for (int i = 0; i < s.Length; i++)
                if (s[i] == TileState.Visible) s[i] = TileState.Explored;

            foreach (var (ox, oy, r) in observers)
            {
                if (r <= 0) continue;
                int r2 = r * r;
                int y0 = Math.Max(0, oy - r), y1 = Math.Min(Size - 1, oy + r);
                for (int y = y0; y <= y1; y++)
                {
                    int dy = y - oy;
                    int span = (int)Math.Sqrt(r2 - dy * dy);
                    int x0 = Math.Max(0, ox - span), x1 = Math.Min(Size - 1, ox + span);
                    int row = y * Size;
                    for (int x = x0; x <= x1; x++) s[row + x] = TileState.Visible;
                }
            }

            int vis = 0, exp = 0;
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == TileState.Visible) vis++;
                else if (s[i] == TileState.Explored) exp++;
            }
            VisibleCount = vis;
            ExploredCount = exp;
        }
    }
}
