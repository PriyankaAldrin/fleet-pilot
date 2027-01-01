using System.Web.Mvc;

namespace FleetPilot.Web.Controllers
{
    public class HomeController : Controller
    {
        public ActionResult Index() => View();

        public ActionResult Help() => View();
    }
}
