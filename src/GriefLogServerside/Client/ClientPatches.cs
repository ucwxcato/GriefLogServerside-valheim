using System;
using System.Linq;
using GriefLogServerside.Logic;
using HarmonyLib;

namespace GriefLogServerside.Client
{
    [HarmonyPatch]
    internal static class ClientPatches
    {
        [HarmonyPatch(typeof(Terminal), "InitTerminal"), HarmonyPostfix]
        private static void AddCommand()
        {
            if (ViewerWindow.Instance == null) return;
            new Terminal.ConsoleCommand("grieflog", "[from] [to] - admin window with player movement, builds and destruction", (Terminal.ConsoleEvent)Run);
        }

        private static void Run(Terminal.ConsoleEventArgs args)
        {
            string[] rest = args.Args.Skip(1).Where(a => a.Length > 0).ToArray();
            if (ZNet.instance == null || ZNet.instance.IsServer()) args.Context.AddString("Join a dedicated server first.");
            else if (!TimeRange.TryArguments(rest, DateTime.Now, out DateTime from, out DateTime to)) args.Context.AddString(TimeRange.Usage);
            else ViewerWindow.Instance.Open(from, to, rest.Length > 0);
        }

        // The game asks this before movement, camera, menu, map and chat input, and to free the cursor.
        [HarmonyPatch(typeof(TextInput), nameof(TextInput.IsVisible)), HarmonyPostfix]
        private static void BlockInput(ref bool __result) => __result |= ViewerWindow.IsOpen;

        // Camera zoom does not check TextInput.
        [HarmonyPatch(typeof(ZInput), nameof(ZInput.GetMouseScrollWheel)), HarmonyPostfix]
        private static void BlockScroll(ref float __result)
        {
            if (ViewerWindow.IsOpen) __result = 0f;
        }
    }
}
