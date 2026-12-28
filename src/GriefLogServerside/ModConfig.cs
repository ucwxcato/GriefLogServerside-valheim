using BepInEx.Configuration;

namespace GriefLogServerside
{
    internal static class ModConfig
    {
        internal static ConfigEntry<bool> Enabled;
        internal static ConfigEntry<float> PositionInterval;
        internal static ConfigEntry<bool> RecordBuilds;
        internal static ConfigEntry<bool> RecordDestruction;
        internal static ConfigEntry<int> RetentionDays;

        internal static void Bind(ConfigFile config)
        {
            Enabled = config.Bind("General", "Enabled", true, "Turns the mod on or off. Restart after changing it.");
            PositionInterval = config.Bind("Recording", "PositionInterval", 4f, "Server only. Seconds between position checks. Minimum 2.");
            RecordBuilds = config.Bind("Recording", "RecordBuilds", true, "Server only. Records placed building pieces.");
            RecordDestruction = config.Bind("Recording", "RecordDestruction", true, "Server only. Records destroyed building pieces.");
            RetentionDays = config.Bind("Storage", "RetentionDays", 30, "Server only. Days to keep records. 0 keeps everything. Restart after changing it.");
        }
    }
}
