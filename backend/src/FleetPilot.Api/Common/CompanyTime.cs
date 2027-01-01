using FleetPilot.Api.Platform;

namespace FleetPilot.Api.Common;

/// <summary>Converts between the client's local calendar days and UTC instants.</summary>
public sealed class CompanyTime(ICurrentClient client, IClock clock)
{
    private readonly TimeZoneInfo _zone = Resolve(client.Require().TimeZone);

    /// <summary>
    /// Accepts IANA ids ("Asia/Dubai") and Windows ids ("Arabian Standard Time") on any OS.
    /// Older Windows servers without ICU only know Windows ids, so IANA ids are converted there.
    /// </summary>
    public static TimeZoneInfo Resolve(string id)
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (TimeZoneNotFoundException)
        {
            if (TimeZoneInfo.TryConvertIanaIdToWindowsId(id, out var windowsId))
                return TimeZoneInfo.FindSystemTimeZoneById(windowsId);
            if (TimeZoneInfo.TryConvertWindowsIdToIanaId(id, out var ianaId))
                return TimeZoneInfo.FindSystemTimeZoneById(ianaId);
            throw new InvalidOperationException($"'{id}' is not a known time zone.");
        }
    }

    public TimeZoneInfo Zone => _zone;

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(clock.UtcNow, _zone));

    /// <summary>UTC instant at which the given local day starts.</summary>
    public DateTime StartOfDayUtc(DateOnly day) =>
        TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Unspecified), _zone);

    /// <summary>Inclusive local date range converted to a half open UTC range [from, to).</summary>
    public (DateTime FromUtc, DateTime ToUtc) RangeUtc(DateOnly from, DateOnly to) =>
        (StartOfDayUtc(from), StartOfDayUtc(to.AddDays(1)));

    /// <summary>A time without an offset is taken as the client's local time.</summary>
    public DateTime ToUtc(DateTime value) => value.Kind == DateTimeKind.Unspecified
        ? TimeZoneInfo.ConvertTimeToUtc(value, _zone)
        : value.ToUniversalTime();

    public DateTime ToLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _zone);
}
