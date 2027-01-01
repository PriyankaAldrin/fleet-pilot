using System;
using System.Collections.Generic;
using System.Linq;
using FleetPilot.Web.Data;
using FleetPilot.Web.Platform;

namespace FleetPilot.Web.Api
{
    // What the API receives and returns. In JSON the names start with a small letter, and times are UTC ("...Z").

    // ---------- lists ----------

    public class PageQuery
    {
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 20;
        public string Search { get; set; }
    }

    public class Paged<T>
    {
        public List<T> Items { get; set; }
        public int Page { get; set; }
        public int PageSize { get; set; }
        public int TotalCount { get; set; }
        public int TotalPages => (int)Math.Ceiling(TotalCount / (double)PageSize);
    }

    public static class Paging
    {
        /// <summary>The query must already be ordered.</summary>
        public static Paged<TDto> Page<T, TDto>(this IQueryable<T> query, PageQuery q, Func<T, TDto> map)
        {
            var page = Math.Max(1, q.Page);
            var size = q.PageSize < 1 ? 20 : Math.Min(q.PageSize, 100);
            return new Paged<TDto>
            {
                TotalCount = query.Count(),
                Items = query.Skip((page - 1) * size).Take(size).ToList().Select(map).ToList(),
                Page = page,
                PageSize = size,
            };
        }
    }

    // ---------- sign in ----------

    public class LoginRequest
    {
        public string ClientCode { get; set; }
        public string Email { get; set; }
        public string Password { get; set; }
    }

    public class RefreshRequest
    {
        public string RefreshToken { get; set; }
    }

    public class ChangePasswordRequest
    {
        public string CurrentPassword { get; set; }
        public string NewPassword { get; set; }
    }

    public class AuthResponse
    {
        public string AccessToken { get; set; }
        public DateTime AccessTokenExpiresAt { get; set; }
        public string RefreshToken { get; set; }
        public DateTime RefreshTokenExpiresAt { get; set; }
        public UserDto User { get; set; }
        public string ClientName { get; set; }
    }

    public class UserDto
    {
        public UserDto(User u)
        {
            Id = u.Id; Name = u.Name; Email = u.Email; Phone = u.Phone; Role = u.Role; IsActive = u.IsActive; CreatedAt = u.CreatedAt;
        }

        public int Id { get; }
        public string Name { get; }
        public string Email { get; }
        public string Phone { get; }
        public string Role { get; }
        public bool IsActive { get; }
        public DateTime CreatedAt { get; }
    }

    // ---------- admins, drivers, vehicles ----------

    public class UserListQuery : PageQuery
    {
        public bool? IsActive { get; set; }
    }

