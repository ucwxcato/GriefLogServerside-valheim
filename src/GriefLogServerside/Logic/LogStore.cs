using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace GriefLogServerside.Logic
{
    /// <summary>
    /// Daily append-only files for one world. Add() only queues, and a background thread writes.
    /// </summary>
    public sealed class LogStore : IDisposable
    {
        private const string DayFormat = "yyyy-MM-dd";
        private const string PlayersFile = "players.tsv";
        private const int MaxQueued = 200000;
        private static readonly Encoding Utf8 = new UTF8Encoding(false);

        private readonly string _folder;
        private readonly int _retentionDays;
        private readonly Action<string> _logError;
        private readonly object _queueLock = new object();
        private readonly object _fileLock = new object();
        private readonly ManualResetEvent _stop = new ManualResetEvent(false);
        private readonly Thread _worker;

        // Each entry is a file name and a line, in the order they were added.
        private List<KeyValuePair<string, string>> _queue = new List<KeyValuePair<string, string>>();
        private long _dropped;
        private bool _failing;
        private string _prunedOn;

        public LogStore(string folder, int retentionDays, int flushMilliseconds, Action<string> logError)
        {
            _folder = folder;
            _retentionDays = retentionDays;
            _logError = logError;
            Directory.CreateDirectory(folder);
            _worker = new Thread(() =>
            {
                do Flush(); while (!_stop.WaitOne(flushMilliseconds));
            }) { IsBackground = true, Name = "GriefLog writer" };
            _worker.Start();
        }

        public string PlayersPath => Path.Combine(_folder, PlayersFile);

        public void Add(LogRecord record) => Enqueue(FileName(FromUnix(record.Time)), record.Format());

        public void AddPlayerLine(string line) => Enqueue(PlayersFile, line);

        private void Enqueue(string file, string line)
        {
            lock (_queueLock)
            {
                if (_queue.Count >= MaxQueued) { _dropped++; return; }
                _queue.Add(new KeyValuePair<string, string>(file, line));
            }
        }

        /// <summary>Writes everything queued. On failure the unwritten lines stay queued for the next try.</summary>
        public void Flush()
        {
            lock (_fileLock)
            {
                List<KeyValuePair<string, string>> batch;
                lock (_queueLock)
                {
                    batch = _queue;
                    _queue = new List<KeyValuePair<string, string>>();
                }

                int written = 0;
                try
                {
                    while (written < batch.Count)
                    {
                        string file = batch[written].Key;
                        var text = new StringBuilder();
                        int end = written;
                        for (; end < batch.Count && batch[end].Key == file; end++) text.Append(batch[end].Value).Append('\n');
                        Append(Path.Combine(_folder, file), text.ToString());
                        written = end;
                    }
                    Prune(DateTime.UtcNow);
                    if (_failing) _logError("Writing the grief log works again. Records lost: " + _dropped + ".");
                    _failing = false;
                }
                catch (Exception e)
                {
                    lock (_queueLock)
                    {
                        batch.RemoveRange(0, written);
                        batch.AddRange(_queue);
                        _queue = batch;
                    }
                    if (!_failing) _logError("Could not write the grief log. It will keep trying: " + e.Message);
                    _failing = true;
                }
            }
        }

        private static void Append(string path, string text)
        {
            using (var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read))
            {
                // After a crash the last line may be cut. Finish it so it can't swallow the next record.
                bool cut = false;
                if (stream.Length > 0)
                {
                    stream.Seek(-1, SeekOrigin.End);
                    cut = stream.ReadByte() != '\n';
                }
                stream.Seek(0, SeekOrigin.End);
                byte[] bytes = Utf8.GetBytes(cut ? "\n" + text : text);
                stream.Write(bytes, 0, bytes.Length);
            }
        }

        /// <summary>Reads records with from &lt;= time &lt;= to. Returns how many damaged lines were skipped.</summary>
        public int Read(long from, long to, Action<LogRecord> onRecord)
        {
            int damaged = 0;
            for (DateTime day = FromUnix(from).Date; day <= FromUnix(to).Date; day = day.AddDays(1))
            {
                string path = Path.Combine(_folder, FileName(day));
                if (!File.Exists(path)) continue;
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(stream, Utf8))
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (!LogRecord.TryParse(line, out LogRecord record)) damaged++;
                        else if (record.Time >= from && record.Time <= to) onRecord(record);
                    }
                }
            }
            return damaged;
        }

        /// <summary>Deletes day files past retention. Only touches files named exactly like a day file.</summary>
        public void Prune(DateTime utcNow)
        {
            string today = utcNow.ToString(DayFormat, CultureInfo.InvariantCulture);
            if (_retentionDays <= 0 || _prunedOn == today) return;
            DateTime oldest = utcNow.Date.AddDays(-_retentionDays);
            foreach (string path in Directory.GetFiles(_folder, "*.tsv"))
            {
                if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(path), DayFormat, CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out DateTime day) && day < oldest)
                    File.Delete(path);
            }
            _prunedOn = today;
        }

        public void Dispose()
        {
            _stop.Set();
            _worker.Join(5000);
            Flush();
        }

        public static long ToUnix(DateTime utc) => new DateTimeOffset(utc).ToUnixTimeMilliseconds();

        private static DateTime FromUnix(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime;

        private static string FileName(DateTime day) => day.ToString(DayFormat, CultureInfo.InvariantCulture) + ".tsv";
    }
}
