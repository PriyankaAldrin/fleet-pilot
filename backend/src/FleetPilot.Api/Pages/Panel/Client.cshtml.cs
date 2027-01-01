using FleetPilot.Api.Common;
using FleetPilot.Api.Platform;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FleetPilot.Api.Pages.Panel;

/// <summary>Adds (id 0) or manages one client.</summary>
public class ClientModel(ClientAdminService clients) : PageModel
{
    [BindProperty(SupportsGet = true)] public int Id { get; set; }
    public ClientForm Form { get; private set; } = new();
    public Client? Client { get; private set; }
    public string? Error { get; private set; }
    public string? NewKey { get; private set; }
    public string? AdminName { get; private set; }
    public string? AdminEmail { get; private set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        try
        {
            await LoadAsync(ct);
            return Page();
        }
        catch (NotFoundException)
        {
            return NotFound();
        }
    }

    public async Task<IActionResult> OnPostSaveAsync([Bind(Prefix = "Form")] ClientForm form, CancellationToken ct)
    {
        try
        {
            var saved = await clients.SaveAsync(Id == 0 ? null : Id, form, ct);
            TempData["Ok"] = "Saved. Test the connection next.";
            return LocalRedirect($"/panel/clients/{saved.Id}");
        }
        catch (AppException ex)
        {
            await LoadAsync(ct);
            Form = form;
            Error = ex.Message;
            return Page();
        }
    }

    public Task<IActionResult> OnPostTestAsync(CancellationToken ct) =>
        RunAsync(() => clients.TestAsync(Id, ct), "Connected to the database.", ct);

    public Task<IActionResult> OnPostSetUpAsync(string? adminName, string? adminEmail, string? adminPassword, CancellationToken ct)
    {
        AdminName = adminName;
        AdminEmail = adminEmail;
        return RunAsync(() => clients.SetUpAsync(Id, new FirstAdmin(adminName ?? "", adminEmail ?? "", adminPassword ?? ""), ct),
            "The tables are ready. This client can sign in to the app.", ct);
    }

    public Task<IActionResult> OnPostActiveAsync(bool active, CancellationToken ct) =>
        RunAsync(() => clients.SetActiveAsync(Id, active, ct), active ? "Client turned on." : "Client turned off.", ct);

    public async Task<IActionResult> OnPostKeyAsync(CancellationToken ct)
    {
        NewKey = await clients.NewApiKeyAsync(Id, ct);
        await LoadAsync(ct);
        Response.Headers.CacheControl = "no-store";
        return Page();
    }

    private async Task<IActionResult> RunAsync(Func<Task> action, string ok, CancellationToken ct)
    {
        try
        {
            await action();
            TempData["Ok"] = ok;
            return LocalRedirect($"/panel/clients/{Id}");
        }
        catch (AppException ex)
        {
            Error = ex.Message;
            await LoadAsync(ct);
            return Page();
        }
    }

    private async Task LoadAsync(CancellationToken ct)
    {
        if (Id == 0) return;
        Client = await clients.GetAsync(Id, ct);
        Form = clients.ToForm(Client);
    }
}
