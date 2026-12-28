using GriefLogServerside.Client;
using GriefLogServerside.Server;
using HarmonyLib;

namespace GriefLogServerside
{
    [HarmonyPatch(typeof(ZNet), "OnNewConnection")]
    internal static class ConnectionPatch
    {
        private static void Postfix(ZNet __instance, ZNetPeer peer)
        {
            if (!__instance.IsServer()) peer.m_rpc.Register<ZPackage>(QueryService.ReplyRpc, QueryClient.OnReply);
            else if (__instance.IsDedicated()) peer.m_rpc.Register<ZPackage>(QueryService.QueryRpc, QueryService.OnQuery);
        }
    }
}
