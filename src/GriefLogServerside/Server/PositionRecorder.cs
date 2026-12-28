using System.Collections.Generic;
using GriefLogServerside.Logic;
using UnityEngine;

namespace GriefLogServerside.Server
{
    internal static class PositionRecorder
    {
        private const float MinMove = 2f;
        private const float HeartbeatSeconds = 60f;
        private const float WorldLimit = 12000f;

        private sealed class Tracked
        {
            public long Player;
            public Vector3 Position;
            public float WrittenAt;
        }

        // Keyed by connection, so a relog always starts a new visit.
        private static readonly Dictionary<long, Tracked> Online = new Dictionary<long, Tracked>();
        private static readonly HashSet<long> Seen = new HashSet<long>();
        private static readonly List<long> Gone = new List<long>();
        private static float _nextSample;

        internal static void Tick()
        {
            float now = Time.realtimeSinceStartup;
            if (now < _nextSample) return;
            _nextSample = now + Mathf.Max(2f, ModConfig.PositionInterval.Value);

            Seen.Clear();
            foreach (ZNetPeer peer in ZNet.instance.GetPeers())
            {
                if (!peer.IsReady()) continue;
                long player = PeerIdentity.PlayerId(peer);
                if (player == 0L) continue;
                Seen.Add(peer.m_uid);
                Sample(peer, player, now);
            }

            Gone.Clear();
            foreach (long uid in Online.Keys)
                if (!Seen.Contains(uid)) Gone.Add(uid);
            foreach (long uid in Gone)
            {
                Leave(uid);
                PeerIdentity.Forget(uid);
            }
        }

        private static void Sample(ZNetPeer peer, long player, float now)
        {
            Vector3 pos = peer.m_refPos;
            // Before spawning, a client reports 0,0,0 or its planned spawn point.
            if (peer.m_characterID.IsNone() || Mathf.Abs(pos.x) > WorldLimit || Mathf.Abs(pos.z) > WorldLimit) return;

            if (Online.TryGetValue(peer.m_uid, out Tracked t) && t.Player != player)
            {
                Leave(peer.m_uid);
                t = null;
            }
            if (t == null)
            {
                string line = Recorder.Players.Update(player, peer.m_socket.GetHostName(), peer.m_playerName);
                if (line != null) Recorder.Store.AddPlayerLine(line);
                Recorder.Store.Add(new LogRecord { Type = RecordType.Join, Time = Recorder.Now, Player = player });
                t = new Tracked { Player = player, WrittenAt = float.MinValue };
                Online[peer.m_uid] = t;
            }

            if (now - t.WrittenAt < HeartbeatSeconds && (pos - t.Position).sqrMagnitude < MinMove * MinMove) return;
            t.Position = pos;
            t.WrittenAt = now;
            Recorder.Store.Add(new LogRecord
            {
                Type = RecordType.Position, Time = Recorder.Now, Player = t.Player, X = pos.x, Y = pos.y, Z = pos.z
            });
        }

        private static void Leave(long uid)
        {
            Recorder.Store.Add(new LogRecord { Type = RecordType.Leave, Time = Recorder.Now, Player = Online[uid].Player });
            Online.Remove(uid);
        }

        internal static void LeaveAll()
        {
            foreach (long uid in new List<long>(Online.Keys)) Leave(uid);
        }
    }
}
