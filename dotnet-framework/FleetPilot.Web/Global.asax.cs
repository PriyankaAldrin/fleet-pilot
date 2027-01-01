using System;
using System.Web.Http;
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
            GlobalConfiguration.Configure(WebApiConfig.Register); // before the pages' routes
            RouteConfig.Register(RouteTable.Routes);
        }

        protected void Application_BeginRequest(object sender, EventArgs e)
        {
            if (!Request.Path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase)) return;
            // The API answers with its own JSON errors, not the panel's sign in page or IIS error pages.
            Response.SuppressFormsAuthenticationRedirect = true;
            Response.TrySkipIisCustomErrors = true;
        }
    }
}
