using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using System.Web.Http;
using FleetPilot.Web.Api;
using FleetPilot.Web.Data;
using FleetPilot.Web.Platform;
using FleetPilot.Web.Services;

namespace FleetPilot.Web.Controllers.Api
{
    [RoutePrefix("api/v1/admins"), SignedIn(Role = Roles.Admin)]
    public class AdminsController : ClientController
    {
        [HttpGet, Route("")]
        public Paged<AdminDto> List([FromUri] UserListQuery query) => new PeopleService(Context).ListAdmins(query);

        [HttpGet, Route("{id:int}")]
        public AdminDto Get(int id) => new PeopleService(Context).GetAdmin(id);

        [HttpPost, Route("")]
        public IHttpActionResult Add(AdminRequest request)
        {
            Check(request, true).Done();
            var added = new PeopleService(Context).AddAdmin(request);
            return Created("/api/v1/admins/" + added.Id, added);
        }

        [HttpPut, Route("{id:int}")]
        public AdminDto Change(int id, AdminRequest request)
        {
            Check(request, false).Done();
            return new PeopleService(Context).ChangeAdmin(id, request);
        }

        [HttpDelete, Route("{id:int}")]
        public IHttpActionResult Delete(int id)
        {
            new PeopleService(Context).DeleteAdmin(id);
            return StatusCode(HttpStatusCode.NoContent);
        }

        internal static Checks Check(AdminRequest r, bool adding)
        {
            var checks = new Checks().Required("name", r.Name, 150).Email("email", r.Email).Phone("phone", r.Phone);
            if (adding) checks.Password("password", r.Password);
            else if (!string.IsNullOrEmpty(r.NewPassword)) checks.Password("newPassword", r.NewPassword);
            return checks;
        }
    }

    [RoutePrefix("api/v1/drivers"), SignedIn(Role = Roles.Admin)]
    public class DriversController : ClientController
    {
        [HttpGet, Route("")]
        public Paged<DriverDto> List([FromUri] UserListQuery query) => new PeopleService(Context).ListDrivers(query);

        [HttpGet, Route("{id:int}")]
        public DriverDto Get(int id) => new PeopleService(Context).GetDriver(id);

        [HttpPost, Route("")]
        public IHttpActionResult Add(DriverRequest request)
        {
            Check(request, true);
            var added = new PeopleService(Context).AddDriver(request);
            return Created("/api/v1/drivers/" + added.Id, added);
        }

        [HttpPut, Route("{id:int}")]
        public DriverDto Change(int id, DriverRequest request)
        {
            var people = new PeopleService(Context);
            Check(request, false, people.FromDispatch(id));
            return people.ChangeDriver(id, request);
        }

        [HttpDelete, Route("{id:int}")]
        public IHttpActionResult Delete(int id)
        {
            new PeopleService(Context).DeleteDriver(id);
            return StatusCode(HttpStatusCode.NoContent);
        }

