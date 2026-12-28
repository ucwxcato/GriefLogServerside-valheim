using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace GriefLogServerside.Logic
{
    public sealed class PlayerInfo
    {
        public long Id;
        public string PlatformId = "";
        public string Name = "";
    }

    /// <summary>Maps character IDs to names. Lines are appended when something changes, and the last line wins.</summary>
    public sealed class PlayerDirectory
    {
        private readonly Dictionary<long, PlayerInfo> _players = new Dictionary<long, PlayerInfo>();

        public PlayerInfo Get(long id) => _players.TryGetValue(id, out PlayerInfo info) ? info : null;

        /// <summary>A copy that a background thread can read safely.</summary>
        public Dictionary<long, PlayerInfo> Snapshot() => new Dictionary<long, PlayerInfo>(_players);

        public void Load(string path)
        {
            if (!File.Exists(path)) return;
            foreach (string line in File.ReadAllLines(path)) Apply(line);
        }

        /// <summary>Returns the line to append, or null if nothing changed.</summary>
        public string Update(long id, string platformId, string name)
        {
            platformId = NormalizePlatformId(LogRecord.Clean(platformId));
            name = LogRecord.Clean(name);
            PlayerInfo old = Get(id);
            if (old != null && old.Name == name && old.PlatformId == platformId) return null;
            _players[id] = new PlayerInfo { Id = id, PlatformId = platformId, Name = name };
            return id.ToString(CultureInfo.InvariantCulture) + "\t" + platformId + "\t" + name;
        }

        /// <summary>Steam connections report a bare number, crossplay connections report "Steam_number".</summary>
        public static string NormalizePlatformId(string id)
        {
            if (id.Length == 0) return id;
            foreach (char c in id)
                if (c < '0' || c > '9') return id;
            return "Steam_" + id;
        }

        private void Apply(string line)
        {
            string[] f = line.Split('\t');
            if (f.Length != 3 || !long.TryParse(f[0], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long id)) return;
            _players[id] = new PlayerInfo { Id = id, PlatformId = f[1], Name = f[2] };
        }
    }
}
