using System;
using System.Web.Http;
using FleetPilot.Web.Api;
using FleetPilot.Web.Data;
using FleetPilot.Web.Services;

namespace FleetPilot.Web.Controllers.Api
{
    /// <summary>Called by the dispatch system with the client's X-Api-Key.</summary>
    [RoutePrefix("api/v1/dispatch/bookings"), DispatchKey]
    public class DispatchController : ClientController
    {
        [HttpPost, Route("")]
        public BookingDto Push(PushBookingRequest r)
        {
            var checks = new Checks().Required("reference", r.Reference, 50).Required("pickupLocation", r.PickupLocation, 500)
                .Max("dropoffLocation", r.DropoffLocation, 500).Max("passengerName", r.PassengerName, 150)
                .Max("passengerPhone", r.PassengerPhone, 30).Range("passengers", r.Passengers, 1, 100).Max("notes", r.Notes, 1000);
            if (string.IsNullOrWhiteSpace(r.DriverCode) && string.IsNullOrWhiteSpace(r.DriverEmail)) checks.Fail("driverCode", "Send driverCode or driverEmail.");
            if (r.PickupTime == default(DateTime)) checks.Fail("pickupTime", "Pickup time is required.");
            checks.Done();
            return new BookingService(Context).Push(r);
        }

        [HttpPost, Route("cancel")]
        public BookingDto Cancel(CancelBookingRequest request)
        {
            new Checks().Required("reference", request.Reference).Done();
            return new BookingService(Context).Cancel(request.Reference);
        }

        [HttpGet, Route("")]
        public Paged<BookingDto> Changes([FromUri] DispatchChangesQuery query) => new BookingService(Context).Changes(query);
    }

    [RoutePrefix("api/v1/bookings"), SignedIn]
    public class BookingsController : ClientController
    {
        [HttpGet, Route("")]
        public Paged<BookingDto> List([FromUri] BookingListQuery query)
        {
            new Checks().OneOf("status", query.Status, BookingStatus.All).Done();
            return new BookingService(Context).List(query);
        }

        [HttpPost, Route("{id:int}/accept"), SignedIn(Role = Roles.Driver)]
        public BookingDto Accept(int id) => new BookingService(Context).Accept(id);

        [HttpPost, Route("{id:int}/finish"), SignedIn(Role = Roles.Driver)]
        public BookingDto Finish(int id) => new BookingService(Context).Finish(id);
    }
}
