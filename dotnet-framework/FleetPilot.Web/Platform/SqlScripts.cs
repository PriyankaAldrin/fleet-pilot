using System.Data.SqlClient;
using System.IO;
using System.Text.RegularExpressions;
using System.Web.Hosting;

namespace FleetPilot.Web.Platform
{
    /// <summary>Runs the scripts in App_Data/Sql. They are safe to run again and only add what is missing.</summary>
    public static class SqlScripts
    {
        public const string Master = "1-Master.sql";
        public const string Client = "2-Client.sql";

        public static void Run(string connectionString, string script)
        {
            var text = File.ReadAllText(HostingEnvironment.MapPath("~/App_Data/Sql/" + script));
            using (var connection = new SqlConnection(connectionString))
            {
                connection.Open();
                // "GO" is a separator for tools, not SQL. The script's own transaction spans the batches.
                foreach (var batch in Regex.Split(text, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase))
                {
                    if (string.IsNullOrWhiteSpace(batch)) continue;
                    using (var command = new SqlCommand(batch, connection) { CommandTimeout = 120 })
                        command.ExecuteNonQuery();
                }
            }
        }
    }
}
