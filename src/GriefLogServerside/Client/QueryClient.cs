using System;
using System.Threading.Tasks;
using GriefLogServerside.Logic;
using GriefLogServerside.Server;
using UnityEngine;

namespace GriefLogServerside.Client
{
    /// <summary>Sends one query at a time and puts the reply together.</summary>
    internal static class QueryClient
    {
        private const float TimeoutSeconds = 15f;

        private static int _request;
        private static float _deadline;
        private static QueryCodec.Assembler _assembler;
        private static Task<QueryResult> _decoding;

        internal static bool Busy { get; private set; }
        internal static event Action<QueryResult> Loaded;
        internal static event Action<string> Failed;

        internal static string Progress
        {
            get
            {
                if (_assembler == null || _assembler.Total == 0) return "Asking the server...";
                return "Receiving " + _assembler.Received * 100 / _assembler.Total + "%";
            }
        }

        internal static void Send(long from, long to)
        {
            ZRpc server = ZNet.instance != null && !ZNet.instance.IsServer() ? ZNet.instance.GetServerRPC() : null;
            if (server == null)
            {
                Fail("Join a dedicated server first.");
                return;
            }
            var pkg = new ZPackage();
            pkg.Write(QueryCodec.Protocol);
            pkg.Write(++_request);
            pkg.Write(from);
            pkg.Write(to);
            _assembler = new QueryCodec.Assembler();
            _decoding = null;
            _deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            Busy = true;
            server.Invoke(QueryService.QueryRpc, pkg);
        }

        internal static void OnReply(ZRpc rpc, ZPackage pkg)
        {
            // An exception here would make the game drop the connection.
            try { Handle(pkg); }
            catch (Exception e)
            {
                Plugin.Log.LogError("Damaged reply: " + e);
                Fail("The server's answer was damaged. Try again.");
            }
        }

        private static void Handle(ZPackage pkg)
        {
            pkg.ReadInt(); // The server's protocol. A mismatch arrives as its own status.
            if (pkg.ReadInt() != _request || !Busy) return;
            var status = (QueryStatus)pkg.ReadInt();
            if (status != QueryStatus.Ok)
            {
                Fail(Explain(status, pkg.ReadString()));
                return;
            }
            int index = pkg.ReadInt();
            int count = pkg.ReadInt();
            byte[] all = _assembler.Add(index, count, pkg.ReadByteArray());
            _deadline = Time.realtimeSinceStartup + TimeoutSeconds;
            if (all != null) _decoding = Task.Run(() => QueryCodec.Decode(all));
        }

        internal static void Tick()
        {
            if (!Busy) return;
            if (_decoding != null)
            {
                if (!_decoding.IsCompleted) return;
                Task<QueryResult> done = _decoding;
                if (done.Status != TaskStatus.RanToCompletion)
                {
                    Plugin.Log.LogError("Could not read the reply: " + done.Exception?.GetBaseException());
                    Fail("The server's answer was damaged. Try again.");
                    return;
                }
                Reset();
                Loaded?.Invoke(done.Result);
            }
            else if (Time.realtimeSinceStartup > _deadline)
                Fail("No answer. Is GriefLogServerside installed on the server?");
        }

        internal static void Reset()
        {
            Busy = false;
            _decoding = null;
            _assembler = null;
        }

        private static void Fail(string message)
        {
            Reset();
            Failed?.Invoke(message);
        }

        private static string Explain(QueryStatus status, string detail)
        {
            switch (status)
            {
                case QueryStatus.NotAdmin: return "You're not an admin on this server.";
                case QueryStatus.WrongProtocol: return "Version mismatch. Server has " + detail + ", you have " + Plugin.PluginVersion + ".";
                case QueryStatus.NotRecording: return "The server isn't recording. Check its log.";
                case QueryStatus.BadRange: return "That time range is empty or in the future.";
                case QueryStatus.RangeTooLong: return "The server allows at most " + detail + " days at a time.";
                default: return "The server could not read its log. Check the server's log file.";
            }
        }
    }
}
