using System.Net;
using System.Web.Http;
using FleetPilot.Web.Api;
using FleetPilot.Web.Platform;
using FleetPilot.Web.Services;

namespace FleetPilot.Web.Controllers.Api
{
    [RoutePrefix("api/v1/auth")]
    public class AuthController : ClientController
    {
        [HttpPost, Route("login"), LimitSignIns]
        public AuthResponse Login(LoginRequest request)
        {
            new Checks().Required("clientCode", request.ClientCode, 40).Required("email", request.Email, 256).Required("password", request.Password).Done();
            var client = ClientContext.ByCode(request.ClientCode);
            if (client == null) throw AppError.Unauthorized(AuthService.WrongLogin);
            Use(Request, new ClientContext(client, null));
            return new AuthService(Context).Login(request);
        }

        [HttpPost, Route("refresh"), LimitSignIns]
        public AuthResponse Refresh(RefreshRequest request)
        {
            if (!UseClientOf(request)) throw AppError.Unauthorized(AuthService.Expired);
            return new AuthService(Context).Refresh(request.RefreshToken);
        }

        [HttpPost, Route("logout")]
        public IHttpActionResult Logout(RefreshRequest request)
        {
            if (UseClientOf(request)) new AuthService(Context).Logout(request.RefreshToken);
            return StatusCode(HttpStatusCode.NoContent);
        }

        [HttpGet, Route("me"), SignedIn]
        public UserDto Me() => new AuthService(Context).Me();

        [HttpPost, Route("change-password"), SignedIn]
        public IHttpActionResult ChangePassword(ChangePasswordRequest request)
        {
            var checks = new Checks().Required("currentPassword", request.CurrentPassword).Password("newPassword", request.NewPassword);
            if (request.NewPassword == request.CurrentPassword) checks.Fail("newPassword", "New password must be different.");
            checks.Done();
            new AuthService(Context).ChangePassword(request);
            return StatusCode(HttpStatusCode.NoContent);
        }

        private bool UseClientOf(RefreshRequest request)
        {
            new Checks().Required("refreshToken", request.RefreshToken).Done();
            var id = AuthService.ClientIdOf(request.RefreshToken);
            var client = id == null ? null : ClientContext.ById(id.Value);
            if (client == null) return false;
            Use(Request, new ClientContext(client, null));
            return true;
        }
    }
}
