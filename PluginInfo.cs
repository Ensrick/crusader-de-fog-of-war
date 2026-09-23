// Single source of truth for the plugin identity. info.json "Version" must match PLUGIN_VERSION.
namespace CrusaderDEFogOfWar
{
    public static class PluginInfo
    {
        public const string PLUGIN_GUID = "CrusaderDEFogOfWar";
        public const string PLUGIN_NAME = "Crusader DE Fog of War";
        public const string PLUGIN_VERSION = "0.2.0";

        // SE 2.0 was ABI-breaking (Zhuqiaomon -> RedBird); built and tested against 2.8.0.
        public const string MIN_SE_VERSION = "2.8.0";
    }
}