        /// <summary>A driver from the dispatch system has no email here, and may have no licence number.</summary>
        private static void Check(DriverRequest r, bool adding, bool fromDispatch = false)
        {
            var checks = fromDispatch ? new Checks().Max("licenseNo", r.LicenseNo, 50) : AdminsController.Check(r, adding).Required("licenseNo", r.LicenseNo, 50);
            if (fromDispatch && !string.IsNullOrEmpty(r.NewPassword)) checks.Password("newPassword", r.NewPassword);
            checks.Max("dispatchCode", r.DispatchCode, 50);
            if (!string.IsNullOrEmpty(r.LicenseExpiry) &&
                !DateTime.TryParseExact(r.LicenseExpiry, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                checks.Fail("licenseExpiry", "Send a date such as 2027-01-31.");
            checks.Done();
        }
    }

    [RoutePrefix("api/v1/vehicles"), SignedIn(Role = Roles.Admin)]
    public class VehiclesController : ClientController
    {
        [HttpGet, Route("")]
        public Paged<VehicleDto> List([FromUri] UserListQuery query) => new VehicleService(Context).List(query);

        [HttpGet, Route("{id:int}")]
        public VehicleDto Get(int id) => new VehicleService(Context).Get(id);

        [HttpPost, Route("")]
        public IHttpActionResult Add(VehicleRequest request)
        {
            Check(request);
            var added = new VehicleService(Context).Add(request);
            return Created("/api/v1/vehicles/" + added.Id, added);
        }

        [HttpPut, Route("{id:int}")]
        public VehicleDto Change(int id, VehicleRequest request)
        {
            var vehicles = new VehicleService(Context);
            Check(request, vehicles.FromDispatch(id));
            return vehicles.Change(id, request);
        }

        [HttpDelete, Route("{id:int}")]
        public IHttpActionResult Delete(int id)
        {
            new VehicleService(Context).Delete(id);
            return StatusCode(HttpStatusCode.NoContent);
        }

        private static void Check(VehicleRequest r, bool fromDispatch = false)
        {
            var checks = new Checks().Max("color", r.Color, 30).Range("currentOdometer", r.CurrentOdometer, 0, Checks.MaxOdometer);
            if (!fromDispatch)
                checks.Required("plateNo", r.PlateNo, 20).Required("make", r.Make, 50).Required("model", r.Model, 50)
                    .Range("year", r.Year, 1980, DateTime.UtcNow.Year + 1);
            checks.Done();
        }
    }

    /// <summary>Drivers also use this list, to choose their vehicle.</summary>
    [RoutePrefix("api/v1/vehicles/available"), SignedIn]
    public class AvailableVehiclesController : ClientController
    {
        [HttpGet, Route("")]
        public List<VehicleDto> Get() => new VehicleService(Context).Available();
    }

    [SignedIn(Role = Roles.Admin)]
    public class DashboardController : ClientController
    {
        [HttpGet, Route("api/v1/dashboard")]
        public DashboardDto Get() => new ReportService(Context).Dashboard();

        [HttpGet, Route("api/v1/audit-logs")]
        public Paged<AuditLog> Changes([FromUri] AuditLogQuery query) => new ReportService(Context).Changes(query);
    }

    /// <summary>Both dates are included. Add format=pdf or format=xlsx to download a file.</summary>
    [RoutePrefix("api/v1/reports"), SignedIn(Role = Roles.Admin)]
    public class ReportsController : ClientController
    {
        [HttpGet, Route("drivers")]
        public HttpResponseMessage Drivers([FromUri] ReportQuery query) => Answer(new ReportService(Context).Drivers(query), query.Format);

        [HttpGet, Route("drivers/{id:int}")]
        public HttpResponseMessage Driver(int id, [FromUri] ReportQuery query) => Answer(new ReportService(Context).Driver(id, query), query.Format);

        [HttpGet, Route("vehicles")]
        public HttpResponseMessage Vehicles([FromUri] ReportQuery query) => Answer(new ReportService(Context).Vehicles(query), query.Format);

        [HttpGet, Route("vehicles/{id:int}")]
        public HttpResponseMessage Vehicle(int id, [FromUri] ReportQuery query) => Answer(new ReportService(Context).Vehicle(id, query), query.Format);

        private HttpResponseMessage Answer(Report report, string format)
        {
            switch ((format ?? "").ToLowerInvariant())
            {
                case "":
                case "json":
                    return Request.CreateResponse(HttpStatusCode.OK, (object)report);
                case "pdf":
                    return File(ReportFiles.Pdf(report, Context.Client.Name), "application/pdf", ReportFiles.Name(report, "pdf"));
                case "xlsx":
                case "excel":
                    return File(ReportFiles.Excel(report), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", ReportFiles.Name(report, "xlsx"));
                default:
                    throw AppError.Rule("format must be json, pdf or xlsx.");
            }
        }

        private static HttpResponseMessage File(byte[] content, string type, string name)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue(type);
            response.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("attachment")
            {
                // The app reads the plain name; browsers prefer the second one, which may have any letters.
                FileName = "\"" + Regex.Replace(name, "[^ -~]", "_") + "\"",
                FileNameStar = name,
            };
            return response;
        }
    }
}
