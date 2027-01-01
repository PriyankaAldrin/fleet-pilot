using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace FleetPilot.Web.Platform
{
    /// <summary>
    /// The names of a client's own driver, vehicle and time tables. Each client can have different ones.
    /// Drivers and vehicles are only read. In the time table the site adds rows and only changes the rows it added.
    /// </summary>
    public class TableMap
    {
        public const string PasswordInApp = "App";
        public const string PasswordPlain = "Plain";

        public string DriverTable { get; set; } = "dbo.tbl_Mst_Driver";
        public string DriverId { get; set; } = "DriverID";
        /// <summary>What the driver types to sign in.</summary>
        public string DriverLogin { get; set; } = "DriverNo";
        public string DriverName { get; set; } = "FullName";
        public string DriverPhone { get; set; } = "PhoneNo";
        public string DriverPassword { get; set; } = "Password";
        /// <summary>PasswordInApp: an admin sets it in the app. PasswordPlain: compared with DriverPassword.</summary>
        public string PasswordCheck { get; set; } = PasswordPlain;

        public string VehicleTable { get; set; } = "dbo.tbl_Mst_Vehicle";
        public string VehicleId { get; set; } = "VehicleID";
        public string VehiclePlate { get; set; } = "RegistrationNo";
        public string VehicleMake { get; set; } = "Manufacturer";
        public string VehicleModel { get; set; } = "Model";
        public string VehicleYear { get; set; } = "YearofManufacturer";
        public string VehicleKm { get; set; } = "StartingKilometer";

        public string TimeTable { get; set; } = "dbo.tbl_Driver_Monitoring";
        public string TimeId { get; set; } = "TransactionId";
        public string TimeDriver { get; set; } = "DriverID";
        public string TimeVehicle { get; set; } = "VehicelID";
        public string TimeIn { get; set; } = "LoginTime";
        public string TimeOut { get; set; } = "LogoutTime";
        public string KmIn { get; set; } = "LoginOdometer";
        public string KmOut { get; set; } = "LogoutOdometer";
        public string LatIn { get; set; } = "Loginlat";
        public string LonIn { get; set; } = "LoginLon";
        public string LatOut { get; set; } = "LogoutLat";
        public string LonOut { get; set; } = "LogoutLon";

        /// <summary>Null when the client does not use its own tables.</summary>
        public static TableMap Of(Client client) =>
            client == null || string.IsNullOrEmpty(client.ExistingTables) ? null : JsonConvert.DeserializeObject<TableMap>(client.ExistingTables);

        public string ToJson() => JsonConvert.SerializeObject(this);

        /// <summary>Puts a name in brackets. Names come from the panel, so anything unusual is refused.</summary>
        public static string Quote(string name)
        {
            var parts = (name ?? "").Trim().Split('.');
            if (parts.Length > 2 || parts.Any(p => !Regex.IsMatch(p, @"^[\p{L}_][\p{L}\p{N}_ ]{0,127}$")))
                throw AppError.Rule("'" + name + "' is not a table or column name.");
            return string.Join(".", parts.Select(p => "[" + p + "]"));
        }

        /// <summary>Checks the names against the database and describes what was found. Changes nothing.</summary>
        public string Check(string connectionString)
        {
            if (PasswordCheck != PasswordInApp && PasswordCheck != PasswordPlain) throw AppError.Rule("Choose how passwords are checked.");
            using (var c = new SqlConnection(connectionString))
            {
                c.Open();
                CheckTable(c, DriverTable, DriverId, DriverLogin, DriverName, DriverPhone, DriverPassword);
                CheckTable(c, VehicleTable, VehicleId, VehiclePlate, VehicleMake, VehicleModel, VehicleYear, VehicleKm);
                CheckTable(c, TimeTable, TimeId, TimeDriver, TimeVehicle, TimeIn, TimeOut, KmIn, KmOut, LatIn, LonIn, LatOut, LonOut);
                foreach (var right in new[] { "INSERT", "UPDATE" })
                    using (var q = new SqlCommand("SELECT HAS_PERMS_BY_NAME(@table, 'OBJECT', @right)", c))
                    {
                        q.Parameters.AddWithValue("@table", Quote(TimeTable));
                        q.Parameters.AddWithValue("@right", right);
                        if (!Equals(q.ExecuteScalar(), 1)) throw AppError.Rule("The database user may not " + right + " in " + TimeTable + ".");
                    }

                var logins = new List<string>();
                var passwords = new List<string>();
                using (var q = new SqlCommand("SELECT " + Quote(DriverLogin) + ", " + Quote(DriverPassword) + " FROM " + Quote(DriverTable), c))
                using (var r = q.ExecuteReader())
                    while (r.Read())
                    {
                        logins.Add(Convert.ToString(r[0]).Trim().ToLowerInvariant());
                        passwords.Add(Convert.ToString(r[1]).Trim());
                    }
                int vehicles;
                using (var q = new SqlCommand("SELECT COUNT(*) FROM " + Quote(VehicleTable), c)) vehicles = (int)q.ExecuteScalar();

                var cannot = logins.Count(l => l.Length == 0) + logins.Where(l => l.Length > 0).GroupBy(l => l).Where(g => g.Count() > 1).Sum(g => g.Count());
                return "Connected to this client's tables: " + logins.Count + " drivers and " + vehicles + " vehicles. " +
                    (cannot == 0 ? "" : cannot + " drivers have no " + DriverLogin + " or share one, so they cannot sign in with it. ") +
                    "Passwords in " + DriverTable + ": " + Describe(passwords) + ".";
            }
        }

        private static void CheckTable(SqlConnection c, string table, params string[] columns)
        {
            try
            {
                using (var q = new SqlCommand("SELECT TOP 0 " + string.Join(", ", columns.Select(Quote)) + " FROM " + Quote(table), c)) q.ExecuteNonQuery();
            }
            catch (SqlException ex)
            {
                throw AppError.Rule("Check the names for " + table + ": " + ex.Message);
            }
        }

        /// <summary>Only counts by kind, never a password.</summary>
        private static string Describe(List<string> passwords)
        {
            var kinds = passwords.GroupBy(KindOf).OrderByDescending(g => g.Count()).Select(g => g.Count() + " " + g.Key).ToList();
            return kinds.Count == 0 ? "none" : string.Join(", ", kinds);
        }

        private static string KindOf(string p)
        {
            if (p.Length == 0) return "empty";
            if (p.StartsWith("$2", StringComparison.Ordinal) && p.Length == 60) return "bcrypt hashes";
            if (Regex.IsMatch(p, "^([0-9a-fA-F]{32}|[0-9a-fA-F]{40}|[0-9a-fA-F]{64})$")) return "look hashed";
            if (p.Length >= 16 && p.Length % 4 == 0 && Regex.IsMatch(p, "^[A-Za-z0-9+/]+={0,2}$")) return "look encrypted";
            return "look like plain text";
        }
    }
}
