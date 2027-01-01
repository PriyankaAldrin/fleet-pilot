using System;
using System.Linq;
using System.Web.Mvc;
using System.Web.Security;
using FleetPilot.Web.Platform;

namespace FleetPilot.Web.Controllers
{
    /// <summary>Shows why the site cannot be used yet (settings or SQL Server) instead of an error page.</summary>
    public class NeedsMasterDatabaseAttribute : FilterAttribute, IAuthorizationFilter
    {
        public void OnAuthorization(AuthorizationContext context)
        {
            var problem = MasterSetup.Problem(context.HttpContext.Request);
            if (problem == null) return;
            context.HttpContext.Response.StatusCode = 503;
            context.HttpContext.Response.TrySkipIisCustomErrors = true;
            // The reason can name the server, so only someone on this computer sees it.
            context.Result = new ViewResult
            {
                ViewName = "NotReady",
                ViewData = new ViewDataDictionary(context.HttpContext.Request.IsLocal ? problem : null),
            };
        }
    }

    public class ClientPage
    {
        /// <summary>The names shown in step 4. TablesUsed says whether they are in use.</summary>
        public TableMap Tables { get; set; }
        public bool TablesUsed { get; set; }
        public Client Client { get; set; }
        public ClientForm Form { get; set; }
        public string NewKey { get; set; }
        public string AdminName { get; set; }
        public string AdminEmail { get; set; }
    }

    [NeedsMasterDatabase(Order = 1)]
    [Authorize(Order = 2)]
    public class PanelController : Controller
    {
        private ClientAdmin _clients;
        private ClientAdmin Clients => _clients ?? (_clients = new ClientAdmin());

        protected override void Dispose(bool disposing)
        {
            if (disposing) _clients?.Dispose();
            base.Dispose(disposing);
        }

        public ActionResult Index() => View(Clients.List());

        // ---------- sign in ----------

        [AllowAnonymous]
        public ActionResult Login() => View();

        [AllowAnonymous, HttpPost, ValidateAntiForgeryToken]
        public ActionResult Login(string email, string password, string returnUrl)
        {
            ViewBag.Email = email;
            if (!LoginLimiter.Allow(Request.UserHostAddress))
            {
                ViewBag.Error = "Too many attempts. Wait a minute and try again.";
                return View();
            }
            var normalized = (email ?? "").Trim().ToLowerInvariant();
            using (var db = new MasterDb())
            {
                var user = db.PanelUsers.FirstOrDefault(u => u.Email == normalized);
                if (user == null || !Passwords.Verify(password, user.PasswordHash))
                {
                    ViewBag.Error = "Email or password is incorrect.";
                    return View();
                }
                FormsAuthentication.SetAuthCookie(user.Email, false);
            }
            return Redirect(Url.IsLocalUrl(returnUrl) ? returnUrl : "/panel");
        }

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult SignOut()
        {
            FormsAuthentication.SignOut();
            return Redirect("/");
        }

        public ActionResult Password() => View();

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult Password(string current, string next)
        {
            using (var db = new MasterDb())
            {
                var user = db.PanelUsers.First(u => u.Email == User.Identity.Name);
                try
                {
                    if (!Passwords.Verify(current, user.PasswordHash)) throw AppError.Rule("Current password is incorrect.");
                    Passwords.EnsureStrong(next);
                    user.PasswordHash = Passwords.Hash(next);
                    db.SaveChanges();
                    ViewBag.Ok = "Password changed.";
                }
                catch (AppError ex)
                {
                    ViewBag.Error = ex.Message;
                }
            }
            return View();
        }

        // ---------- clients (id 0 adds one) ----------

        public ActionResult Client(int id, string done)
        {
            switch (done)
            {
                case "saved": ViewBag.Ok = "Saved. Test the connection next."; break;
                case "test": ViewBag.Ok = "Connected to the database."; break;
                case "setup": ViewBag.Ok = "The tables are ready. This client can sign in to the app."; break;
                case "active": ViewBag.Ok = "Changed."; break;
            }
            return Show(id, new ClientPage());
        }

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult Save(int id, ClientForm form)
        {
            try
            {
                var saved = Clients.Save(id == 0 ? (int?)null : id, form);
                return Redirect("/panel/clients/" + saved.Id + "?done=saved");
            }
            catch (AppError ex)
            {
                ViewBag.Error = ex.Message;
                return Show(id, new ClientPage { Form = form });
            }
        }

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult Test(int id) => Run(id, "test", new ClientPage(), () => Clients.Test(id));

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult SetUp(int id, string adminName, string adminEmail, string adminPassword) =>
            Run(id, "setup", new ClientPage { AdminName = adminName, AdminEmail = adminEmail },
                () => Clients.SetUp(id, adminName, adminEmail, adminPassword));

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult Active(int id, bool active) => Run(id, "active", new ClientPage(), () => Clients.SetActive(id, active));

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult Tables(int id, bool use, TableMap map)
        {
            var page = new ClientPage { Tables = map, TablesUsed = use };
            try { ViewBag.Ok = Clients.SaveTables(id, use ? map : null); }
            catch (AppError ex) { ViewBag.Error = ex.Message; }
            return Show(id, page);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult Key(int id)
        {
            Response.Cache.SetNoStore();
            try
            {
                return Show(id, new ClientPage { NewKey = Clients.NewKey(id) });
            }
            catch (AppError ex) when (ex.Status == 404)
            {
                return HttpNotFound();
            }
        }

        private ActionResult Run(int id, string done, ClientPage page, Action action)
        {
            try
            {
                action();
                return Redirect("/panel/clients/" + id + "?done=" + done);
            }
            catch (AppError ex)
            {
                ViewBag.Error = ex.Message;
                return Show(id, page);
            }
        }

        private ActionResult Show(int id, ClientPage page)
        {
            // The form shows the values chosen here, not what was posted to another button's form.
            ModelState.Clear();
            try
            {
                page.Client = id == 0 ? null : Clients.Get(id);
            }
            catch (AppError)
            {
                return HttpNotFound();
            }
            if (page.Form == null)
                page.Form = page.Client == null ? new ClientForm { Encrypt = true } : Clients.ToForm(page.Client);
            if (page.Tables == null)
            {
                page.Tables = TableMap.Of(page.Client);
                page.TablesUsed = page.Tables != null;
                if (page.Tables == null) page.Tables = new TableMap();
            }
            return View("Client", page);
        }
    }
}
