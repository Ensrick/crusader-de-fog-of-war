// BepInEx entry point. Init order follows the SHCDE-SE rules: subscribe in Awake, touch game APIs only
// after LibraryLoaded, and only READ session state inside the session hooks (no writes at all in this mod).
using BepInEx;
using BepInEx.Logging;
using CrusaderDEFogOfWar.Config;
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

        private void Awake()
        {
            Logger = base.Logger;
            FogSettings.Bind();
            Logger.LogInfo($"{PluginInfo.PLUGIN_NAME} {PluginInfo.PLUGIN_VERSION} loading (settings: {FogSettings.ConfigPath}).");
            SHCDESE.API.LowLevel.CrusaderLibrary.Instance.LibraryLoaded += _ => OnLibraryLoaded();
        }

        private void OnLibraryLoaded()
        {
            if (_initialized) return;
            _initialized = true;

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

            Logger.LogInfo($"{PluginInfo.PLUGIN_NAME} ready: session hooks registered (fog rendering not implemented in this build; vision tracking only).");
        }

        private void Update() => VisionTracker.Tick(UnityEngine.Time.unscaledTime);
    }
}
