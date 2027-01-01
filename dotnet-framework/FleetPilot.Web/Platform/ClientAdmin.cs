using System;
using System.Collections.Generic;
using System.Data.SqlClient;
using System.Linq;
using System.Text.RegularExpressions;

namespace FleetPilot.Web.Platform
{
    /// <summary>What the panel form collects. A blank password keeps the saved one when editing.</summary>
    public class ClientForm
    {
        public string Name { get; set; }
        public string Code { get; set; }
        public string TimeZone { get; set; } = "Asia/Dubai";
        public string Server { get; set; }
        public string Database { get; set; }
        public string DbUser { get; set; }
        public string DbPassword { get; set; }
        public bool Encrypt { get; set; }
        public bool TrustServerCertificate { get; set; }
    }

    /// <summary>Everything the panel can do with clients.</summary>
    public sealed class ClientAdmin : IDisposable
    {
        private readonly MasterDb _db = new MasterDb();

        public void Dispose() => _db.Dispose();

        public List<Client> List() => _db.Clients.AsNoTracking().OrderBy(c => c.Name).ToList();

        public Client Get(int id) =>
            _db.Clients.FirstOrDefault(c => c.Id == id) ?? throw AppError.NotFound("This client was not found.");

        public static string ConnectionOf(Client c) =>
            // The .NET 8 version writes this name with spaces, which the .NET Framework does not know.
            Secrets.Unprotect(c.ConnectionStringEncrypted).Replace("Trust Server Certificate", "TrustServerCertificate");

        public ClientForm ToForm(Client c)
        {
            var form = new ClientForm { Name = c.Name, Code = c.Code, TimeZone = c.TimeZone };
            SqlConnectionStringBuilder cs;
            try { cs = new SqlConnectionStringBuilder(ConnectionOf(c)); }
            catch (AppError) { return form; } // saved with another key: the connection has to be typed again
            form.Server = cs.DataSource;
            form.Database = cs.InitialCatalog;
            form.DbUser = cs.UserID;
            form.Encrypt = cs.Encrypt;
            form.TrustServerCertificate = cs.TrustServerCertificate;
            return form;
        }

        public Client Save(int? id, ClientForm f)
        {
            var code = (f.Code ?? "").Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(f.Name)) throw AppError.Rule("Enter the client's name.");
            if (f.Name.Trim().Length > 150) throw AppError.Rule("The client's name can have up to 150 characters.");
            if (!Regex.IsMatch(code, "^[a-z0-9][a-z0-9-]{1,38}$"))
                throw AppError.Rule("The client code may only have letters, numbers and dashes (2 to 39 characters).");
            if (string.IsNullOrWhiteSpace(f.Server) || string.IsNullOrWhiteSpace(f.Database) || string.IsNullOrWhiteSpace(f.DbUser))
                throw AppError.Rule("Enter the SQL Server name, database name and user.");
            TimeZones.Find(f.TimeZone);
            if (_db.Clients.Any(c => c.Code == code && c.Id != (id ?? 0)))
                throw AppError.Conflict("The code '" + code + "' is already used by another client.");

            var client = id == null ? new Client { CreatedAt = DateTime.UtcNow, IsActive = true } : Get(id.Value);
            SqlConnectionStringBuilder old = null;
            if (id != null)
            {
                try { old = new SqlConnectionStringBuilder(ConnectionOf(client)); }
                catch (AppError) { } // saved with another key: a new password is required below
            }
            var password = string.IsNullOrEmpty(f.DbPassword) ? old?.Password : f.DbPassword;
            if (string.IsNullOrEmpty(password)) throw AppError.Rule("Enter the database password.");

            var cs = new SqlConnectionStringBuilder
            {
                DataSource = f.Server.Trim(),
                InitialCatalog = f.Database.Trim(),
                UserID = f.DbUser.Trim(),
                Password = password,
                ConnectTimeout = 15,
            };
            if (f.Encrypt) cs.Encrypt = true;
            if (f.TrustServerCertificate) cs.TrustServerCertificate = true;
            // Pointing a client at another database means its tables have to be checked again.
            if (old == null || old.DataSource != cs.DataSource || old.InitialCatalog != cs.InitialCatalog) client.TablesReadyAt = null;

            client.Name = f.Name.Trim();
            client.Code = code;
            client.TimeZone = f.TimeZone.Trim();
            client.ConnectionStringEncrypted = Secrets.Protect(cs.ConnectionString);
            if (id == null) _db.Clients.Add(client);
            _db.SaveChanges();
            return client;
        }

        /// <summary>Opens a connection without changing anything.</summary>
        public void Test(int id) => Connect(ConnectionOf(Get(id)));

