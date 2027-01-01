using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data.Entity;
using System.Data.SqlClient;
using System.Linq;
using System.Text.RegularExpressions;
using FleetPilot.Web.Api;
using FleetPilot.Web.Data;
using FleetPilot.Web.Platform;

namespace FleetPilot.Web.Services
{
    /// <summary>Copies drivers and vehicles from the client's own tables, which are only read.</summary>
    public static class DispatchSync
    {
        private static readonly TimeSpan Every = TimeSpan.FromMinutes(1);
        private static readonly ConcurrentDictionary<int, State> States = new ConcurrentDictionary<int, State>();

        private const int PlateLength = 50;

        private class State { public DateTime Last; }

        private class Row
        {
            public long Id;
            public string Key; // sign in name or plate
            public string A, B, C, D;
        }

        /// <summary>For a request from the app: when the tables can't be read, it goes on with the last copy.</summary>
        public static void TryRun(ClientContext context, bool now = false)
        {
            try { Run(context, now); }
            catch (Exception ex) { ErrorLog.Write(ex, "Reading the client's own tables"); }
        }

        /// <summary>Does nothing for a client without its own tables, or when it ran in the last minute.</summary>
        public static void Run(ClientContext context, bool now = false)
        {
            var map = context.Tables;
            if (map == null) return;
            var state = States.GetOrAdd(context.Client.Id, _ => new State());
            lock (state)
            {
                if (!now && DateTime.UtcNow - state.Last < Every) return;
                var connection = ClientAdmin.ConnectionOf(context.Client);
                var drivers = Read(connection, map.DriverTable, map.DriverId, map.DriverLogin, map.DriverName, map.DriverPhone, null, null);
                var vehicles = Read(connection, map.VehicleTable, map.VehicleId, map.VehiclePlate, map.VehicleMake, map.VehicleModel, map.VehicleYear, map.VehicleKm);
                // Without a person, so the copying does not fill the change history.
                using (var db = new ClientDb(connection, null))
                {
                    Drivers(db, drivers);
                    Vehicles(db, vehicles);
                }
                state.Last = DateTime.UtcNow;
            }
        }

        private static List<Row> Read(string connection, string table, params string[] columns)
        {
            var sql = "SELECT " + string.Join(", ", columns.Select(c => c == null ? "NULL" : TableMap.Quote(c))) + " FROM " + TableMap.Quote(table);
            var rows = new List<Row>();
            using (var c = new SqlConnection(connection))
            using (var q = new SqlCommand(sql, c))
            {
                c.Open();
                using (var r = q.ExecuteReader())
                    while (r.Read())
                        rows.Add(new Row { Id = Convert.ToInt64(r[0]), Key = Text(r[1]), A = Text(r[2]), B = Text(r[3]), C = Text(r[4]), D = Text(r[5]) });
            }
            return rows;
        }

        private static void Drivers(ClientDb db, List<Row> rows)
        {
            var users = db.Users.Include(u => u.Driver).ToList();
            var linked = users.Where(u => u.Driver?.ExternalId != null).ToDictionary(u => u.Driver.ExternalId.Value);
            var others = users.Where(u => !u.IsDeleted && u.Driver != null && u.Driver.ExternalId == null).ToList();
            var targets = new Dictionary<User, Row>();
            foreach (var row in rows)
            {
                if (!linked.TryGetValue(row.Id, out var user))
                {
                    // A driver typed in earlier with this dispatch code is the same person.
                    user = row.Key.Length == 0 ? null : others.FirstOrDefault(u => Same(u.Driver.DispatchCode, row.Key) && u.Driver.ExternalId == null);
                    if (user == null)
                    {
                        user = new User { Role = Roles.Driver, PasswordHash = "", IsActive = true, Email = Unique(row.Id), Name = "", Driver = new Driver { LicenseNo = "" } };
                        db.Users.Add(user);
                    }
                    user.Driver.ExternalId = row.Id;
                }
                if (!user.IsDeleted) targets[user] = row;
            }
            TurnOffMissing(linked.Where(l => !rows.Any(r => r.Id == l.Key)).Select(l => l.Value), rows.Count, u => u.IsActive = false);

            // Two drivers with the same number: neither may sign in with it, because it could open the wrong person's account.
            var taken = new HashSet<string>(users.Where(u => !u.IsDeleted && !targets.ContainsKey(u)).Select(u => u.Email), StringComparer.OrdinalIgnoreCase);
            var shared = Shared(rows.Select(r => r.Key));
            var names = targets.ToDictionary(t => t.Key, t =>
            {
                var login = Cut(t.Value.Key, 256).ToLowerInvariant();
                return login.Length == 0 || shared.Contains(login) || taken.Contains(login) ? Unique(t.Value.Id) : login;
            });
            // First free the numbers that change, so that two drivers can swap them.
            foreach (var t in targets.Where(t => t.Key.Id != 0 && t.Key.Email != names[t.Key])) t.Key.Email = Unique(t.Value.Id);
            db.SaveChanges();
            foreach (var t in targets)
            {
                t.Key.Email = names[t.Key];
                t.Key.Name = Cut(t.Value.A.Length == 0 ? t.Value.Key : t.Value.A, 150);
                t.Key.Phone = t.Value.B.Length == 0 ? null : Cut(t.Value.B, 30);
                t.Key.Driver.DispatchCode = t.Value.Key.Length == 0 ? null : Cut(t.Value.Key, 50);
            }
            db.SaveChanges();
        }

