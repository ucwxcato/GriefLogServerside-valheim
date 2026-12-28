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
        private static ZRpc _from;

        [HarmonyPatch(typeof(ZDOMan), "RPC_ZDOData"), HarmonyPrefix]
        private static void ReceiveStart(ZRpc rpc)
        {
            Created.Clear();
            _from = rpc;
            _receiving = Recorder.Store != null;
        }

        // The object is still empty here. Its data is read before RPC_ZDOData ends.
        [HarmonyPatch(typeof(ZDOMan), "CreateNewZDO", typeof(ZDOID), typeof(UnityEngine.Vector3), typeof(int)), HarmonyPostfix]
        private static void ObjectCreated(ZDO __result)
        {
            if (_receiving) Created.Add(__result);
        }

        // The server's copy still holds the old contents before this method, and the new ones after it.
        [HarmonyPatch(typeof(ZDO), "Deserialize"), HarmonyPrefix]
        private static void UpdateStart(ZDO __instance, out byte[] __state)
        {
            __state = _receiving ? __instance.GetByteArray(ZDOVars.s_items) : null;
        }

        [HarmonyPatch(typeof(ZDO), "Deserialize"), HarmonyPostfix]
        private static void UpdateEnd(ZDO __instance, byte[] __state)
        {
            if (!_receiving) return;
            byte[] now = __instance.GetByteArray(ZDOVars.s_items);
            if (now == null || Same(now, __state)) return;
            // A new object, such as a grave, arrives with its first contents. Nobody put them there just now.
            if (Created.Count > 0 && ReferenceEquals(Created[Created.Count - 1], __instance)) return;
            Recorder.Guard(() => ContainerRecorder.OnChanged(__instance, __state, now, _from));
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        [HarmonyPatch(typeof(ZDOMan), "RPC_ZDOData"), HarmonyFinalizer]
        private static void ReceiveEnd(ZDOMan __instance)
        {
            if (!_receiving) return;
            _receiving = false;
            _from = null;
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
