using System.Collections.Generic;
using GriefLogServerside.Logic;
using UnityEngine;

namespace GriefLogServerside.Server
{
    /// <summary>
    /// Records what players take from and add to chests, carts, ships and graves. Opening a container makes that player
    /// its network owner, so changed contents always arrive on the connection of the player who changed them.
    /// </summary>
    internal static class ContainerRecorder
    {
        private enum Kind { None, Built, Grave }

        private static readonly Dictionary<int, KeyValuePair<string, Kind>> Kinds = new Dictionary<int, KeyValuePair<string, Kind>>();
        private static readonly Dictionary<ZDOID, Dictionary<string, int>> Spilled = new Dictionary<ZDOID, Dictionary<string, int>>();
        private static readonly ContainerVisits<ZDOID> Visits = new ContainerVisits<ZDOID>(r => Recorder.Store.Add(r));
        private static float _nextTick;
        private static bool _warned;

        internal static void Reset()
        {
            Kinds.Clear();
            Spilled.Clear();
        }

        internal static void Tick()
        {
            if (Time.realtimeSinceStartup < _nextTick) return;
            _nextTick = Time.realtimeSinceStartup + 1f;
            Visits.Tick(Recorder.Now);
        }

        internal static void WriteOpenVisits() => Visits.CloseAll();

        internal static void OnChanged(ZDO zdo, byte[] oldItems, byte[] newItems, ZRpc from)
        {
            if (!ModConfig.RecordContainers.Value || !TryDescribe(zdo, out LogRecord record)) return;
            if (!TryRead(oldItems, out Dictionary<string, int> before) || !TryRead(newItems, out Dictionary<string, int> after)) return;

            // Breaking a container sets its health to 0 and then empties it. That isn't someone taking the items.
            if (zdo.GetFloat(ZDOVars.s_health, 1f) <= 0f)
            {
                Visits.Close(zdo.m_uid);
                if (before.Count > 0) Spilled[zdo.m_uid] = before;
                return;
            }
            foreach (ZNetPeer peer in ZNet.instance.GetPeers())
                if (peer.m_rpc == from) record.Player = PeerIdentity.PlayerId(peer);
            Visits.Change(zdo.m_uid, record, before, after);
        }

        /// <summary>Called for every destroyed building piece, with the same culprit as its destroy record.</summary>
        internal static void OnDestroyed(ZDO zdo, long culprit, Confidence confidence)
        {
            Visits.Close(zdo.m_uid);
            if (Spilled.TryGetValue(zdo.m_uid, out Dictionary<string, int> contents)) Spilled.Remove(zdo.m_uid);
            else if (!TryRead(zdo.GetByteArray(ZDOVars.s_items), out contents)) return;
            if (contents.Count == 0 || !ModConfig.RecordContainers.Value || !TryDescribe(zdo, out LogRecord record)) return;
            record.Player = culprit;
            record.Confidence = confidence;
            record.Held = ContainerVisits<ZDOID>.Total(contents);
            record.Items = ContainerVisits<ZDOID>.Difference(contents, new Dictionary<string, int>());
            Recorder.Store.Add(record);
        }

        /// <summary>False for world loot chests and anything else no player owns.</summary>
        private static bool TryDescribe(ZDO zdo, out LogRecord record)
        {
            record = null;
            if (ZNetScene.instance == null) return false;
            int hash = zdo.GetPrefab();
            if (!Kinds.TryGetValue(hash, out KeyValuePair<string, Kind> kind))
            {
                GameObject prefab = ZNetScene.instance.GetPrefab(hash);
                Kind k = prefab == null || prefab.GetComponentInChildren<Container>(true) == null ? Kind.None
                    : prefab.GetComponent<TombStone>() != null ? Kind.Grave : prefab.GetComponent<Piece>() != null ? Kind.Built : Kind.None;
                Kinds[hash] = kind = new KeyValuePair<string, Kind>(prefab != null ? prefab.name : "", k);
            }
            if (kind.Value == Kind.None) return false;
            long owner = zdo.GetLong(kind.Value == Kind.Grave ? ZDOVars.s_owner : ZDOVars.s_creator, 0L);
            if (owner == 0L) return false;
            Vector3 pos = zdo.GetPosition();
            record = new LogRecord { Type = RecordType.Container, Time = Recorder.Now, Prefab = kind.Key, Builder = owner, X = pos.x, Y = pos.y, Z = pos.z };
            return true;
        }

        /// <summary>Counts items without creating item objects. False if the data can't be read, which must never look like an empty chest.</summary>
        private static bool TryRead(byte[] data, out Dictionary<string, int> contents)
        {
            contents = new Dictionary<string, int>();
            if (data == null) return true;
            try
            {
                var pkg = new ZPackage(data);
                var version = (Version.Item)pkg.ReadInt();
                if (version < Version.Item.Smaller) return false;
                for (int n = pkg.ReadUShort(); n > 0; n--)
                {
                    (int hash, ItemDrop.ItemData item) = ItemDrop.ItemData.Load(pkg, version);
                    if (hash == 0) continue;
                    GameObject prefab = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(hash) : null;
                    string key = ItemChange.MakeKey(prefab != null ? prefab.name : "#" + hash, item.m_quality);
                    contents.TryGetValue(key, out int count);
                    contents[key] = count + item.m_stack;
                }
                return true;
            }
            catch (System.Exception e)
            {
                if (!_warned) Plugin.Log.LogWarning("Skipped a container whose contents could not be read (shown once): " + e.Message);
                _warned = true;
                return false;
            }
        }
    }
}
