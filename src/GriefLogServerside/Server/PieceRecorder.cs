using System.Collections.Generic;
using GriefLogServerside.Logic;
using UnityEngine;

namespace GriefLogServerside.Server
{
    /// <summary>Turns object traffic from clients into build and destroy records. It only observes.</summary>
    internal static class PieceRecorder
    {
        private const float NearbyRadius = 60f;
        private const float HitMemorySeconds = 10f;

        private struct Hit
        {
            public long Player;
            public float At;
        }

        private static readonly int DamageHash = "RPC_Damage".GetStableHashCode();
        private static readonly int RemoveHash = "RPC_Remove".GetStableHashCode();

        // Prefab hash -> name for building pieces, null for everything else.
        private static readonly Dictionary<int, string> PieceNames = new Dictionary<int, string>();
        private static readonly Dictionary<ZDOID, Hit> Hits = new Dictionary<ZDOID, Hit>();
        private static readonly List<ZDOID> Expired = new List<ZDOID>();
        private static float _nextHitCleanup;

        internal static void Reset()
        {
            PieceNames.Clear();
            Hits.Clear();
        }

        internal static void OnCreated(ZDO zdo)
        {
            if (!ModConfig.RecordBuilds.Value || !IsPlayerPiece(zdo, out string name, out long builder)) return;
            Vector3 pos = zdo.GetPosition();
            Recorder.Store.Add(new LogRecord
            {
                Type = RecordType.Build, Time = Recorder.Now, Player = builder, Prefab = name, X = pos.x, Y = pos.y, Z = pos.z
            });
        }

        internal static void OnDestroyed(ZDO zdo, long sender)
        {
            if (!IsPlayerPiece(zdo, out string name, out long builder)) return;
            Vector3 pos = zdo.GetPosition();

            var nearby = new List<long>();
            long senderPlayer = 0L;
            foreach (ZNetPeer peer in ZNet.instance.GetPeers())
            {
                long player = PeerIdentity.PlayerId(peer);
                if (player == 0L) continue;
                if (peer.m_uid == sender) senderPlayer = player;
                float dx = peer.m_refPos.x - pos.x, dz = peer.m_refPos.z - pos.z;
                if (dx * dx + dz * dz <= NearbyRadius * NearbyRadius) nearby.Add(player);
            }

            long attacker = 0L;
            if (Hits.TryGetValue(zdo.m_uid, out Hit hit))
            {
                if (Time.realtimeSinceStartup - hit.At <= HitMemorySeconds) attacker = hit.Player;
                Hits.Remove(zdo.m_uid);
            }

            Confidence confidence = CulpritResolver.Resolve(attacker, sender == ZNet.GetUID(), senderPlayer, nearby, out long culprit);
            ContainerRecorder.OnDestroyed(zdo, culprit, confidence);
            if (!ModConfig.RecordDestruction.Value) return;
            Recorder.Store.Add(new LogRecord
            {
                Type = RecordType.Destroy, Time = Recorder.Now, Player = culprit, Confidence = confidence, Prefab = name,
                X = pos.x, Y = pos.y, Z = pos.z, Builder = builder, Nearby = nearby.ToArray()
            });
        }

        /// <summary>A hit or hammer removal passing through the server names the real attacker.</summary>
        internal static void OnRouted(ZRoutedRpc.RoutedRPCData data)
        {
            bool damage = data.m_methodHash == DamageHash;
            if ((!damage && data.m_methodHash != RemoveHash) || data.m_targetZDO.IsNone()) return;
            ZDO zdo = ZDOMan.instance.GetZDO(data.m_targetZDO);
            if (zdo == null || !IsPlayerPiece(zdo, out _, out _)) return;

            long player = 0L;
            if (damage)
            {
                // Read a copy, so the game's own package position is untouched.
                var pkg = new ZPackage(data.m_parameters.GetArray());
                var hit = new HitData();
                hit.Deserialize(ref pkg);
                if (hit.m_attacker.IsNone()) return;
                foreach (ZNetPeer peer in ZNet.instance.GetPeers())
                    if (peer.m_characterID == hit.m_attacker) player = PeerIdentity.PlayerId(peer);
            }
            else
            {
                ZNetPeer peer = ZNet.instance.GetPeer(data.m_senderPeerID);
                if (peer != null) player = PeerIdentity.PlayerId(peer);
            }
            if (player == 0L) return;

            float now = Time.realtimeSinceStartup;
            Hits[data.m_targetZDO] = new Hit { Player = player, At = now };
            CleanUpHits(now);
        }

        private static void CleanUpHits(float now)
        {
            if (now < _nextHitCleanup) return;
            _nextHitCleanup = now + 30f;
            Expired.Clear();
            foreach (KeyValuePair<ZDOID, Hit> pair in Hits)
                if (now - pair.Value.At > HitMemorySeconds) Expired.Add(pair.Key);
            foreach (ZDOID id in Expired) Hits.Remove(id);
        }

        private static bool IsPlayerPiece(ZDO zdo, out string name, out long builder)
        {
            name = null;
            builder = zdo.GetLong(ZDOVars.s_creator, 0L);
            if (builder == 0L || ZNetScene.instance == null) return false;
            int hash = zdo.GetPrefab();
            if (!PieceNames.TryGetValue(hash, out name))
            {
                GameObject prefab = ZNetScene.instance.GetPrefab(hash);
                if (prefab != null && prefab.GetComponent<Piece>() != null && prefab.GetComponent<WearNTear>() != null) name = prefab.name;
                PieceNames[hash] = name;
            }
            return name != null;
        }
    }
}