        /// <summary>
        /// Adds the app's tables to the client's database, in their own "fleetpilot" schema, and the first app
        /// admin when there is none. The client's existing tables are not touched.
        /// </summary>
        public void SetUp(int id, string adminName, string adminEmail, string adminPassword)
        {
            var client = Get(id);
            var connectionString = ConnectionOf(client);
            Connect(connectionString);
            try
            {
                SqlScripts.Run(connectionString, SqlScripts.Client);
                AddFirstAdmin(connectionString, adminName, adminEmail, adminPassword);
            }
            catch (SqlException ex)
            {
                throw AppError.Rule("The tables could not be set up: " + ex.Message);
            }
            client.TablesReadyAt = DateTime.UtcNow;
            _db.SaveChanges();
        }

        private static readonly HashSet<string> Current = new HashSet<string>();

        /// <summary>After a new version of this site, adds what is missing to the client's Fleet Pilot tables.</summary>
        public static void EnsureCurrentTables(string connectionString)
        {
            lock (Current)
            {
                if (Current.Contains(connectionString)) return;
                bool old;
                using (var c = new SqlConnection(connectionString))
                using (var q = new SqlCommand("SELECT CASE WHEN COL_LENGTH('fleetpilot.Shifts', 'ExternalId') IS NULL THEN 1 ELSE 0 END", c))
                {
                    c.Open();
                    old = (int)q.ExecuteScalar() == 1;
                }
                if (old) SqlScripts.Run(connectionString, SqlScripts.Client);
                Current.Add(connectionString);
            }
        }

        /// <summary>Checks and saves the client's own tables, and copies the drivers and vehicles. Null stops using them.</summary>
        public string SaveTables(int id, TableMap map)
        {
            var client = Get(id);
            if (map == null)
            {
                client.ExistingTables = null;
                _db.SaveChanges();
                return "Saved. This client uses only Fleet Pilot's own tables.";
            }
            if (client.TablesReadyAt == null) throw AppError.Rule("Set up the tables (step 2) first.");
            try
            {
                var found = map.Check(ConnectionOf(client));
                client.ExistingTables = map.ToJson();
                using (var context = new Api.ClientContext(client, null)) Services.DispatchSync.Run(context, true);
                _db.SaveChanges();
                return found;
            }
            catch (Exception ex) when (ex is SqlException || ex is System.Data.Entity.Infrastructure.DbUpdateException)
            {
                throw AppError.Rule("The client's tables could not be read: " + ex.GetBaseException().Message);
            }
        }

        /// <summary>Returns the new key. Any earlier key stops working.</summary>
        public string NewKey(int id)
        {
            var client = Get(id);
            var key = "fp_" + Tokens.Create(32);
            client.ApiKeyHash = Tokens.Hash(key);
            client.ApiKeyCreatedAt = DateTime.UtcNow;
            _db.SaveChanges();
            return key;
        }

        public void SetActive(int id, bool active)
        {
            Get(id).IsActive = active;
            _db.SaveChanges();
        }

        private static void AddFirstAdmin(string connectionString, string name, string email, string password)
        {
            using (var c = new SqlConnection(connectionString))
            {
                c.Open();
                using (var q = new SqlCommand("SELECT COUNT(*) FROM fleetpilot.Users WHERE Role = N'Admin' AND IsDeleted = 0", c))
                    if ((int)q.ExecuteScalar() > 0) return;

                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(email) || !email.Contains("@"))
                    throw AppError.Rule("The tables are ready. Now enter a name, email and password for this client's first admin.");
                Passwords.EnsureStrong(password);
                using (var q = new SqlCommand(@"INSERT INTO fleetpilot.Users (Name, Email, PasswordHash, Role, IsActive, CreatedAt, IsDeleted)
                                                VALUES (@name, @email, @hash, N'Admin', 1, SYSUTCDATETIME(), 0)", c))
                {
                    q.Parameters.AddWithValue("@name", name.Trim());
                    q.Parameters.AddWithValue("@email", email.Trim().ToLowerInvariant());
                    q.Parameters.AddWithValue("@hash", Passwords.Hash(password));
                    q.ExecuteNonQuery();
                }
            }
        }

        private static void Connect(string connectionString)
        {
            try
            {
                // Without retries a wrong name is reported at once instead of after 10 seconds.
                var once = new SqlConnectionStringBuilder(connectionString) { ConnectRetryCount = 0 };
                using (var c = new SqlConnection(once.ConnectionString)) c.Open();
            }
            catch (Exception ex) when (ex is SqlException || ex is InvalidOperationException)
            {
                throw AppError.Rule("Could not connect to the database: " + ex.Message);
            }
        }
    }
}
