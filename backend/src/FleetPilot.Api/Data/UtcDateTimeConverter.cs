using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace FleetPilot.Api.Data;

/// <summary>
/// SQL Server's datetime2 has no time zone, so values come back as "unspecified" and would be sent to
/// the app without a "Z", which the phone then reads as local time. Everything is stored in UTC.
/// </summary>
public sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    v => v, v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