    public class AdminRequest
    {
        public string Name { get; set; }
        public string Email { get; set; }
        public string Phone { get; set; }
        /// <summary>When adding.</summary>
        public string Password { get; set; }
        /// <summary>When changing; empty keeps the old one.</summary>
        public string NewPassword { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public class DriverRequest : AdminRequest
    {
        public string LicenseNo { get; set; }
        /// <summary>yyyy-MM-dd</summary>
        public string LicenseExpiry { get; set; }
        public string DispatchCode { get; set; }
    }

    public class AdminDto
    {
        public AdminDto(User u)
        {
            Id = u.Id; Name = u.Name; Email = u.Email; Phone = u.Phone; IsActive = u.IsActive; CreatedAt = u.CreatedAt;
        }

        public int Id { get; }
        public string Name { get; }
        public string Email { get; }
        public string Phone { get; }
        public bool IsActive { get; }
        public DateTime CreatedAt { get; }
    }

    public class DriverDto : AdminDto
    {
        public DriverDto(Driver d) : base(d.User)
        {
            LicenseNo = d.LicenseNo; LicenseExpiry = Dates.Text(d.LicenseExpiry); DispatchCode = d.DispatchCode; FromDispatch = d.ExternalId != null;
        }

        public string LicenseNo { get; }
        public string LicenseExpiry { get; }
        public string DispatchCode { get; }
        /// <summary>Comes from the client's own table, so only some fields can be changed here.</summary>
        public bool FromDispatch { get; }
    }

    public class VehicleRequest
    {
        public string PlateNo { get; set; }
        public string Make { get; set; }
        public string Model { get; set; }
        public int Year { get; set; }
        public string Color { get; set; }
        public int CurrentOdometer { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public class VehicleDto
    {
        public VehicleDto(Vehicle v, bool inUse)
        {
            Id = v.Id; PlateNo = v.PlateNo; Make = v.Make; Model = v.Model; Year = v.Year; Color = v.Color;
            CurrentOdometer = v.CurrentOdometer; IsActive = v.IsActive; InUse = inUse; CreatedAt = v.CreatedAt; FromDispatch = v.ExternalId != null;
        }

        public int Id { get; }
        public string PlateNo { get; }
        public string Make { get; }
        public string Model { get; }
        public int Year { get; }
        public string Color { get; }
        public int CurrentOdometer { get; }
        public bool IsActive { get; }
        public bool InUse { get; }
        /// <summary>Comes from the client's own table, so only some fields can be changed here.</summary>
        public bool FromDispatch { get; }
        public DateTime CreatedAt { get; }
    }

    // ---------- bookings ----------

    /// <summary>Sent by the dispatch system. Sending the same reference again updates the booking.</summary>
    public class PushBookingRequest
    {
        public string Reference { get; set; }
        public string DriverCode { get; set; }
        public string DriverEmail { get; set; }
        /// <summary>With an offset or "Z", or without one for the client's local time.</summary>
        public DateTime PickupTime { get; set; }
        public string PickupLocation { get; set; }
        public string DropoffLocation { get; set; }
        public string PassengerName { get; set; }
        public string PassengerPhone { get; set; }
        public int? Passengers { get; set; }
        public string Notes { get; set; }
    }

    public class CancelBookingRequest
    {
        public string Reference { get; set; }
    }

    public class DispatchChangesQuery : PageQuery
    {
        public string Reference { get; set; }
        /// <summary>Text, because a time with and without an offset mean different things.</summary>
        public string ChangedSince { get; set; }
    }

    public class BookingListQuery : PageQuery
    {
        public int? DriverId { get; set; }
        public string Status { get; set; }
        /// <summary>True for bookings that still need the driver: assigned or accepted.</summary>
        public bool? Open { get; set; }
    }

    public class BookingDto
    {
        /// <summary>Needs Driver.User and, when set, Shift.Vehicle.</summary>
        public BookingDto(Booking b)
        {
            Id = b.Id; Reference = b.Reference; DriverId = b.DriverId; DriverName = b.Driver.User.Name;
            PickupTime = b.PickupTime; PickupLocation = b.PickupLocation; DropoffLocation = b.DropoffLocation;
            PassengerName = b.PassengerName; PassengerPhone = b.PassengerPhone; Passengers = b.Passengers; Notes = b.Notes;
            Status = b.Status; AssignedAt = b.AssignedAt; AcceptedAt = b.AcceptedAt; CompletedAt = b.CompletedAt;
            CancelledAt = b.CancelledAt; ShiftId = b.ShiftId; VehiclePlateNo = b.Shift?.Vehicle?.PlateNo; UpdatedAt = b.UpdatedAt;
        }

        public int Id { get; }
        public string Reference { get; }
        public int DriverId { get; }
        public string DriverName { get; }
        public DateTime PickupTime { get; }
        public string PickupLocation { get; }
        public string DropoffLocation { get; }
        public string PassengerName { get; }
        public string PassengerPhone { get; }
        public int? Passengers { get; }
        public string Notes { get; }
        public string Status { get; }
        public DateTime AssignedAt { get; }
        public DateTime? AcceptedAt { get; }
        public DateTime? CompletedAt { get; }
        public DateTime? CancelledAt { get; }
        public int? ShiftId { get; }
        public string VehiclePlateNo { get; }
        public DateTime UpdatedAt { get; }
    }

    // ---------- shifts ----------

    public class ShiftListQuery : PageQuery
    {
        public int? DriverId { get; set; }
        public int? VehicleId { get; set; }
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public string Status { get; set; }
        public bool? Flagged { get; set; }
        /// <summary>When true, only flagged shifts that have not been reviewed yet.</summary>
        public bool? NeedsReview { get; set; }
    }

    public class ReviewShiftRequest
    {
        public int? StartKm { get; set; }
        public int? EndKm { get; set; }
        public string ReviewNotes { get; set; }
    }

    public class ShiftDto
    {
        /// <summary>Needs Driver.User and Vehicle.</summary>
        public ShiftDto(Shift s)
        {
            Id = s.Id; ClientId = s.ClientId; DriverId = s.DriverId; DriverName = s.Driver.User.Name;
            VehicleId = s.VehicleId; VehiclePlateNo = s.Vehicle.PlateNo; VehicleDescription = s.Vehicle.Make + " " + s.Vehicle.Model;
            StartTime = s.StartTime; EndTime = s.EndTime; StartKm = s.StartKm; EndKm = s.EndKm; DistanceKm = s.EndKm - s.StartKm;
            DurationHours = s.EndTime == null ? (double?)null : Math.Round((s.EndTime.Value - s.StartTime).TotalHours, 2);
            StartPhotoUrl = s.StartPhotoUrl == null ? null : "/api/v1/shifts/" + s.Id + "/photos/start";
            EndPhotoUrl = s.EndPhotoUrl == null ? null : "/api/v1/shifts/" + s.Id + "/photos/end";
            StartKmOcr = s.StartKmOcr; EndKmOcr = s.EndKmOcr; StartKmServerOcr = s.StartKmServerOcr; EndKmServerOcr = s.EndKmServerOcr;
            OcrConfidence = s.OcrConfidence; KmManuallyEdited = s.KmManuallyEdited;
            StartLatitude = s.StartLatitude; StartLongitude = s.StartLongitude; EndLatitude = s.EndLatitude; EndLongitude = s.EndLongitude;
            RecordedOffline = s.RecordedOffline; Status = s.Status; Notes = s.Notes; IsFlagged = s.IsFlagged;
            FlagReasons = SplitReasons(s.FlagReasons); ReviewedAt = s.ReviewedAt; ReviewNotes = s.ReviewNotes;
        }

        public static List<string> SplitReasons(string reasons) =>
            (reasons ?? "").Split(';').Select(r => r.Trim()).Where(r => r.Length > 0).ToList();

        public int Id { get; }
        public Guid ClientId { get; }
        public int DriverId { get; }
        public string DriverName { get; }
        public int VehicleId { get; }
        public string VehiclePlateNo { get; }
        public string VehicleDescription { get; }
        public DateTime StartTime { get; }
        public DateTime? EndTime { get; }
        public int StartKm { get; }
        public int? EndKm { get; }
        public int? DistanceKm { get; }
        public double? DurationHours { get; }
        public string StartPhotoUrl { get; }
        public string EndPhotoUrl { get; }
        public int? StartKmOcr { get; }
        public int? EndKmOcr { get; }
        public int? StartKmServerOcr { get; }
        public int? EndKmServerOcr { get; }
        public double? OcrConfidence { get; }
        public bool KmManuallyEdited { get; }
        public double? StartLatitude { get; }
        public double? StartLongitude { get; }
        public double? EndLatitude { get; }
        public double? EndLongitude { get; }
        public bool RecordedOffline { get; }
        public string Status { get; }
        public string Notes { get; }
        public bool IsFlagged { get; }
        public List<string> FlagReasons { get; }
        public DateTime? ReviewedAt { get; }
        public string ReviewNotes { get; }
    }

    // ---------- dashboard, change history, reports ----------

    public class DashboardDto
    {
        public int ActiveShifts { get; set; }
        public int ShiftsToday { get; set; }
        public int KmToday { get; set; }
        public int FlaggedAwaitingReview { get; set; }
        public int ActiveDrivers { get; set; }
        public int ActiveVehicles { get; set; }
        public List<ShiftDto> ActiveShiftList { get; set; }
        public List<ShiftDto> RecentFlagged { get; set; }
    }

    public class AuditLogQuery : PageQuery
    {
        public string EntityType { get; set; }
        public string EntityId { get; set; }
    }

    public class ReportQuery
    {
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        /// <summary>json, pdf or xlsx</summary>
        public string Format { get; set; }
    }

    public class ReportShiftLine
    {
        public int ShiftId { get; set; }
        public DateTime StartLocal { get; set; }
        public DateTime? EndLocal { get; set; }
        /// <summary>The vehicle on a driver's report, the driver on a vehicle's.</summary>
        public string Counterpart { get; set; }
        public int StartKm { get; set; }
        public int? EndKm { get; set; }
        public int DistanceKm { get; set; }
        public double Hours { get; set; }
        public bool IsFlagged { get; set; }
    }

    public class ReportTotals
    {
        public int Shifts { get; set; }
        public int CompletedShifts { get; set; }
        public double TotalHours { get; set; }
        public int TotalKm { get; set; }
        public double AverageHoursPerShift { get; set; }
        public double AverageKmPerShift { get; set; }
        public double AverageKmPerHour { get; set; }
        public int FlaggedShifts { get; set; }
    }

    public abstract class Report
    {
        /// <summary>Driver, Vehicle, Drivers or Vehicles.</summary>
        public string Kind { get; set; }
        public string From { get; set; }
        public string To { get; set; }
        public string TimeZone { get; set; }
    }

    /// <summary>One driver or one vehicle.</summary>
    public class EntityReport : Report
    {
        public int Id { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public ReportTotals Totals { get; set; }
        public List<ReportShiftLine> Shifts { get; set; }
    }

    public class SummaryRow
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Detail { get; set; }
        public ReportTotals Totals { get; set; }
    }

    /// <summary>One row per driver or per vehicle.</summary>
    public class SummaryReport : Report
    {
        public List<SummaryRow> Rows { get; set; }
    }

    public static class Dates
    {
        public static string Text(DateTime? day) => day?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    }
}
