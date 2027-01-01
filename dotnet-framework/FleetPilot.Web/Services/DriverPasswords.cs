using System;
using System.Data.SqlClient;
using FleetPilot.Web.Api;
using FleetPilot.Web.Data;
using FleetPilot.Web.Platform;

namespace FleetPilot.Web.Services
{
    /// <summary>
    /// How a driver from the client's own table proves who they are. To support another kind of stored password,
    /// add its name to TableMap and its comparison to Check.
    /// </summary>
    public static class DriverPasswords
    {
        public const string ChangeThere = "This driver's password is kept in the dispatch system. Change it there.";

        /// <summary>False when the password is the one set in the app.</summary>
        public static bool InDispatch(ClientContext context, Driver driver) =>
            driver?.ExternalId != null && context.Tables != null && context.Tables.PasswordCheck != TableMap.PasswordInApp;

        public static bool Check(ClientContext context, Driver driver, string typed)
        {
            var map = context.Tables;
            string stored;
            using (var c = new SqlConnection(ClientAdmin.ConnectionOf(context.Client)))
            using (var q = new SqlCommand("SELECT " + TableMap.Quote(map.DriverPassword) + " FROM " + TableMap.Quote(map.DriverTable) +
                                          " WHERE " + TableMap.Quote(map.DriverId) + " = @id", c))
            {
                q.Parameters.AddWithValue("@id", driver.ExternalId);
                c.Open();
                stored = Convert.ToString(q.ExecuteScalar());
            }
            if (string.IsNullOrWhiteSpace(stored)) return false; // an empty password never opens an account
            switch (map.PasswordCheck)
            {
                case TableMap.PasswordPlain: return string.Equals(stored.Trim(), (typed ?? "").Trim(), StringComparison.Ordinal);
                default: return false;
            }
        }
    }
}
