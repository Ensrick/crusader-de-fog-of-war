// BepInEx entry point. Init order follows the SHCDE-SE rules: subscribe in Awake, touch game APIs only
// after LibraryLoaded, and only READ session state inside the session hooks. No game-state writes. The fog
// is drawn by one of two methods ([Look] FogMethod, read at start): TileTint (one detour on
// gameTile.setTileColour, chained with SE's; the default) or Overlay (plugin-owned row meshes, no game
// hook). Enemy units are hidden through SE's unit visual events + SetSelectable (local input only).
using BepInEx;
using BepInEx.Logging;
using CrusaderDEFogOfWar.Config;
using CrusaderDEFogOfWar.Diagnostics;
using CrusaderDEFogOfWar.Rendering;
using CrusaderDEFogOfWar.Units;
using CrusaderDEFogOfWar.Vision;
using R3;
using SHCDESE.EventAPI;

namespace CrusaderDEFogOfWar
{
    // Hard dependency with a version floor: BepInEx refuses to load against an older Script Extender and
    // says why in LogOutput.log (the released SHCDESE.dll carries its real CI-stamped version).
    [BepInDependency(SHCDESE.BepInEx.Bootstrap.Plugin.PLUGIN_GUID, PluginInfo.MIN_SE_VERSION)]
    [BepInPlugin(PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_NAME, PluginInfo.PLUGIN_VERSION)]
    public class Plugin : BaseUnityPlugin
    {
        internal static new ManualLogSource Logger;
        private static bool _initialized;
        private static bool _running;
        private static bool _suspended; // Enabled switched off while the game runs

        /// <summary>FogMethod as read at game start; the TileTint hook is installed only for TileTint.</summary>
        internal static FogMethod ActiveMethod { get; private set; } = FogMethod.TileTint;

        private void Awake()
        {
            Logger = base.Logger;
            FogSettings.Bind();
            if (!FogSettings.Enabled.Value)
            {
                // Master switch off at start: no subscriptions, no overlay, no per-frame work.
                Logger.LogInfo($"{PluginInfo.PLUGIN_NAME} {PluginInfo.PLUGIN_VERSION} is disabled (Enabled = false in {FogSettings.ConfigPath}); nothing installed.");
                return;
            }
            Logger.LogInfo($"{PluginInfo.PLUGIN_NAME} {PluginInfo.PLUGIN_VERSION} loading (settings: {FogSettings.ConfigPath}).");
            SHCDESE.API.LowLevel.CrusaderLibrary.Instance.LibraryLoaded += _ => OnLibraryLoaded();
        }

        private void OnLibraryLoaded()
        {
            if (_initialized) return;
            _initialized = true;

            ActiveMethod = FogSettings.Method.Value;
            if (ActiveMethod == FogMethod.TileTint)
            {
                // Installed after SE's own detours (SE creates them during its Awake), so our tile hook chains on top.
                FogRenderer.Install();
                if (FogSettings.ProbeRenderRecords.Value) RenderRecordProbe.Install();
            }
            else if (FogSettings.ProbeRenderRecords.Value)
                Logger.LogInfo("[Probe] ProbeRenderRecords ignored: it hooks a game method and only runs with FogMethod = TileTint.");
            VisionTracker.Install();
            EnemyUnitHider.Install();
            if (FogSettings.ProbeProjectileRanges.Value) ProjectileRangeProbe.Install();

            MapLoaderR3EventHooks.OnStartMap.Observable
                .Where(a => a.Phase == EventHookPhase.Post)
                .Subscribe(_ => StartSession("new game"));
            MapLoaderR3EventHooks.OnLoadMap.Observable
                .Where(a => a.Phase == EventHookPhase.Post)
                .Subscribe(_ => StartSession("map load"));
            // A saved game is its own event (DLL_LoadSaveGame), not OnStartMap.
            MapLoaderR3EventHooks.OnLoadSave.Observable
                .Where(a => a.Phase == EventHookPhase.Post && !a.LoadingEditorMap)
                .Subscribe(_ => StartSession("save load"));
            MapLoaderR3EventHooks.OnUnloadMap.Observable
                .Where(a => a.Phase == EventHookPhase.Pre)
                .Subscribe(_ => EndSession("map unload"));

            _running = true;
            string drawing = ActiveMethod == FogMethod.Overlay ? "Overlay (no game hook)"
                : FogRenderer.Installed ? "TileTint (hook on gameTile.setTileColour)" : "OFF (TileTint hook unavailable, see above)";
            Logger.LogInfo($"{PluginInfo.PLUGIN_NAME} ready: fog method {drawing}.");
        }

        private static void StartSession(string reason)
        {
            EnemyUnitHider.RestoreAll(reactivate: false);
            FogOverlay.Clear();
            VisionTracker.StartSession(reason);
        }

        private static void EndSession(string reason)
        {
            // Map unload: the game is pooling its sprites, so hidden units are only forgotten, not re-shown.
            EnemyUnitHider.RestoreAll(reactivate: false);
            FogOverlay.Clear();
            VisionTracker.EndSession(reason);
        }

        private void Update()
        {
            if (!_running) return;

            bool enabled = FogSettings.Enabled.Value;
            if (!enabled && !_suspended)
            {
                _suspended = true;
                EnemyUnitHider.SetPaused(true);
                if (ActiveMethod == FogMethod.TileTint) FogRenderer.RequestFullRedraw();
                FogOverlay.Clear();
                Logger.LogInfo("Enabled switched off: fog removed, hidden units shown again.");
            }
            else if (enabled && _suspended)
            {
                _suspended = false;
                EnemyUnitHider.SetPaused(false);
                if (ActiveMethod == FogMethod.TileTint) FogRenderer.RequestFullRedraw();
                Logger.LogInfo("Enabled switched on again: fog resumes.");
            }
            FogRenderer.Update();
            if (_suspended) return;

            VisionTracker.Tick(UnityEngine.Time.unscaledTime);
            if (ActiveMethod == FogMethod.Overlay) FogOverlay.Update();
        }
    }
}
