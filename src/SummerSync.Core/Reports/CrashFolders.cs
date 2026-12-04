using System;
using System.Collections.Generic;
using System.Globalization;

namespace SummerSync.Core.Reports
{
    /// <summary>
    /// The folders the game's engine leaves beside the game when it crashes: one per crash, named by the moment
    /// ("2026-11-12_231958"), with the engine's own account of it in "error.log" (the exception, the stack and the loaded
    /// modules) and a memory dump. A game that crashed says nothing in the mod's log or in its own: that folder is all there is.
    /// </summary>
    public static class CrashFolders
    {
        public const string ErrorLog = "error.log";

        private const string Format = "yyyy-MM-dd_HHmmss";

        /// <summary>When the crash of that folder happened, in local time, if its name is one of the engine's.</summary>
        public static bool TryParse(string name, out DateTime when)
        {
            when = default(DateTime);
            return name != null && name.Length == Format.Length
                && DateTime.TryParseExact(name, Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out when);
        }

        /// <summary>
        /// The newest crash among those folder names that is no older than <paramref name="daysBack"/> days and not after
        /// <paramref name="now"/> (a clock set back), or null.
        /// </summary>
        public static string Newest(IEnumerable<string> names, DateTime now, int daysBack)
        {
            string newest = null;
            DateTime newestAt = DateTime.MinValue;
            if (names == null)
            {
                return null;
            }

            foreach (string name in names)
            {
                DateTime when;
                if (!TryParse(name, out when) || when > now.AddMinutes(1.0) || (now - when).TotalDays > daysBack)
                {
                    continue;
                }

                if (newest == null || when > newestAt)
                {
                    newest = name;
                    newestAt = when;
                }
            }

            return newest;
        }
    }
}
