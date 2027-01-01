using System;

namespace FleetPilot.Web.Data
{
    // The tables in App_Data/Sql/2-Client.sql, schema "fleetpilot". Roles and statuses are stored as text.

    public static class Roles
    {
        public const string Admin = "Admin";
        public const string Driver = "Driver";
    }

    public static class ShiftStatus
    {
        public const string Active = "Active";
        public const string Completed = "Completed";
        public static readonly string[] All = { Active, Completed };
    }

    public static class BookingStatus
    {
        /// <summary>Sent by dispatch, waiting for the driver to accept.</summary>
        public const string Assigned = "Assigned";
        public const string Accepted = "Accepted";
        public const string Completed = "Completed";
        public const string Cancelled = "Cancelled";
        public static readonly string[] All = { Assigned, Accepted, Completed, Cancelled };
    }

    /// <summary>Admins' changes to these are kept in AuditLogs.</summary>
    public interface IAuditable { }

    public class User : IAuditable
    {
        public int Id { get; set; }
        public string Name { get; set; }
        public string Email { get; set; }
        public string Phone { get; set; }
        public string PasswordHash { get; set; }
        public string Role { get; set; }
        public bool IsActive { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public bool IsDeleted { get; set; }
        public DateTime? DeletedAt { get; set; }
        public Driver Driver { get; set; }
    }

    public class Driver : IAuditable
    {
        /// <summary>Also the user's id.</summary>
        public int UserId { get; set; }
        public string LicenseNo { get; set; }
        public DateTime? LicenseExpiry { get; set; }
        /// <summary>The driver's id or code in the dispatch system, used to match bookings.</summary>
        public string DispatchCode { get; set; }
        /// <summary>Its id in the client's own table, when it comes from there.</summary>
        public long? ExternalId { get; set; }
        public User User { get; set; }
    }

    public class Vehicle : IAuditable
    {
        public int Id { get; set; }
        public string PlateNo { get; set; }
        public string Make { get; set; }
        public string Model { get; set; }
        public int Year { get; set; }
        public string Color { get; set; }
        public int CurrentOdometer { get; set; }
        /// <summary>Its id in the client's own table, when it comes from there.</summary>
        public long? ExternalId { get; set; }
        public bool IsActive { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public bool IsDeleted { get; set; }
        public DateTime? DeletedAt { get; set; }
    }

    public class Shift : IAuditable
    {
        public int Id { get; set; }
        /// <summary>Made by the app, so a shift sent twice after being offline is saved once.</summary>
        public Guid ClientId { get; set; }
        public int DriverId { get; set; }
        public int VehicleId { get; set; }
        /// <summary>In time.</summary>
        public DateTime StartTime { get; set; }
        /// <summary>Out time.</summary>
        public DateTime? EndTime { get; set; }
        public int StartKm { get; set; }
        public int? EndKm { get; set; }
        public string StartPhotoUrl { get; set; }
        public string EndPhotoUrl { get; set; }
        /// <summary>Read from the photo on the phone.</summary>
        public int? StartKmOcr { get; set; }
        public int? EndKmOcr { get; set; }
        /// <summary>Only filled by the .NET 8 version, when its server side reading is turned on.</summary>
        public int? StartKmServerOcr { get; set; }
        public int? EndKmServerOcr { get; set; }
        public double? OcrConfidence { get; set; }
        public bool KmManuallyEdited { get; set; }
        public double? StartLatitude { get; set; }
        public double? StartLongitude { get; set; }
        public double? EndLatitude { get; set; }
        public double? EndLongitude { get; set; }
        public bool RecordedOffline { get; set; }
        public string Status { get; set; }
        public string Notes { get; set; }
        public bool IsFlagged { get; set; }
        /// <summary>Reasons separated by semicolons.</summary>
        public string FlagReasons { get; set; }
        public DateTime? ReviewedAt { get; set; }
        public int? ReviewedByUserId { get; set; }
        /// <summary>Its row in the client's own time table, when one was added.</summary>
        public long? ExternalId { get; set; }
        public string ReviewNotes { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public Driver Driver { get; set; }
        public Vehicle Vehicle { get; set; }
    }

    /// <summary>A ride sent by the dispatch system to one driver.</summary>
    public class Booking
    {
        public int Id { get; set; }
        /// <summary>The dispatch system's own booking number.</summary>
        public string Reference { get; set; }
        public int DriverId { get; set; }
        public DateTime PickupTime { get; set; }
        public string PickupLocation { get; set; }
        public string DropoffLocation { get; set; }
        public string PassengerName { get; set; }
        public string PassengerPhone { get; set; }
        public int? Passengers { get; set; }
        public string Notes { get; set; }
        public string Status { get; set; }
        public DateTime AssignedAt { get; set; }
        public DateTime? AcceptedAt { get; set; }
        public DateTime? CompletedAt { get; set; }
        public DateTime? CancelledAt { get; set; }
        /// <summary>The shift, and so the vehicle, the driver was on when the ride was finished.</summary>
        public int? ShiftId { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public Driver Driver { get; set; }
        public Shift Shift { get; set; }
    }

    public class RefreshToken
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public string TokenHash { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime ExpiresAt { get; set; }
        public DateTime? RevokedAt { get; set; }
        public int? ReplacedByTokenId { get; set; }
        public User User { get; set; }
    }

    public class AuditLog
    {
        public long Id { get; set; }
        public int? UserId { get; set; }
        public string UserEmail { get; set; }
        public string Action { get; set; }
        public string EntityType { get; set; }
        public string EntityId { get; set; }
        public string Changes { get; set; }
        public DateTime Timestamp { get; set; }
    }
}
