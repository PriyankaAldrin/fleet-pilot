using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Formatting;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using System.Web.Http;
using System.Web.Http.Controllers;
using System.Web.Http.Filters;
using FleetPilot.Web.Data;
using FleetPilot.Web.Platform;

namespace FleetPilot.Web.Api
{
    /// <summary>The signed-in driver or admin.</summary>
    public class Caller
    {
        public int Id { get; set; }
        public string Email { get; set; }
        public string Role { get; set; }
        public bool IsAdmin => Role == Roles.Admin;
    }

    /// <summary>The client and person one request belongs to. The client decides which database is used.</summary>
    public sealed class ClientContext : IDisposable
    {
        public ClientContext(Client client, Caller caller)
        {
            Client = client;
            Caller = caller;
            Time = new ClientTime(client.TimeZone);
            Tables = TableMap.Of(client);
            var connection = ClientAdmin.ConnectionOf(client);
            ClientAdmin.EnsureCurrentTables(connection);
            Db = new ClientDb(connection, caller);
        }

        public Client Client { get; }
        /// <summary>Null for the dispatch system and during sign in.</summary>
        public Caller Caller { get; }
        public ClientTime Time { get; }
        /// <summary>The client's own tables, or null when it only uses Fleet Pilot's.</summary>
        public TableMap Tables { get; }
        public ClientDb Db { get; }

        public void Dispose() => Db.Dispose();

        // ---------- finding the client: it must be turned on and have its tables ----------

        public static Client ById(int id)
        {
            using (var db = new MasterDb()) return Usable(db).FirstOrDefault(c => c.Id == id);
        }

        public static Client ByCode(string code)
        {
            code = (code ?? "").Trim().ToLowerInvariant();
            using (var db = new MasterDb()) return Usable(db).FirstOrDefault(c => c.Code == code);
        }

        public static Client ByDispatchKey(string key)
        {
            var hash = Tokens.Hash(key);
            using (var db = new MasterDb()) return Usable(db).FirstOrDefault(c => c.ApiKeyHash == hash);
        }

        private static IQueryable<Client> Usable(MasterDb db) =>
            db.Clients.AsNoTracking().Where(c => c.IsActive && c.TablesReadyAt != null);
    }

    /// <summary>Converts between the client's calendar days and UTC.</summary>
    public class ClientTime
    {
        private readonly TimeZoneInfo _zone;

        public ClientTime(string id)
        {
            Id = id;
            _zone = TimeZones.Find(id);
        }

        public string Id { get; }

        public DateTime Today => ToLocal(DateTime.UtcNow).Date;

        public DateTime StartOfDayUtc(DateTime day) =>
            TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(day.Date, DateTimeKind.Unspecified), _zone);

        /// <summary>A time without an offset is taken as the client's local time.</summary>
        public DateTime ToUtc(DateTime value) =>
            value.Kind == DateTimeKind.Unspecified ? TimeZoneInfo.ConvertTimeToUtc(value, _zone) : value.ToUniversalTime();

