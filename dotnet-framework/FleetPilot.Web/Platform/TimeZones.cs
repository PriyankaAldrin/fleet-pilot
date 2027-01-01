using System;
using System.Collections.Generic;

namespace FleetPilot.Web.Platform
{
    /// <summary>
    /// The .NET Framework only knows Windows names such as "Arabian Standard Time". The common "Asia/Dubai" style
    /// names are accepted too, because the clients' settings use them.
    /// </summary>
    public static class TimeZones
    {
        private static readonly Dictionary<string, string> Windows = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["UTC"] = "UTC",
            ["Asia/Dubai"] = "Arabian Standard Time",
            ["Asia/Muscat"] = "Arabian Standard Time",
            ["Asia/Riyadh"] = "Arab Standard Time",
            ["Asia/Kuwait"] = "Arab Standard Time",
            ["Asia/Qatar"] = "Arab Standard Time",
            ["Asia/Bahrain"] = "Arab Standard Time",
            ["Asia/Kolkata"] = "India Standard Time",
            ["Asia/Karachi"] = "Pakistan Standard Time",
            ["Asia/Singapore"] = "Singapore Standard Time",
            ["Africa/Cairo"] = "Egypt Standard Time",
            ["Europe/Istanbul"] = "Turkey Standard Time",
            ["Europe/London"] = "GMT Standard Time",
            ["Europe/Paris"] = "Romance Standard Time",
            ["Europe/Berlin"] = "W. Europe Standard Time",
            ["America/New_York"] = "Eastern Standard Time",
            ["America/Toronto"] = "Eastern Standard Time",
            ["America/Chicago"] = "Central Standard Time",
            ["America/Denver"] = "Mountain Standard Time",
            ["America/Los_Angeles"] = "Pacific Standard Time",
            ["Australia/Sydney"] = "AUS Eastern Standard Time",
        };

        public static TimeZoneInfo Find(string id)
        {
            id = (id ?? "").Trim();
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(Windows.TryGetValue(id, out var name) ? name : id);
            }
            catch (Exception ex) when (ex is TimeZoneNotFoundException || ex is InvalidTimeZoneException || ex is ArgumentException)
            {
                throw AppError.Rule("'" + id + "' is not a known time zone. Use a name such as Asia/Dubai or Arabian Standard Time.");
            }
        }
    }
}
