using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using GriefLogServerside.Logic;
using UnityEngine;

namespace GriefLogServerside.Server
{
    /// <summary>Answers admin queries. Files are read in the background and replies are sent in small, paced pieces.</summary>
    internal static class QueryService
    {
        internal const string QueryRpc = "GriefLogServerside_Query";
        internal const string ReplyRpc = "GriefLogServerside_Reply";
        private const int MaxQueuedBytes = 64 * 1024;
        private const long DayMs = 86400000;

        private sealed class Job
        {
            public ZRpc Rpc;
            public int Request;
            public Task<byte[]> Work;
            public volatile bool Cancelled;
            public int Next;
        }

        private static readonly List<Job> Jobs = new List<Job>();
        private static float _nextRefusalLog;

        internal static void OnQuery(ZRpc rpc, ZPackage pkg)
        {
            // An exception here would make the game drop the connection.
            try { Handle(rpc, pkg); }
            catch (Exception e) { Plugin.Log.LogWarning("Ignored a damaged query: " + e.Message); }
        }

        private static void Handle(ZRpc rpc, ZPackage pkg)
        {
            int protocol = pkg.ReadInt();
            int request = pkg.ReadInt();
            string host = rpc.GetSocket().GetHostName();
            if (!ZNet.instance.IsAdmin(host))
            {
                if (Time.realtimeSinceStartup >= _nextRefusalLog)
                {
                    _nextRefusalLog = Time.realtimeSinceStartup + 10f;
                    Plugin.Log.LogWarning("Refused a grief log query from " + host + ", who is not an admin.");
                }
                Refuse(rpc, request, QueryStatus.NotAdmin, "");
                return;
            }
            if (protocol != QueryCodec.Protocol)
            {
                Refuse(rpc, request, QueryStatus.WrongProtocol, Plugin.PluginVersion);
                return;
            }

            long from = pkg.ReadLong();
            long to = Math.Min(pkg.ReadLong(), Recorder.Now);
            int maxDays = Math.Max(1, ModConfig.MaxRangeDays.Value);
            LogStore store = Recorder.Store;
            if (store == null) { Refuse(rpc, request, QueryStatus.NotRecording, ""); return; }
            if (from < 0 || from >= to) { Refuse(rpc, request, QueryStatus.BadRange, ""); return; }
            if (to - from > maxDays * DayMs) { Refuse(rpc, request, QueryStatus.RangeTooLong, maxDays.ToString()); return; }

            Plugin.Log.LogInfo("Admin " + host + " opened the grief log for " + DateTimeOffset.FromUnixTimeMilliseconds(from).ToString("u")
                + " to " + DateTimeOffset.FromUnixTimeMilliseconds(to).ToString("u"));
            // Include what someone is taking right now.
            Recorder.Guard(ContainerRecorder.WriteOpenVisits);
            Cancel(rpc);
            var job = new Job { Rpc = rpc, Request = request };
            Dictionary<long, PlayerInfo> players = Recorder.Players.Snapshot();
            job.Work = Task.Run(() => Run(job, store, players, from, to));
            Jobs.Add(job);
        }

        private static byte[] Run(Job job, LogStore store, Dictionary<long, PlayerInfo> players, long from, long to)
        {
            store.Flush();
            var query = new QueryBuilder(from, to);
            int damaged = store.Read(Math.Max(0, from - TrackBuilder.LeadMs), to, record =>
            {
                if (job.Cancelled) throw new OperationCanceledException();
                query.Add(record);
            });
            return QueryCodec.Encode(query.Finish(damaged, id => players.TryGetValue(id, out PlayerInfo info) ? info : null));
        }

        internal static void Tick()
        {
            for (int i = Jobs.Count - 1; i >= 0; i--)
            {
                Job job = Jobs[i];
                if (!job.Rpc.IsConnected())
                {
                    job.Cancelled = true;
                    Jobs.RemoveAt(i);
                }
                else if (job.Work.IsCompleted && Send(job)) Jobs.RemoveAt(i);
            }
        }

        /// <summary>Sends what the connection can take now. Returns true when the job is finished.</summary>
        private static bool Send(Job job)
        {
            if (job.Work.Status != TaskStatus.RanToCompletion)
            {
                Plugin.Log.LogError("A grief log query failed: " + job.Work.Exception?.GetBaseException());
                Refuse(job.Rpc, job.Request, QueryStatus.Failed, "");
                return true;
            }
            byte[] data = job.Work.Result;
            int count = QueryCodec.ChunkCount(data);
            if (job.Rpc.GetSocket().GetSendQueueSize() < MaxQueuedBytes)
            {
                ZPackage pkg = Header(job.Request, QueryStatus.Ok);
                pkg.Write(job.Next);
                pkg.Write(count);
                pkg.Write(QueryCodec.Chunk(data, job.Next));
                job.Rpc.Invoke(ReplyRpc, pkg);
                job.Next++;
            }
            return job.Next >= count;
        }

        internal static void Reset()
        {
            foreach (Job job in Jobs) job.Cancelled = true;
            Jobs.Clear();
        }

        private static void Cancel(ZRpc rpc)
        {
            for (int i = Jobs.Count - 1; i >= 0; i--)
            {
                if (Jobs[i].Rpc != rpc) continue;
                Jobs[i].Cancelled = true;
                Jobs.RemoveAt(i);
            }
        }

        private static void Refuse(ZRpc rpc, int request, QueryStatus status, string detail)
        {
            ZPackage pkg = Header(request, status);
            pkg.Write(detail);
            rpc.Invoke(ReplyRpc, pkg);
        }

        private static ZPackage Header(int request, QueryStatus status)
        {
            var pkg = new ZPackage();
            pkg.Write(QueryCodec.Protocol);
            pkg.Write(request);
            pkg.Write((int)status);
            return pkg;
        }
    }
}
