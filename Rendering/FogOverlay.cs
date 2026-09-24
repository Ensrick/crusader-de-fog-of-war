// Draws the fog as a plugin-owned overlay: no game method is hooked (docs/RESEARCH.md section 2).
//
// How it layers correctly: the game draws the map as one Tilemap per screen row, sortingOrder
// -20000 + row*49, and every unit/effect on that row sorts inside the same 49-wide band (+8..+45).
// We add one MeshRenderer per row at band + 48, so a row's fog covers that row's ground, buildings and
// units, and is itself covered by every row in front of it. Nothing of the game is modified; we only
// READ GameMap / GameMapTile / Tilemap data to place our own quads.
//
// Per non-visible tile we draw a black polygon (alpha 1 unexplored, ExploredDarkness explored):
//   - the tile diamond at the tile's drawn height,
//   - extended down by that height (covers the tile's own cliff faces; rows in front draw over the rest),
//   - extended up to the top of a tall tile sprite (buildings, cliff art).
// Known artifacts (accepted for M1): the upward extension is a rectangle, not the sprite outline, so at
// a fog edge it can darken bits of the visible row behind a fogged tall sprite; units and the cursor
// highlight are not tinted individually.
//
// Updating: rows containing a tile whose fog state changed are rebuilt (budgeted per frame), all rows on
// map rotation, plus a slow rolling rebuild so terrain height / new building art catches up.
// Fail-safe: any error logs once and removes the overlay for the rest of the game run.
using System;
using System.Collections.Generic;
using CrusaderDEFogOfWar.Config;
using CrusaderDEFogOfWar.Vision;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace CrusaderDEFogOfWar.Rendering
{
    public static class FogOverlay
    {
        private const int RowBand = 49;
        private const int RowBase = -20000;
        private const int RowOffset = 48;
        private const int RowsPerFrame = 48;      // dirty-row rebuild budget
        private const int RollingRowsPerFrame = 4; // background rebuild for height / art changes

        private static GameObject _root;
        private static Material _material;
        private static MeshFilter[] _rowMeshes;
        private static List<int>[] _rowCells;     // packed tilemap cell (x | y << 16) per screen row
        private static bool[] _rowDirty;
        private static readonly Queue<int> _dirtyQueue = new Queue<int>();
        private static int _builtForSize = -1;
        private static int _rollingRow;
        private static int _lastRotation = -1;
        private static bool _faulted;
        private static bool _loggedReady;
        private static int _sortingLayerId;
        private static int _layer;
        private static Vector3 _ex, _ey;

        // Reused per row build.
        private static readonly List<Vector3> _verts = new List<Vector3>(8192);
        private static readonly List<Color32> _colors = new List<Color32>(8192);
        private static readonly List<int> _tris = new List<int>(16384);

        public static bool Faulted => _faulted;

        /// <summary>Main thread. Mark rows touched by changed tiles (native indices from VisionGrid).</summary>
        public static void OnGridUpdated(VisionGrid grid, List<int> changed)
        {
            if (_faulted) return;
            try
            {
                if (!EnsureBuilt()) return;
                var map = GameMap.instance;
                int n = grid.Size;
                for (int k = 0; k < changed.Count; k++)
                {
                    int idx = changed[k];
                    map.mapGameTileToTilemapCoord(idx % n, idx / n, out int tx, out int ty);
                    GameMapTile mt = map.getMapTile(tx, ty);
                    if (mt != null) MarkDirty(mt.row);
                }
            }
            catch (Exception ex) { Fault("marking changed rows", ex); }
        }

        /// <summary>Main thread, every frame while a session runs.</summary>
        public static void Update()
        {
            if (_faulted) return;
            var grid = VisionTracker.Grid;
            if (grid == null) return;
            try
            {
                if (!EnsureBuilt()) return;

                int rot = (int)GameMap.instance.CurrentRotation();
                if (rot != _lastRotation)
                {
                    _lastRotation = rot;
                    MarkAllDirty();
                }

                for (int i = 0; i < RowsPerFrame && _dirtyQueue.Count > 0; i++)
                {
                    int r = _dirtyQueue.Dequeue();
                    _rowDirty[r] = false;
                    BuildRow(grid, r);
                }
                for (int i = 0; i < RollingRowsPerFrame; i++)
                {
                    _rollingRow = (_rollingRow + 1) % _rowCells.Length;
                    if (!_rowDirty[_rollingRow]) BuildRow(grid, _rollingRow);
                }
            }
            catch (Exception ex) { Fault("drawing the fog overlay", ex); }
        }

        /// <summary>Remove every overlay object (session end, Enabled switched off, or fault).</summary>
        public static void Clear()
        {
            try { if (_root != null) UnityEngine.Object.Destroy(_root); } catch { }
            _root = null;
            _rowMeshes = null;
            _rowCells = null;
            _rowDirty = null;
            _dirtyQueue.Clear();
            _builtForSize = -1;
            _lastRotation = -1;
        }

        private static void Fault(string where, Exception ex)
        {
            if (_faulted) return;
            _faulted = true;
            Plugin.Logger.LogError($"[Fog] Error while {where}; fog overlay is OFF for the rest of this game run (map renders normally). {ex}");
            Clear();
        }

        private static void MarkDirty(int row)
        {
            if ((uint)row >= (uint)_rowDirty.Length || _rowDirty[row]) return;
            _rowDirty[row] = true;
            _dirtyQueue.Enqueue(row);
        }

        private static void MarkAllDirty()
        {
            for (int r = 0; r < _rowDirty.Length; r++) MarkDirty(r);
        }

        // Create the per-row objects and the cell lists for the current map. Returns false while the game's
        // map objects are not ready yet (tried again next frame).
        private static bool EnsureBuilt()
        {
            int size = GameMap.tilemapSize;
            if (_root != null && _builtForSize == size) return true;

            var map = GameMap.instance;
            var tm = TilemapManager.instance;
            if (map == null || tm == null || tm.rowTileMaps == null || tm.rowTileMaps.Length < size + 1) return false;

            Clear();

            if (_material == null)
            {
                // Same shader the game uses for its own tile materials (spriteLoader.initPlainMaterial).
                var shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default") ?? Shader.Find("Sprites/Default");
                if (shader == null) throw new InvalidOperationException("no sprite shader found");
                _material = new Material(shader) { name = "FogOfWarOverlay", mainTexture = Texture2D.whiteTexture };
            }

            var refRenderer = tm.gameTileMap.GetComponent<TilemapRenderer>();
            _sortingLayerId = refRenderer != null ? refRenderer.sortingLayerID : 0;
            _layer = tm.gameTileMap.gameObject.layer;

            // Isometric cell basis from the game's own Tilemap (CellToWorld is linear in the cell index).
            Tilemap basis = tm.gameTileMap;
            Vector3 o = basis.CellToWorld(Vector3Int.zero);
            _ex = basis.CellToWorld(new Vector3Int(1, 0, 0)) - o;
            _ey = basis.CellToWorld(new Vector3Int(0, 1, 0)) - o;

            int rows = size + 1;
            _rowCells = new List<int>[rows];
            _rowDirty = new bool[rows];
            _rowMeshes = new MeshFilter[rows];
            for (int x = 1; x < size; x++)
                for (int y = 1; y < size; y++)
                {
                    GameMapTile mt = map.getMapTile(x, y);
                    if (mt == null || (uint)mt.row >= (uint)rows) continue;
                    (_rowCells[mt.row] ??= new List<int>()).Add(x | (y << 16));
                }

            _root = new GameObject("CrusaderDEFogOfWar.Overlay");
            UnityEngine.Object.DontDestroyOnLoad(_root);
            _builtForSize = size;
            _lastRotation = (int)map.CurrentRotation();
            MarkAllDirty();
            if (!_loggedReady)
            {
                _loggedReady = true;
                Plugin.Logger.LogInfo($"[Fog] Overlay ready: {rows} row layers, shader {_material.shader.name}, cell basis x={_ex} y={_ey}.");
            }
            return true;
        }

        private static void BuildRow(VisionGrid grid, int row)
        {
            var cells = _rowCells[row];
            if (cells == null) return;
            var map = GameMap.instance;

            _verts.Clear(); _colors.Clear(); _tris.Clear();
            float exploredAlpha = Mathf.Clamp01(FogSettings.ExploredDarkness.Value);
            Tilemap basis = TilemapManager.instance.gameTileMap;

            for (int i = 0; i < cells.Count; i++)
            {
                int tx = cells[i] & 0xFFFF, ty = cells[i] >> 16;
                GameMapTile mt = map.getMapTile(tx, ty);
                if (mt == null || mt.tileImage == null) continue; // nothing drawn here (off-map void)
                TileState st = grid.Get(mt.gameMapX, mt.gameMapY);
                if (st == TileState.Visible) continue;
                float a = st == TileState.Unexplored ? 1f : exploredAlpha;
                if (a <= 0f) continue;

                float h = mt.height;
                Vector3 b = basis.CellToWorld(new Vector3Int(tx, ty, 0));
                b.y += h;
                Vector3 bottom = b, right = b + _ex, left = b + _ey, top = b + _ex + _ey;
                float centreY = (bottom.y + top.y) * 0.5f;
                float spriteTop = centreY + mt.tileImage.bounds.max.y;
                float d = h > 0f ? h : 0f;

                var c = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(a * 255f));
                int v0 = _verts.Count;
                if (spriteTop > top.y + 0.01f)
                {
                    // tall: TL, TR, R, RB, B', LB, L
                    _verts.Add(new Vector3(left.x, spriteTop, b.z));
                    _verts.Add(new Vector3(right.x, spriteTop, b.z));
                }
                else
                {
                    _verts.Add(new Vector3(top.x, top.y, b.z));
                }
                _verts.Add(new Vector3(right.x, right.y, b.z));
                _verts.Add(new Vector3(right.x, right.y - d, b.z));
                _verts.Add(new Vector3(bottom.x, bottom.y - d, b.z));
                _verts.Add(new Vector3(left.x, left.y - d, b.z));
                _verts.Add(new Vector3(left.x, left.y, b.z));
                int count = _verts.Count - v0;
                for (int k = 0; k < count; k++) _colors.Add(c);
                // Convex polygon, clockwise on screen: triangle fan from the first vertex.
                for (int k = 1; k < count - 1; k++)
                {
                    _tris.Add(v0); _tris.Add(v0 + k); _tris.Add(v0 + k + 1);
                }
            }

            MeshFilter mf = _rowMeshes[row];
            if (_verts.Count == 0)
            {
                if (mf != null) mf.gameObject.SetActive(false);
                return;
            }
            if (mf == null)
            {
                var go = new GameObject("FogRow" + row) { layer = _layer };
                go.transform.SetParent(_root.transform, false);
                mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = new Mesh { name = "FogRow" + row };
                mf.sharedMesh.MarkDynamic();
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = _material;
                mr.sortingLayerID = _sortingLayerId;
                mr.sortingOrder = RowBase + row * RowBand + RowOffset;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                _rowMeshes[row] = mf;
            }
            else if (!mf.gameObject.activeSelf) mf.gameObject.SetActive(true);

            Mesh mesh = mf.sharedMesh;
            mesh.Clear();
            mesh.SetVertices(_verts);
            mesh.SetColors(_colors);
            mesh.SetTriangles(_tris, 0, true);
        }
    }
}