        public DateTime ToLocal(DateTime utc) =>
            DateTime.SpecifyKind(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _zone), DateTimeKind.Unspecified);
    }

    /// <summary>Base of the controllers that work in one client's database.</summary>
    public abstract class ClientController : ApiController
    {
        private const string Key = "FleetPilot.ClientContext";

        /// <summary>Set by [SignedIn] or [DispatchKey].</summary>
        protected ClientContext Context => Of(Request);

        internal static ClientContext Of(HttpRequestMessage request) =>
            request.Properties.TryGetValue(Key, out var context) ? (ClientContext)context : null;

        internal static void Use(HttpRequestMessage request, ClientContext context)
        {
            request.Properties[Key] = context;
            request.RegisterForDispose(context);
        }
    }

    /// <summary>Needs the token from sign in. The panel's own sign in does not count here.</summary>
    public class SignedInAttribute : AuthorizationFilterAttribute
    {
        /// <summary>Roles.Admin or Roles.Driver; empty for both.</summary>
        public string Role { get; set; }

        public override void OnAuthorization(HttpActionContext action)
        {
            var context = ClientController.Of(action.Request); // set when the class has this attribute as well
            if (context == null)
            {
                var clientId = 0;
                var header = action.Request.Headers.Authorization;
                var caller = header != null && header.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase)
                    ? AccessTokens.Read(header.Parameter, out clientId) : null;
                // Looked up on every request, so a client that is turned off is signed out at once.
                var client = caller == null ? null : ClientContext.ById(clientId);
                if (client == null) throw AppError.Unauthorized("Please sign in again.");
                context = new ClientContext(client, caller);
                ClientController.Use(action.Request, context);
            }
            if (!string.IsNullOrEmpty(Role) && context.Caller.Role != Role) throw AppError.Forbidden("Your account may not do this.");
        }
    }

    /// <summary>For the dispatch system. The X-Api-Key header also says which client it is.</summary>
    public class DispatchKeyAttribute : AuthorizationFilterAttribute
    {
        public override void OnAuthorization(HttpActionContext action)
        {
            var key = action.Request.Headers.TryGetValues("X-Api-Key", out var values) ? values.First() : "";
            var client = key.Length == 0 ? null : ClientContext.ByDispatchKey(key);
            if (client == null) throw AppError.Unauthorized("The X-Api-Key header is missing or not valid.");
            ClientController.Use(action.Request, new ClientContext(client, null));
        }
    }

    /// <summary>Limits sign in attempts per address.</summary>
    public class LimitSignInsAttribute : ActionFilterAttribute
    {
        public override void OnActionExecuting(HttpActionContext action)
        {
            if (!LoginLimiter.Allow(HttpContext.Current.Request.UserHostAddress))
                throw new AppError(429, "Too many attempts. Wait a minute and try again.");
        }
    }

    /// <summary>Refuses a body or query that could not be read.</summary>
    public class ReadableRequestAttribute : ActionFilterAttribute
    {
        public override void OnActionExecuting(HttpActionContext action)
        {
            if (!action.ModelState.IsValid)
            {
                throw new FieldErrors(action.ModelState.Where(m => m.Value.Errors.Count > 0).ToDictionary(
                    m => Camel(m.Key.Substring(m.Key.IndexOf('.') + 1)), m => new[] { "This value could not be read." }));
            }
            foreach (var p in action.ActionDescriptor.GetParameters().Where(p => action.ActionArguments[p.ParameterName] == null))
            {
                if (typeof(PageQuery).IsAssignableFrom(p.ParameterType) || p.ParameterType == typeof(ReportQuery))
                    action.ActionArguments[p.ParameterName] = Activator.CreateInstance(p.ParameterType); // no query string
                else if (p.ParameterType.IsClass && p.ParameterType != typeof(string))
                    throw new AppError(400, "Send the request body as JSON.");
            }
        }

        private static string Camel(string s) => s.Length == 0 ? "body" : char.ToLowerInvariant(s[0]) + s.Substring(1);
    }

    /// <summary>Turns errors into the JSON the app and the dispatch system expect (RFC 7807).</summary>
    public class ErrorsAsJsonAttribute : ExceptionFilterAttribute
    {
        public override void OnException(HttpActionExecutedContext context)
        {
            var error = context.Exception as AppError;
            if (error == null) ErrorLog.Write(context.Exception, context.Request.RequestUri.AbsolutePath);
            context.Response = Problems.Response(context.Request, error ?? new AppError(500, "Something went wrong. Please try again."));
        }
    }

    public static class Problems
    {
        private static readonly Dictionary<int, string> Titles = new Dictionary<int, string>
        {
            [400] = "Validation failed", [401] = "Unauthorized", [403] = "Forbidden", [404] = "Not found", [409] = "Conflict",
            [422] = "Request cannot be completed", [429] = "Too many requests", [503] = "Not ready",
        };

        public static HttpResponseMessage Response(HttpRequestMessage request, AppError error)
        {
            var body = new Dictionary<string, object>
            {
                ["title"] = Titles.TryGetValue(error.Status, out var title) ? title : "Server error",
                ["status"] = error.Status,
                ["detail"] = error.Message,
                ["instance"] = request.RequestUri.AbsolutePath,
            };
            if (error is FieldErrors fields) body["errors"] = fields.Errors;
            return new HttpResponseMessage((HttpStatusCode)error.Status)
            {
                RequestMessage = request,
                Content = new ObjectContent<Dictionary<string, object>>(body, new JsonMediaTypeFormatter(), new MediaTypeHeaderValue("application/problem+json")),
            };
        }
    }

    /// <summary>Answers 503 while Web.config or the panel's database is not ready.</summary>
    public class ReadyHandler : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var http = new HttpRequestWrapper(HttpContext.Current.Request);
            var problem = MasterSetup.Problem(http);
            if (problem == null) return base.SendAsync(request, cancellationToken);
            // The reason can name the server, so only someone on this computer sees it.
            return Task.FromResult(Problems.Response(request, new AppError(503,
                http.IsLocal ? problem : "The server is not set up yet. Open its website on the server itself to see why.")));
        }
    }

    /// <summary>Unexpected errors go to App_Data\Logs, one file a day.</summary>
    public static class ErrorLog
    {
        private static readonly object Gate = new object();

        public static void Write(Exception ex, string where)
        {
            Trace.TraceError(where + ": " + ex);
            try
            {
                var folder = Path.Combine(HttpRuntime.AppDomainAppPath, "App_Data", "Logs");
                lock (Gate)
                {
                    Directory.CreateDirectory(folder);
                    File.AppendAllText(Path.Combine(folder, DateTime.UtcNow.ToString("yyyyMMdd") + ".txt"),
                        DateTime.UtcNow.ToString("u") + " " + where + Environment.NewLine + ex + Environment.NewLine + Environment.NewLine);
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                // The site's user may not write here. The error is still in the trace.
            }
        }
    }
}
