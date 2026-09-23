// BepInEx entry point. Init order follows the SHCDE-SE rules: subscribe in Awake, touch game APIs only
// after LibraryLoaded, and only READ session state inside the session hooks (no game-state writes at all
// in this mod; the only change is the colour Unity draws map tiles with).
using BepInEx;
using BepInEx.Logging;
using CrusaderDEFogOfWar.Config;
using CrusaderDEFogOfWar.Diagnostics;
using CrusaderDEFogOfWar.Rendering;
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

        private void Awake()
        {
            Logger = base.Logger;
            FogSettings.Bind();
            if (!FogSettings.Enabled.Value)
            {
                // Master switch off: no hooks, no subscriptions, no per-frame work.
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

            // Installed after SE's own detours (SE creates them during its Awake), so our tile hook chains on top.
            FogRenderer.Install();
            VisionTracker.Install();
            if (FogSettings.ProbeRenderRecords.Value) RenderRecordProbe.Install();
            if (FogSettings.ProbeProjectileRanges.Value) ProjectileRangeProbe.Install();

            MapLoaderR3EventHooks.OnStartMap.Observable
                .Where(a => a.Phase == EventHookPhase.Post)
                .Subscribe(_ => VisionTracker.StartSession("new game"));
            MapLoaderR3EventHooks.OnLoadMap.Observable
                .Where(a => a.Phase == EventHookPhase.Post)
                .Subscribe(_ => VisionTracker.StartSession("map load"));
            // A saved game is its own event (DLL_LoadSaveGame), not OnStartMap.
            MapLoaderR3EventHooks.OnLoadSave.Observable
                .Where(a => a.Phase == EventHookPhase.Post && !a.LoadingEditorMap)
                .Subscribe(_ => VisionTracker.StartSession("save load"));
            MapLoaderR3EventHooks.OnUnloadMap.Observable
                .Where(a => a.Phase == EventHookPhase.Pre)
                .Subscribe(_ => VisionTracker.EndSession("map unload"));

            _running = true;
            Logger.LogInfo($"{PluginInfo.PLUGIN_NAME} ready: fog drawing {(FogRenderer.Installed ? "on" : "OFF (hook unavailable, see above)")}.");
        }

        private void Update()
        {
            if (!_running) return;
            VisionTracker.Tick(UnityEngine.Time.unscaledTime);
            FogRenderer.Update();
        }
    }
}
