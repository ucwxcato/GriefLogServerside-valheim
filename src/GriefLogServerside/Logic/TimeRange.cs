using System;
using System.Globalization;

namespace GriefLogServerside.Logic
{
    /// <summary>Reads the dates and times an admin types. Everything here is the admin's local time.</summary>
    public static class TimeRange
    {
        public const string DateFormat = "yyyy-MM-dd";
        public const string TimeFormat = "HH:mm:ss";
        public const string Usage = "Usage: grieflog | grieflog 12h | grieflog 12h 6h | grieflog 2026-12-28T18:00 2026-12-28T22:00";

        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static readonly string[] Dates = { "yyyy-M-d" };
        private static readonly string[] Times = { "H:m:s", "H:m" };
        private static readonly string[] Both = { "yyyy-M-d'T'H:m:s", "yyyy-M-d'T'H:m" };

        public static bool TryDate(string text, out DateTime date) =>
            DateTime.TryParseExact(text.Trim(), Dates, Inv, DateTimeStyles.None, out date);

        public static bool TryTime(string text, out TimeSpan time)
        {
            bool ok = DateTime.TryParseExact(text.Trim(), Times, Inv, DateTimeStyles.NoCurrentDateDefault, out DateTime t);
            time = t.TimeOfDay;
            return ok;
        }

        /// <summary>Arguments after the command name. None means the last two hours.</summary>
        public static bool TryArguments(string[] args, DateTime now, out DateTime from, out DateTime to)
        {
            from = now.AddHours(-2);
            to = now;
            if (args.Length == 0) return true;
            if (args.Length > 2 || !TryMoment(args[0], now, out from)) return false;
            if (args.Length == 2 && !TryMoment(args[1], now, out to)) return false;
            return from < to;
        }

        private static bool TryMoment(string text, DateTime now, out DateTime moment)
        {
            if (DateTime.TryParseExact(text, Both, Inv, DateTimeStyles.None, out moment)) return true;
            if (text.Length < 2 || !int.TryParse(text.Substring(0, text.Length - 1), NumberStyles.None, Inv, out int n) || n > 100000) return false;
            switch (char.ToLowerInvariant(text[text.Length - 1]))
            {
                case 'm': moment = now.AddMinutes(-n); return true;
                case 'h': moment = now.AddHours(-n); return true;
                case 'd': moment = now.AddDays(-n); return true;
                default: return false;
            }
        }

        public static long ToUnix(DateTime local) =>
            new DateTimeOffset(DateTime.SpecifyKind(local, DateTimeKind.Local)).ToUnixTimeMilliseconds();

        public static DateTime ToLocal(long unix) => DateTimeOffset.FromUnixTimeMilliseconds(unix).LocalDateTime;

        public static string Stamp(long unix) => ToLocal(unix).ToString(DateFormat + " " + TimeFormat, Inv);

        public static string Clock(long unix) => ToLocal(unix).ToString(TimeFormat, Inv);

        public static string Duration(long ms)
        {
            var t = TimeSpan.FromMilliseconds(ms);
            if (t.TotalSeconds < 1) return "under 1s";
            if (t.TotalMinutes < 1) return (int)t.TotalSeconds + "s";
            if (t.TotalHours < 1) return t.Minutes + "m " + t.Seconds + "s";
            return (int)t.TotalHours + "h " + t.Minutes + "m";
        }
    }
}
