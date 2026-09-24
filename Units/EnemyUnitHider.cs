// Hides enemy (and neutral) units while they stand outside the player's vision; the local player's and
// allied players' units are never hidden. Uses only
// SHCDE-SE: UnitR3EventHooks.OnUnitUnityVisualInterpolate fires every frame for every unit the game
// draws (SE detours GameMap.interpChimp, which GameMap.lerpChimps calls per unit per frame). We toggle
// the unit's GameObject (its weapon / HP bar / flag sprites are children, so they go with it) and make
// hidden units unselectable via GameUnitManagerAPI.SetSelectable, which SE applies to the selection /
// under-cursor lists of the native troop-selection INPUT call: the player cannot hover or target what
// they cannot see. Both are local-only: no simulation state is written, lockstep stays in sync.
//
// Restore paths: a unit that becomes visible again, OnUnitUnityVisualRemove (the game pools the sprite;
// the pool re-activates it on reuse), session end and Enabled switched off (RestoreAll).
using System;
using System.Collections.Generic;
using CrusaderDEFogOfWar.Vision;
using R3;
using SHCDESE.API;
using SHCDESE.EventAPI;
using SHCDESE.Interop;

namespace CrusaderDEFogOfWar.Units
{
    public static class EnemyUnitHider
    {
        private static readonly Dictionary<int, Chimp> _hidden = new Dictionary<int, Chimp>();
        private static bool _installed;
        private static bool _faulted;
        private static bool _paused;

        public static int HiddenCount => _hidden.Count;

        public static void Install()
        {
            if (_installed) return;
            try
            {
                UnitR3EventHooks.OnUnitUnityVisualInterpolate.Observable
                    .Where(a => a.Phase == EventHookPhase.Pre)
                    .Subscribe(a => OnInterpolate(a.Chimp));
                UnitR3EventHooks.OnUnitUnityVisualRemove.Observable
                    .Subscribe(a => OnRemove(a.Chimp));
                _installed = true;
                Plugin.Logger.LogInfo("[Units] Enemy unit hiding on (SE unit visual events).");
            }
            catch (Exception ex)
            {
                Plugin.Logger.LogError($"[Units] Could not subscribe to SE unit visual events ({ex.Message}); enemy units stay visible.");
            }
        }

        /// <summary>Stop hiding (Enabled switched off) or resume.</summary>
        public static void SetPaused(bool paused)
        {
            _paused = paused;
            if (paused) RestoreAll(reactivate: true);
        }

        private static unsafe void OnInterpolate(Chimp chimp)
        {
            if (_faulted || _paused || chimp == null) return;
            try
            {
                var grid = VisionTracker.Grid;
                int id = chimp.objectID;
                bool hide = false;
                if (grid != null)
                {
                    var units = GameUnitManagerAPI.Instance;
                    if (units.IsValidId(id) && units.TryGetUnitById(id, out GameUnit* u) && u != null)
                    {
                        int owner = u->r_ControllableForPlayerId;
                        // Never hide your own or allied units; enemies and neutral animals are hidden outside vision.
                        if (owner != VisionTracker.LocalPlayerId && !Alliances.IsFriendly(owner))
                            hide = grid.Get(u->r_CurrentTilePositionX, u->r_CurrentTilePositionY) != TileState.Visible;
                    }
                }

                bool isHidden = _hidden.ContainsKey(id);
                if (hide == isHidden) return;
                if (hide)
                {
                    _hidden[id] = chimp;
                    if (chimp.gameObject != null) chimp.gameObject.SetActive(false);
                    SetSelectable(id, false);
                }
                else
                {
                    _hidden.Remove(id);
                    if (chimp.gameObject != null) chimp.gameObject.SetActive(true);
                    SetSelectable(id, true);
                }
            }
            catch (Exception ex)
            {
                _faulted = true;
                Plugin.Logger.LogError($"[Units] Error while hiding units; unit hiding is OFF for the rest of this game run. {ex}");
                RestoreAll(reactivate: true);
            }
        }

        private static void OnRemove(Chimp chimp)
        {
            if (chimp == null) return;
            try
            {
                if (_hidden.Remove(chimp.objectID)) SetSelectable(chimp.objectID, true);
                // The GameObject stays inactive: the game pools it and ObjectPool re-activates it on reuse.
            }
            catch { }
        }

        /// <summary>
        /// Undo everything. reactivate=false at map unload: the game is clearing its sprites into the pool
        /// and must not see pooled objects switched back on.
        /// </summary>
        public static void RestoreAll(bool reactivate)
        {
            foreach (var kv in _hidden)
            {
                try
                {
                    if (reactivate && kv.Value != null && kv.Value.gameObject != null && kv.Value.objectID == kv.Key)
                        kv.Value.gameObject.SetActive(true);
                    SetSelectable(kv.Key, true);
                }
                catch { }
            }
            _hidden.Clear();
        }

        private static void SetSelectable(int id, bool selectable) =>
            GameUnitManagerAPI.Instance.SetSelectable(id, selectable);
    }
}
