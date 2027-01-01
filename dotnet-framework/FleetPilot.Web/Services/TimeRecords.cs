using System;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using FleetPilot.Web.Api;
using FleetPilot.Web.Data;
using FleetPilot.Web.Platform;

namespace FleetPilot.Web.Services
{
    /// <summary>
    /// Also keeps each shift in the client's own time table. Only rows added here are ever changed,
    /// found by the id kept on the shift. Times are the client's local time.
    /// </summary>
    public static class TimeRecords
    {
        /// <summary>The new row's id, or null when this client, driver or vehicle has no own tables.</summary>
        public static long? Add(ClientContext context, Shift shift)
        {
            var map = context.Tables;
            if (map == null || shift.Driver.ExternalId == null || shift.Vehicle.ExternalId == null) return null;
            try
            {
                var table = TableMap.Quote(map.TimeTable);
                var id = TableMap.Quote(map.TimeId);
                var columns = Names(map.TimeDriver, map.TimeVehicle, map.TimeIn, map.KmIn, map.LatIn, map.LonIn);
                const string values = "@driver, @vehicle, @time, @km, @lat, @lon";
                var numbered = context.Db.Database.SqlQuery<int?>("SELECT COLUMNPROPERTY(OBJECT_ID(@table), @column, 'IsIdentity')",
                    new SqlParameter("@table", table), new SqlParameter("@column", map.TimeId.Trim())).Single() == 1;
                var sql = numbered
                    ? "INSERT INTO " + table + " (" + columns + ") VALUES (" + values + "); SELECT CAST(SCOPE_IDENTITY() AS bigint);"
                    : "DECLARE @id bigint = (SELECT ISNULL(MAX(" + id + "), 0) + 1 FROM " + table + " WITH (TABLOCKX, HOLDLOCK)); " +
                      "INSERT INTO " + table + " (" + id + ", " + columns + ") VALUES (@id, " + values + "); SELECT @id;";
                return context.Db.Database.SqlQuery<long>(sql,
                    new SqlParameter("@driver", shift.Driver.ExternalId), new SqlParameter("@vehicle", shift.Vehicle.ExternalId),
                    Time("@time", context.Time.ToLocal(shift.StartTime)), Text("@km", shift.StartKm),
                    Text("@lat", shift.StartLatitude), Text("@lon", shift.StartLongitude)).Single();
            }
            catch (SqlException ex)
            {
                throw Failed(ex, map);
            }
        }

        /// <summary>After sign out, or when an admin corrects the odometer.</summary>
        public static void Update(ClientContext context, Shift shift)
        {
            var map = context.Tables;
            if (map == null || shift.ExternalId == null || shift.Driver.ExternalId == null) return;
            try
            {
                var changed = context.Db.Database.ExecuteSqlCommand(
                    "UPDATE " + TableMap.Quote(map.TimeTable) + " SET " +
                    TableMap.Quote(map.KmIn) + " = @kmIn, " + TableMap.Quote(map.TimeOut) + " = @time, " + TableMap.Quote(map.KmOut) + " = @km, " +
                    TableMap.Quote(map.LatOut) + " = @lat, " + TableMap.Quote(map.LonOut) + " = @lon" +
                    " WHERE " + TableMap.Quote(map.TimeId) + " = @id AND " + TableMap.Quote(map.TimeDriver) + " = @driver",
                    new SqlParameter("@id", shift.ExternalId), new SqlParameter("@driver", shift.Driver.ExternalId), Text("@kmIn", shift.StartKm),
                    Time("@time", shift.EndTime == null ? (DateTime?)null : context.Time.ToLocal(shift.EndTime.Value)),
                    Text("@km", shift.EndKm), Text("@lat", shift.EndLatitude), Text("@lon", shift.EndLongitude));
                if (changed == 0) ErrorLog.Write(new InvalidOperationException("Row " + shift.ExternalId + " is no longer in " + map.TimeTable + "."), "Shift " + shift.Id);
            }
            catch (SqlException ex)
            {
                throw Failed(ex, map);
            }
        }

        private static AppError Failed(SqlException ex, TableMap map)
        {
            ErrorLog.Write(ex, map.TimeTable);
            return new AppError(500, "Your time could not be saved in the dispatch system. Try again, or tell your administrator.");
        }

        private static string Names(params string[] columns) => string.Join(", ", columns.Select(TableMap.Quote));

        private static SqlParameter Time(string name, DateTime? value) =>
            new SqlParameter(name, System.Data.SqlDbType.DateTime) { Value = (object)value ?? DBNull.Value };

        private static SqlParameter Text(string name, IFormattable value) =>
            new SqlParameter(name, System.Data.SqlDbType.NVarChar, 50) { Value = (object)value?.ToString(null, CultureInfo.InvariantCulture) ?? DBNull.Value };
    }
}
