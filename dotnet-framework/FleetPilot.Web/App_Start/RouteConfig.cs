using System.Web.Mvc;
using System.Web.Routing;

namespace FleetPilot.Web
{
    public static class RouteConfig
    {
        public static void Register(RouteCollection routes)
        {
            routes.IgnoreRoute("{resource}.axd/{*pathInfo}");
            routes.MapRoute("Home", "", new { controller = "Home", action = "Index" });
            routes.MapRoute("Help", "help", new { controller = "Home", action = "Help" });
            routes.MapRoute("Client", "panel/clients/{id}/{action}", new { controller = "Panel", action = "Client" }, new { id = @"\d+" });
            routes.MapRoute("Panel", "panel/{action}", new { controller = "Panel", action = "Index" });
        }
    }
}
