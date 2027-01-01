using System.Security.Claims;
using FleetPilot.Api.Common;
using FleetPilot.Api.Platform;
using FleetPilot.Api.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace FleetPilot.Api.Pages.Panel;

[EnableRateLimiting("login")]
public class LoginModel(PlatformDbContext db, IPasswordHasher hasher) : PageModel
{
    public string? Error { get; private set; }
    public string? Email { get; private set; }

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync(string? email, string? password, string? returnUrl, CancellationToken ct)
    {
        Email = email;
        var normalized = (email ?? "").Trim().ToLowerInvariant();
        var user = await db.PanelUsers.FirstOrDefaultAsync(u => u.Email == normalized, ct);
        if (user is null || !hasher.Verify(password ?? "", user.PasswordHash))
        {
            Error = "Email or password is incorrect.";
            return Page();
        }
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()), new Claim(ClaimTypes.Name, user.Name)], Policies.Panel);
        await HttpContext.SignInAsync(Policies.Panel, new ClaimsPrincipal(identity));
        return LocalRedirect(Url.IsLocalUrl(returnUrl) ? returnUrl! : "/panel");
    }

    public async Task<IActionResult> OnPostSignOutAsync()
    {
        await HttpContext.SignOutAsync(Policies.Panel);
        return LocalRedirect("/panel/login");
    }
}
