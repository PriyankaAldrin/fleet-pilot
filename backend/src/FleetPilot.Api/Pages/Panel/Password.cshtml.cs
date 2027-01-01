using System.Security.Claims;
using FleetPilot.Api.Common;
using FleetPilot.Api.Platform;
using FleetPilot.Api.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FleetPilot.Api.Pages.Panel;

public class PasswordModel(PlatformDbContext db, IPasswordHasher hasher) : PageModel
{
    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync(string? current, string? next, CancellationToken ct)
    {
        var id = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await db.PanelUsers.FirstAsync(u => u.Id == id, ct);
        try
        {
            if (!hasher.Verify(current ?? "", user.PasswordHash)) throw new BusinessRuleException("Current password is incorrect.");
            PasswordRules.Ensure(next);
            user.PasswordHash = hasher.Hash(next!);
            await db.SaveChangesAsync(ct);
            TempData["Ok"] = "Password changed.";
        }
        catch (AppException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToPage();
    }
}
