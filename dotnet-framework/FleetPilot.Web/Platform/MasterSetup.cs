using System;
using System.Data.SqlClient;
using System.Diagnostics;
using System.Linq;
using System.Web;

namespace FleetPilot.Web.Platform
{
    /// <summary>Prepares the panel's own database the first time it is needed, and again after a failure.</summary>
    public static class MasterSetup
    {
        private static readonly object Gate = new object();
        private static volatile bool _ready;
        private static DateTime _lastTry;
        private static string _error;

        /// <summary>Null when the site can be used, otherwise why not.</summary>
        public static string Problem(HttpRequestBase request)
        {
            var settings = Settings.Problem(request);
            if (settings != null) return settings;
            if (_ready) return null;
            lock (Gate)
            {
                if (_ready) return null;
                if (DateTime.UtcNow - _lastTry < TimeSpan.FromSeconds(5)) return _error;
                try
                {
                    CreateDatabaseIfMissing();
                    SqlScripts.Run(Settings.MasterConnection, SqlScripts.Master);
                    AddFirstUser();
                    _ready = true;
                    return null;
                }
                catch (Exception ex) when (ex is SqlException || ex is InvalidOperationException || ex is ArgumentException)
                {
                    Trace.TraceError("Master database: " + ex);
                    return _error = ex.Message;
                }
                finally
                {
                    _lastTry = DateTime.UtcNow;
                }
            }
        }

        private static void CreateDatabaseIfMissing()
        {
            var cs = new SqlConnectionStringBuilder(Settings.MasterConnection) { ConnectRetryCount = 0 };
            try
            {
                using (var c = new SqlConnection(cs.ConnectionString)) c.Open();
            }
            // 4060: the login works but the database is not there. On Azure its size costs money, so you create it.
            catch (SqlException ex) when (ex.Number == 4060 && cs.DataSource.IndexOf("database.windows.net", StringComparison.OrdinalIgnoreCase) < 0)
            {
                var name = cs.InitialCatalog;
                cs.InitialCatalog = "master";
                using (var c = new SqlConnection(cs.ConnectionString))
                {
                    c.Open();
                    using (var command = new SqlCommand("CREATE DATABASE [" + name.Replace("]", "]]") + "]", c)) command.ExecuteNonQuery();
                }
                SqlConnection.ClearAllPools(); // forget the failed attempt
            }
        }

        private static void AddFirstUser()
        {
            using (var db = new MasterDb())
            {
                if (db.PanelUsers.Any()) return;
                if (Settings.PanelAdminEmail.Length == 0 || Settings.PanelAdminPassword.Length == 0)
                    throw new InvalidOperationException("Set PanelAdminEmail and PanelAdminPassword in Web.config for the first sign in.");
                db.PanelUsers.Add(new PanelUser
                {
                    Name = "Owner",
                    Email = Settings.PanelAdminEmail.Trim().ToLowerInvariant(),
                    PasswordHash = Passwords.Hash(Settings.PanelAdminPassword),
                    CreatedAt = DateTime.UtcNow,
                });
                db.SaveChanges();
            }
        }
    }
}
