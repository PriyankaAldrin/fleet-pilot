using FleetPilot.Api.Common;
using FleetPilot.Api.Domain;

namespace FleetPilot.Api.Dtos;

/// <summary>Sent by the dispatch system. Sending the same reference again updates the booking.</summary>
public record PushBookingRequest(
    string Reference,
    string? DriverCode,
    string? DriverEmail,
    /// <summary>With an offset or "Z", or without one for the client's local time.</summary>
    DateTime PickupTime,
    string PickupLocation,
    string? DropoffLocation,
    string? PassengerName,
    string? PassengerPhone,
    int? Passengers,
    string? Notes);

public record CancelBookingRequest(string Reference);

public record BookingDto(
    int Id,
    string Reference,
    int DriverId,
    string DriverName,
    DateTime PickupTime,
    string PickupLocation,
    string? DropoffLocation,
    string? PassengerName,
    string? PassengerPhone,
    int? Passengers,
    string? Notes,
    BookingStatus Status,
    DateTime AssignedAt,
    DateTime? AcceptedAt,
    DateTime? CompletedAt,
    DateTime? CancelledAt,
    int? ShiftId,
    string? VehiclePlateNo,
    DateTime UpdatedAt);

public record BookingListQuery : PageQuery
{
    public int? DriverId { get; init; }
    public BookingStatus? Status { get; init; }
    /// <summary>True for bookings that still need the driver: assigned or accepted.</summary>
    public bool? Open { get; init; }
}

public record DispatchChangesQuery : PageQuery
{
    public string? Reference { get; init; }
    public DateTime? ChangedSince { get; init; }
}
