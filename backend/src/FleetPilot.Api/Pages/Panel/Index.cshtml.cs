using FleetPilot.Api.Platform;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FleetPilot.Api.Pages.Panel;

public class IndexModel(ClientAdminService clients) : PageModel
{
    public List<Client> Clients { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct) => Clients = await clients.ListAsync(ct);
}
