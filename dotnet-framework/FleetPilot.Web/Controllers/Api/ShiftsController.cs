using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Web;
using System.Web.Http;
using FleetPilot.Web.Api;
using FleetPilot.Web.Data;
using FleetPilot.Web.Services;

namespace FleetPilot.Web.Controllers.Api
{
    [RoutePrefix("api/v1/shifts"), SignedIn]
    public class ShiftsController : ClientController
    {
        [HttpGet, Route("")]
        public Paged<ShiftDto> List([FromUri] ShiftListQuery query)
        {
            new Checks().OneOf("status", query.Status, ShiftStatus.All).Done();
            return new ShiftService(Context).List(query);
        }

        /// <summary>204 when the driver has no active shift.</summary>
        [HttpGet, Route("active"), SignedIn(Role = Roles.Driver)]
        public IHttpActionResult Active()
        {
            var shift = new ShiftService(Context).Active();
            return shift == null ? (IHttpActionResult)StatusCode(HttpStatusCode.NoContent) : Ok(shift);
        }

        [HttpGet, Route("{id:int}")]
        public ShiftDto Get(int id) => new ShiftService(Context).Get(id);

        /// <summary>Odometer and in time.</summary>
        [HttpPost, Route("start"), SignedIn(Role = Roles.Driver)]
        public ShiftDto Start() => new ShiftService(Context).Start(ShiftForm.Read(HttpContext.Current.Request, true));

        /// <summary>Odometer and out time.</summary>
        [HttpPost, Route("{id:int}/end")]
        public ShiftDto End(int id) => new ShiftService(Context).End(id, ShiftForm.Read(HttpContext.Current.Request, false));

        [HttpPut, Route("{id:int}/review"), SignedIn(Role = Roles.Admin)]
        public ShiftDto Review(int id, ReviewShiftRequest request)
        {
            new Checks().Range("startKm", request.StartKm, 0, Checks.MaxOdometer).Range("endKm", request.EndKm, 0, Checks.MaxOdometer)
                .Max("reviewNotes", request.ReviewNotes, 1000).Done();
            return new ShiftService(Context).Review(id, request);
        }

        /// <summary>Odometer photo: start or end.</summary>
        [HttpGet, Route("{id:int}/photos/{which}")]
        public HttpResponseMessage Photo(int id, string which)
        {
            var photo = new ShiftService(Context).Photo(id, which, out var contentType);
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(photo) };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            response.Headers.CacheControl = new CacheControlHeaderValue { Private = true, MaxAge = TimeSpan.FromDays(1) };
            return response;
        }
    }
}
