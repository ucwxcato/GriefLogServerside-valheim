using System;
using System.IO;
using BepInEx;
using GriefLogServerside.Logic;
using UnityEngine;

namespace GriefLogServerside.Server
{
    /// <summary>Owns recording for the running world. Active only on a dedicated server.</summary>
    internal static class Recorder
    {
        private const int FlushMilliseconds = 2000;
        private static ZNet _session;
        private static float _nextErrorLog;

        internal static LogStore Store { get; private set; }
        internal static PlayerDirectory Players { get; private set; }

        internal static long Now => LogStore.ToUnix(DateTime.UtcNow);

        internal static void Tick()
        {
            // Reference checks, because Unity reports a destroyed ZNet as null.
            if (!ReferenceEquals(_session, null) && !ReferenceEquals(_session, ZNet.instance)) Stop();
            if (Store == null && !TryStart()) return;
            Guard(PositionRecorder.Tick);
            Guard(ContainerRecorder.Tick);
            Guard(QueryService.Tick);
        }

        private static bool TryStart()
        {
            ZNet net = ZNet.instance;
            if (net == null || _session == net || !net.IsServer() || !net.IsDedicated() || ZNet.World == null) return false;
            _session = net;
            string folder = Path.Combine(Paths.ConfigPath, "GriefLogServerside", net.GetWorldUID().ToString());
            try
            {
                Players = new PlayerDirectory();
                var store = new LogStore(folder, ModConfig.RetentionDays.Value, FlushMilliseconds, m => Plugin.Log.LogWarning(m));
                Players.Load(store.PlayersPath);
                Store = store;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Recording is off, because the log folder could not be opened: " + e);
                return false;
            }
            Plugin.Log.LogInfo("Recording to " + folder);
            return true;
        }

        internal static void Stop()
        {
            if (Store != null)
            {
                Guard(ContainerRecorder.WriteOpenVisits);
                Guard(PositionRecorder.LeaveAll);
                Store.Dispose();
                Plugin.Log.LogInfo("Recording stopped and saved.");
            }
            Store = null;
            _session = null;
            PieceRecorder.Reset();
            ContainerRecorder.Reset();
            PeerIdentity.Reset();
            QueryService.Reset();
        }

        /// <summary>Recording must never break the game's own networking, so errors stop here.</summary>
        internal static void Guard(Action action)
        {
            try { action(); }
            catch (Exception e)
            {
                if (Time.realtimeSinceStartup < _nextErrorLog) return;
                _nextErrorLog = Time.realtimeSinceStartup + 60f;
                Plugin.Log.LogError("Recording error (repeats are hidden for a minute): " + e);
            }
        }
    }
}
