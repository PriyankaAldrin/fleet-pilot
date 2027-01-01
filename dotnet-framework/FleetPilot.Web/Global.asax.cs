using System.Web.Mvc;
using System.Web.Routing;
using FleetPilot.Web.Platform;

namespace FleetPilot.Web
{
    public class MvcApplication : System.Web.HttpApplication
    {
        protected void Application_Start()
        {
            System.Data.Entity.DbConfiguration.SetConfiguration(new SqlServerConfiguration());
            MvcHandler.DisableMvcResponseHeader = true;
            GlobalFilters.Filters.Add(new HandleErrorAttribute());
            RouteConfig.Register(RouteTable.Routes);
        }
    }
}
