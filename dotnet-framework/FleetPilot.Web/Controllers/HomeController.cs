using System.Collections.Generic;
using System.Linq;
using System.Web.Http;
using System.Web.Http.Description;
using System.Web.Mvc;

namespace FleetPilot.Web.Controllers
{
    public class ApiGroup
    {
        public string Name { get; set; }
        /// <summary>Method (GET, POST...) and address.</summary>
        public List<KeyValuePair<string, string>> Addresses { get; set; }
    }

    public class HomeController : Controller
    {
        private static readonly Dictionary<string, string> Names = new Dictionary<string, string>
        {
            ["Dispatch"] = "Dispatch system",
            ["Auth"] = "Sign in",
            ["Bookings"] = "Rides",
            ["Shifts"] = "Shifts and odometer",
            ["AvailableVehicles"] = "Vehicles a driver can choose",
            ["Dashboard"] = "Dashboard and change history",
        };

        public ActionResult Index() => View();

        /// <summary>Lists the API's addresses from the code, so the page is never out of date.</summary>
        public ActionResult Help() => View(GlobalConfiguration.Configuration.Services.GetApiExplorer().ApiDescriptions
            .GroupBy(d => d.ActionDescriptor.ControllerDescriptor.ControllerName)
            .OrderByDescending(g => g.Key == "Dispatch").ThenBy(g => g.Key)
            .Select(g => new ApiGroup
            {
                Name = Names.TryGetValue(g.Key, out var name) ? name : g.Key,
                Addresses = g.OrderBy(d => d.Route.RouteTemplate)
                    .Select(d => new KeyValuePair<string, string>(d.HttpMethod.Method, "/" + d.Route.RouteTemplate.Replace(":int", ""))).ToList(),
            }).ToList());
    }
}