        private static void Vehicles(ClientDb db, List<Row> rows)
        {
            var vehicles = db.Vehicles.ToList();
            var linked = vehicles.Where(v => v.ExternalId != null).ToDictionary(v => v.ExternalId.Value);
            var targets = new Dictionary<Vehicle, Row>();
            foreach (var row in rows.Where(r => r.Key.Length > 0))
            {
                if (!linked.TryGetValue(row.Id, out var vehicle))
                {
                    vehicle = vehicles.FirstOrDefault(v => !v.IsDeleted && v.ExternalId == null && Same(v.PlateNo, Cut(row.Key, PlateLength)));
                    if (vehicle == null)
                    {
                        vehicle = new Vehicle { PlateNo = "#" + row.Id, Make = "", Model = "", IsActive = true, CurrentOdometer = Number(row.D) };
                        db.Vehicles.Add(vehicle);
                    }
                    vehicle.ExternalId = row.Id;
                }
                if (!vehicle.IsDeleted) targets[vehicle] = row;
            }
            TurnOffMissing(linked.Where(l => !rows.Any(r => r.Id == l.Key)).Select(l => l.Value), rows.Count, v => v.IsActive = false);

            var taken = new HashSet<string>(vehicles.Where(v => !v.IsDeleted && !targets.ContainsKey(v)).Select(v => v.PlateNo), StringComparer.OrdinalIgnoreCase);
            var shared = Shared(targets.Values.Select(r => Cut(r.Key, PlateLength)));
            var plates = targets.ToDictionary(t => t.Key, t =>
            {
                var plate = Cut(t.Value.Key, PlateLength).ToUpperInvariant();
                if (!shared.Contains(plate) && !taken.Contains(plate)) return plate;
                var suffix = " #" + t.Value.Id;
                return Cut(plate, PlateLength - suffix.Length) + suffix;
            });
            foreach (var t in targets.Where(t => t.Key.Id != 0 && t.Key.PlateNo != plates[t.Key])) t.Key.PlateNo = "#" + t.Value.Id;
            db.SaveChanges();
            foreach (var t in targets)
            {
                t.Key.PlateNo = plates[t.Key];
                t.Key.Make = Cut(t.Value.A, 50);
                t.Key.Model = Cut(t.Value.B, 50);
                var year = Number(t.Value.C);
                t.Key.Year = year >= 1950 && year <= 2100 ? year : 0;
            }
            db.SaveChanges();
        }

        /// <summary>Gone from the client's table: no longer used, but kept for the reports. An empty table is taken as a mistake.</summary>
        private static void TurnOffMissing<T>(IEnumerable<T> missing, int found, Action<T> turnOff)
        {
            if (found == 0) return;
            foreach (var item in missing) turnOff(item);
        }

        private static HashSet<string> Shared(IEnumerable<string> keys) =>
            new HashSet<string>(keys.GroupBy(k => k, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key), StringComparer.OrdinalIgnoreCase);

        private static string Unique(long id) => "driver-" + id;

        private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        private static string Text(object value) => Convert.ToString(value).Trim();

        private static string Cut(string s, int max) => s.Length <= max ? s : s.Substring(0, max).Trim();

        /// <summary>"12,500 km" is 12500. Anything unclear is 0.</summary>
        private static int Number(string s)
        {
            var m = Regex.Match(s.Replace(",", ""), @"^\d{1,7}(?!\d)");
            return m.Success ? int.Parse(m.Value) : 0;
        }
    }
}
