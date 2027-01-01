using FleetPilot.Api.Common;
using FleetPilot.Api.Dtos;
using FleetPilot.Api.Platform;
using FleetPilot.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FleetPilot.Api.Controllers;

/// <summary>Called by the dispatch system with the client's X-Api-Key.</summary>
[ApiController]
[Route("api/v1/dispatch/bookings")]
[ServiceFilter(typeof(DispatchKeyFilter))]
public sealed class DispatchController(IBookingService bookings) : ControllerBase
{
    /// <summary>Sends a booking to a driver, or updates it when the reference was sent before.</summary>
    [HttpPost]
    public Task<BookingDto> Push(PushBookingRequest request, CancellationToken ct) => bookings.PushAsync(request, ct);

    [HttpPost("cancel")]
    public Task<BookingDto> Cancel(CancelBookingRequest request, CancellationToken ct) => bookings.CancelAsync(request.Reference, ct);

    /// <summary>Booking status, for one reference or for everything changed since a time. Oldest change first.</summary>
    [HttpGet]
    public Task<PagedResult<BookingDto>> Changes([FromQuery] DispatchChangesQuery query, CancellationToken ct) => bookings.ChangesAsync(query, ct);
}

[ApiController]
[Route("api/v1/bookings")]
[Authorize]
public sealed class BookingsController(IBookingService bookings) : ControllerBase
{
    /// <summary>Admins see every booking; drivers see only their own.</summary>
    [HttpGet]
    public Task<PagedResult<BookingDto>> List([FromQuery] BookingListQuery query, CancellationToken ct) => bookings.ListAsync(query, ct);

    [HttpPost("{id:int}/accept")]
    [Authorize(Policy = Policies.Driver)]
    public Task<BookingDto> Accept(int id, CancellationToken ct) => bookings.AcceptAsync(id, ct);

    [HttpPost("{id:int}/finish")]
    [Authorize(Policy = Policies.Driver)]
    public Task<BookingDto> Finish(int id, CancellationToken ct) => bookings.FinishAsync(id, ct);
}
