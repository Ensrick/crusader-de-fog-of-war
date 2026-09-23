// Per-tile fog state for the LOCAL player only. Pure data: no game writes, so the AI and the
// simulation are unaffected (SPEC.md "Scope"). The renderer reads States; Recompute() owns it.
//
// Indexing is in NATIVE tile coordinates, which always span 800 x 800: the playable map is a diamond
// of Manhattan radius mapSize/2 centred on (400,400) (SE GameTileManagerAPI.IsTileInsideMapBounds).
// Unit positions (SE local tiles) and GameMapTile.gameMapX/Y both use this space, so the grid is
// map-size and map-rotation independent.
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
        public const int NativeSize = 800;

        public int Size { get; }
        public TileState[] States { get; }
        public int VisibleCount { get; private set; }
        public int ExploredCount => _everSeen - VisibleCount;

        private readonly TileState[] _prev;
        private int _everSeen;
        // Bounding box of the tiles that were Visible after the last pass (empty when x0 > x1).
        private int _vx0 = 1, _vx1 = 0, _vy0 = 1, _vy1 = 0;

        public VisionGrid(int size = NativeSize)
        {
            if (size <= 0) throw new ArgumentOutOfRangeException(nameof(size));
            Size = size;
            States = new TileState[size * size];
            _prev = new TileState[size * size];
        }

        public TileState Get(int x, int y) =>
            (uint)x < (uint)Size && (uint)y < (uint)Size ? States[y * Size + x] : TileState.Unexplored;

        /// <summary>
        /// Rebuild vision from the given observers (tile x, tile y, radius in tiles).
        /// Previously Visible tiles decay to Explored; Explored never returns to Unexplored.
        /// Indices (y * Size + x) of tiles whose state changed are appended to <paramref name="changed"/>.
        /// Only the union of the old and new visible bounding boxes is touched, so the cost follows the
        /// size of the vision area, not the map.
        /// </summary>
        public void Recompute(IReadOnlyList<(int x, int y, int radius)> observers, List<int> changed)
        {
            var s = States;
            int n = Size;

            // New bounding box from the observers' discs.
            int nx0 = n, nx1 = -1, ny0 = n, ny1 = -1;
            for (int i = 0; i < observers.Count; i++)
            {
                var (ox, oy, r) = observers[i];
                if (r <= 0) continue;
                nx0 = Math.Min(nx0, Math.Max(0, ox - r)); nx1 = Math.Max(nx1, Math.Min(n - 1, ox + r));
                ny0 = Math.Min(ny0, Math.Max(0, oy - r)); ny1 = Math.Max(ny1, Math.Min(n - 1, oy + r));
            }

            // Union with the previous visible box = every tile that can change this pass.
            int ux0 = Math.Min(nx0, _vx0), ux1 = Math.Max(nx1, _vx1);
            int uy0 = Math.Min(ny0, _vy0), uy1 = Math.Max(ny1, _vy1);
            if (ux0 > ux1 || uy0 > uy1) { VisibleCount = 0; return; }

            for (int y = uy0; y <= uy1; y++)
                Array.Copy(s, y * n + ux0, _prev, y * n + ux0, ux1 - ux0 + 1);

            for (int y = _vy0; y <= _vy1; y++)
            {
                int row = y * n;
                for (int x = _vx0; x <= _vx1; x++)
                    if (s[row + x] == TileState.Visible) s[row + x] = TileState.Explored;
            }

            for (int i = 0; i < observers.Count; i++)
            {
                var (ox, oy, r) = observers[i];
                if (r <= 0) continue;
                int r2 = r * r;
                int y0 = Math.Max(0, oy - r), y1 = Math.Min(n - 1, oy + r);
                for (int y = y0; y <= y1; y++)
                {
                    int dy = y - oy;
                    int span = (int)Math.Sqrt(r2 - dy * dy);
                    int x0 = Math.Max(0, ox - span), x1 = Math.Min(n - 1, ox + span);
                    int row = y * n;
                    for (int x = x0; x <= x1; x++) s[row + x] = TileState.Visible;
                }
            }

            int vis = 0;
            for (int y = uy0; y <= uy1; y++)
            {
                int row = y * n;
                for (int x = ux0; x <= ux1; x++)
                {
                    int i = row + x;
                    TileState now = s[i], was = _prev[i];
                    if (now == TileState.Visible) vis++;
                    if (now == was) continue;
                    if (was == TileState.Unexplored) _everSeen++;
                    changed.Add(i);
                }
            }
            VisibleCount = vis;
            _vx0 = nx0; _vx1 = nx1; _vy0 = ny0; _vy1 = ny1;
        }
    }
}
