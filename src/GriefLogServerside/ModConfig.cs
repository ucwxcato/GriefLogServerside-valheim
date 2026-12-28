using BepInEx.Configuration;

namespace GriefLogServerside
{
    internal static class ModConfig
    {
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<float> PositionInterval;
        internal static ConfigEntry<bool> RecordBuilds;
        internal static ConfigEntry<bool> RecordDestruction;
        internal static ConfigEntry<bool> RecordContainers;
        internal static ConfigEntry<int> RetentionDays;
        internal static ConfigEntry<int> MaxRangeDays;
        internal static ConfigEntry<float> NearbyRadius;

        internal static void Bind(ConfigFile config)
        {
            Enabled = config.Bind("General", "Enabled", true, "Turns the mod on or off. Restart after changing it.");
            PositionInterval = config.Bind("Recording", "PositionInterval", 4f, "Server only. Seconds between position checks. Minimum 2.");
            RecordBuilds = config.Bind("Recording", "RecordBuilds", true, "Server only. Records placed building pieces.");
            RecordDestruction = config.Bind("Recording", "RecordDestruction", true, "Server only. Records destroyed building pieces.");
            RecordContainers = config.Bind("Recording", "RecordContainers", true, "Server only. Records items taken from and added to chests, carts, ships and graves.");
            RetentionDays = config.Bind("Storage", "RetentionDays", 30, "Server only. Days to keep records. 0 keeps everything. Restart after changing it.");
            MaxRangeDays = config.Bind("Query", "MaxRangeDays", 7, "Server only. Longest time range an admin can load at once.");
            NearbyRadius = config.Bind("Viewer", "NearbyRadius", 60f, "Admin client only. Starting size of the \"Who was here?\" circle, in meters. You can change it in the window too.");
        }
    }
}
