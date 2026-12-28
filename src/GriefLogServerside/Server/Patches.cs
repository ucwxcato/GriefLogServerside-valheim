using System.Collections.Generic;
using HarmonyLib;

namespace GriefLogServerside.Server
{
    /// <summary>Observe-only hooks. None of them skips or changes the game's own method.</summary>
    [HarmonyPatch]
    internal static class Patches
    {
        private static readonly AccessTools.FieldRef<ZDOMan, Dictionary<ZDOID, long>> DeadZdos =
            AccessTools.FieldRefAccess<ZDOMan, Dictionary<ZDOID, long>>("m_deadZDOs");

        private static readonly List<ZDO> Created = new List<ZDO>();
        private static bool _receiving;
        private static bool _destroying;
        private static long _destroySender;

        [HarmonyPatch(typeof(ZDOMan), "RPC_ZDOData"), HarmonyPrefix]
        private static void ReceiveStart()
        {
            Created.Clear();
            _receiving = Recorder.Store != null;
        }

        // The object is still empty here. Its data is read before RPC_ZDOData ends.
        [HarmonyPatch(typeof(ZDOMan), "CreateNewZDO", typeof(ZDOID), typeof(UnityEngine.Vector3), typeof(int)), HarmonyPostfix]
        private static void ObjectCreated(ZDO __result)
        {
            if (_receiving) Created.Add(__result);
        }

        [HarmonyPatch(typeof(ZDOMan), "RPC_ZDOData"), HarmonyFinalizer]
        private static void ReceiveEnd(ZDOMan __instance)
        {
            if (!_receiving) return;
            _receiving = false;
            Recorder.Guard(() =>
            {
                // Late data can bring back an object that was already destroyed. That isn't a new build.
                foreach (ZDO zdo in Created)
                    if (!DeadZdos(__instance).ContainsKey(zdo.m_uid)) PieceRecorder.OnCreated(zdo);
            });
            Created.Clear();
        }

        [HarmonyPatch(typeof(ZDOMan), "RPC_DestroyZDO"), HarmonyPrefix]
        private static void DestroyStart(long sender)
        {
            _destroying = Recorder.Store != null;
            _destroySender = sender;
        }

        [HarmonyPatch(typeof(ZDOMan), "HandleDestroyedZDO"), HarmonyPrefix]
        private static void ObjectDestroyed(ZDOMan __instance, ZDOID uid)
        {
            if (!_destroying) return;
            Recorder.Guard(() =>
            {
                ZDO zdo = __instance.GetZDO(uid);
                if (zdo != null && !DeadZdos(__instance).ContainsKey(uid)) PieceRecorder.OnDestroyed(zdo, _destroySender);
            });
        }

        [HarmonyPatch(typeof(ZDOMan), "RPC_DestroyZDO"), HarmonyFinalizer]
        private static void DestroyEnd() => _destroying = false;

        [HarmonyPatch(typeof(ZRoutedRpc), "RouteRPC"), HarmonyPrefix]
        private static void Routed(ZRoutedRpc.RoutedRPCData rpcData)
        {
            if (Recorder.Store != null) Recorder.Guard(() => PieceRecorder.OnRouted(rpcData));
        }
    }
}
