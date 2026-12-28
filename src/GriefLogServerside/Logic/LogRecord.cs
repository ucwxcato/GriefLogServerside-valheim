using System;
using System.Globalization;
using System.Text;

namespace GriefLogServerside.Logic
{
    public enum RecordType { Join, Leave, Position, Build, Destroy }

    public enum Confidence { None, Confirmed, Likely, Unclear, Server }

    /// <summary>One line in a daily log file. Tab-separated, invariant culture, UTC milliseconds.</summary>
    public sealed class LogRecord
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static readonly long[] NoPlayers = new long[0];

        public RecordType Type;
        public long Time;
        /// <summary>The player it is about. For Destroy this is the suspected culprit, 0 if unknown.</summary>
        public long Player;
        public float X, Y, Z;
        public string Prefab = "";
        public long Builder;
        public Confidence Confidence;
        public long[] Nearby = NoPlayers;

        public string Format()
        {
            var sb = new StringBuilder(96);
            sb.Append(TypeCode(Type)).Append('\t').Append(Time.ToString(Inv)).Append('\t').Append(Player.ToString(Inv));
            if (Type == RecordType.Join || Type == RecordType.Leave) return sb.ToString();

            if (Type == RecordType.Destroy) sb.Append('\t').Append(Confidence.ToString().ToLowerInvariant());
            if (Type != RecordType.Position) sb.Append('\t').Append(Clean(Prefab));
            AppendNumber(sb, X);
            AppendNumber(sb, Y);
            AppendNumber(sb, Z);
            if (Type == RecordType.Destroy)
            {
                sb.Append('\t').Append(Builder.ToString(Inv)).Append('\t');
                for (int i = 0; i < Nearby.Length; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(Nearby[i].ToString(Inv));
                }
            }
            return sb.ToString();
        }

        /// <summary>Returns false for damaged or unknown lines. Never throws.</summary>
        public static bool TryParse(string line, out LogRecord record)
        {
            record = null;
            if (string.IsNullOrEmpty(line)) return false;
            string[] f = line.Split('\t');
            var r = new LogRecord();
            if (f.Length < 3 || !TryType(f[0], out r.Type) || !TryLong(f[1], out r.Time) || !TryLong(f[2], out r.Player)) return false;

            switch (r.Type)
            {
                case RecordType.Join:
                case RecordType.Leave:
                    if (f.Length != 3) return false;
                    break;
                case RecordType.Position:
                    if (f.Length != 6 || !r.ReadPosition(f, 3)) return false;
                    break;
                case RecordType.Build:
                    if (f.Length != 7 || !r.ReadPosition(f, 4)) return false;
                    r.Prefab = f[3];
                    break;
                case RecordType.Destroy:
                    if (f.Length != 10 || !Enum.TryParse(f[3], true, out r.Confidence) || !r.ReadPosition(f, 5)
                        || !TryLong(f[8], out r.Builder) || !TryNearby(f[9], out r.Nearby)) return false;
                    r.Prefab = f[4];
                    break;
            }
            record = r;
            return true;
        }

        public static string Clean(string text)
        {
            return (text ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        }

        private bool ReadPosition(string[] f, int at)
        {
            return TryFloat(f[at], out X) && TryFloat(f[at + 1], out Y) && TryFloat(f[at + 2], out Z);
        }

        private static void AppendNumber(StringBuilder sb, float value)
        {
            sb.Append('\t').Append(value.ToString("0.#", Inv));
        }

        private static bool TryNearby(string text, out long[] ids)
        {
            ids = NoPlayers;
            if (text.Length == 0) return true;
            string[] parts = text.Split(',');
            var result = new long[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                if (!TryLong(parts[i], out result[i])) return false;
            ids = result;
            return true;
        }

        private static bool TryLong(string s, out long v) => long.TryParse(s, NumberStyles.AllowLeadingSign, Inv, out v);

        private static bool TryFloat(string s, out float v) =>
            float.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, Inv, out v);

        private static char TypeCode(RecordType t)
        {
            switch (t)
            {
                case RecordType.Join: return 'J';
                case RecordType.Leave: return 'L';
                case RecordType.Position: return 'P';
                case RecordType.Build: return 'B';
                default: return 'D';
            }
        }

        private static bool TryType(string s, out RecordType t)
        {
            t = RecordType.Join;
            switch (s)
            {
                case "J": return true;
                case "L": t = RecordType.Leave; return true;
                case "P": t = RecordType.Position; return true;
                case "B": t = RecordType.Build; return true;
                case "D": t = RecordType.Destroy; return true;
                default: return false;
            }
        }
    }
}
