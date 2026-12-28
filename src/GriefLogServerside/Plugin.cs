using BepInEx;
using BepInEx.Logging;
using GriefLogServerside.Client;
using GriefLogServerside.Server;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace GriefLogServerside
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "catos.grieflogserverside";
        public const string PluginName = "Grief Log Serverside";
        public const string PluginVersion = "1.0.0";

        internal static ManualLogSource Log { get; private set; }

        private readonly Harmony _harmony = new Harmony(PluginGuid);

        private void Awake()
        {
            Log = Logger;
            ModConfig.Bind(Config);
            if (!ModConfig.Enabled.Value)
            {
                Log.LogInfo(PluginName + " is disabled in the config.");
                return;
            }

            // The dedicated server has no screen, so it never gets the window.
            if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null) gameObject.AddComponent<ViewerWindow>();
            _harmony.PatchAll(typeof(Plugin).Assembly);
            Log.LogInfo(PluginName + " " + PluginVersion + " loaded.");
        }

        private void Update()
        {
            if (ModConfig.Enabled.Value) Recorder.Tick();
        }

        private void OnApplicationQuit() => Recorder.Stop();

        private void OnDestroy()
        {
            Recorder.Stop();
            _harmony.UnpatchSelf();
        }
    }
}
