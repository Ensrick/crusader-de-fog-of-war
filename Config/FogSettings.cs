// All user settings, in BepInEx\config\CrusaderDEFogOfWar\CrusaderDEFogOfWar.cfg (created on first launch,
// never overwritten; BepInEx keeps existing values and adds new keys). See SPEC.md for the design.
using System.IO;
using BepInEx;
using BepInEx.Configuration;

namespace CrusaderDEFogOfWar.Config
{
    public enum FogMethod
    {
        TileTint,
        Overlay,
    }

    public static class FogSettings
    {
        public static ConfigEntry<bool> Enabled;

        // Vision
        public static ConfigEntry<int> BaseUnitVisionTiles;
        public static ConfigEntry<int> VisionMarginTiles;
        public static ConfigEntry<float> VisionMultiplier;
        public static ConfigEntry<int> StructureVisionTiles;
        public static ConfigEntry<bool> ShareAllyVision;

        // Look
        public static ConfigEntry<FogMethod> Method;
        public static ConfigEntry<float> ExploredDarkness;
        public static ConfigEntry<bool> RememberEnemyBuildings;
        public static ConfigEntry<bool> RememberEnemyUnits;
        public static ConfigEntry<bool> FogMinimap;

        // Performance / diagnostics
        public static ConfigEntry<float> UpdateIntervalSeconds;
        public static ConfigEntry<bool> DebugLogging;
        public static ConfigEntry<bool> ProbeRenderRecords;
        public static ConfigEntry<bool> ProbeProjectileRanges;

        public static string ConfigPath => Path.Combine(Paths.ConfigPath, PluginInfo.PLUGIN_GUID, PluginInfo.PLUGIN_GUID + ".cfg");

        public static void Bind()
        {
            var cfg = new ConfigFile(ConfigPath, saveOnInit: true);

            Enabled = cfg.Bind("General", "Enabled", true,
                "Master switch. False = the mod does nothing (no fog, no vision tracking, no game hooks installed). Read at game start.");

            BaseUnitVisionTiles = cfg.Bind("Vision", "BaseUnitVisionTiles", 20,
                "Vision radius in map tiles for a unit with no ranged attack. Ranged units see their firing range plus VisionMarginTiles " +
                "(per-unit ranges are not wired yet: every unit uses this value plus the margin).");
            VisionMarginTiles = cfg.Bind("Vision", "VisionMarginTiles", 5,
                "Extra tiles of sight beyond a unit's firing range.");
            VisionMultiplier = cfg.Bind("Vision", "VisionMultiplier", 1.0f,
                "Scales every unit's vision radius. 2.0 = twice as far.");
            StructureVisionTiles = cfg.Bind("Vision", "StructureVisionTiles", 0,
                "Vision radius of your buildings. 0 = buildings give no vision (only units reveal the map).");
            ShareAllyVision = cfg.Bind("Vision", "ShareAllyVision", true,
                "Units of allied players (same team) also reveal the map for you. Allied units are never hidden either way.");

            Method = cfg.Bind("Look", "FogMethod", FogMethod.TileTint,
                "How the fog is drawn. TileTint = recolours the map tiles themselves (exact; one game hook, chained with the Script Extender's). " +
                "Overlay = the mod draws its own dark layer over each map row (no game hook; small artifacts at fog edges next to tall buildings). Read at game start.");
            ExploredDarkness = cfg.Bind("Look", "ExploredDarkness", 0.5f,
                new ConfigDescription("How dark explored-but-not-visible ground is drawn: 0 = no tint, 1 = black.",
                    new AcceptableValueRange<float>(0f, 1f)));
            RememberEnemyBuildings = cfg.Bind("Look", "RememberEnemyBuildings", true,
                "Outside vision, show enemy buildings as they were last seen.");
            RememberEnemyUnits = cfg.Bind("Look", "RememberEnemyUnits", false,
                "Outside vision, show enemy units where they were last seen (false = hide them; units move, so old positions can mislead).");
            FogMinimap = cfg.Bind("Look", "FogMinimap", true,
                "Apply the fog to the minimap too.");

            UpdateIntervalSeconds = cfg.Bind("Performance", "UpdateIntervalSeconds", 0.25f,
                new ConfigDescription("How often vision is recomputed. Lower = smoother, more CPU.",
                    new AcceptableValueRange<float>(0.05f, 5f)));
            DebugLogging = cfg.Bind("Debug", "DebugLogging", false,
                "Log vision statistics every update. High log volume; for diagnosing only.");
            ProbeRenderRecords = cfg.Bind("Debug", "ProbeRenderRecords", false,
                "Read-only probe: count the game's render-list records per type and log a summary every 60 s. " +
                "Research aid for the unit-snapshot feature; leave off for normal play. Only with FogMethod = TileTint (it is a game hook). Read at game start.");
            ProbeProjectileRanges = cfg.Bind("Debug", "ProbeProjectileRanges", false,
                "Read-only probe: measure shooter-to-target distance per unit type from every projectile fired and log " +
                "min / median / max every 60 s. Used to derive firing ranges for per-unit vision. Read at game start.");
        }
    }
}
