using System.Security.Claims;
using FleetPilot.Api.Common;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace FleetPilot.Api.Platform;

public sealed record ClientInfo(int Id, string Code, string Name, string TimeZone, string ConnectionString);

/// <summary>The client this request belongs to. It decides which database is used.</summary>
public interface ICurrentClient
{
    ClientInfo Require();
    void Use(ClientInfo client);
}

public sealed class CurrentClient : ICurrentClient
{
    private ClientInfo? _client;

    public ClientInfo Require() => _client ?? throw new UnauthorizedException("Please sign in again.");

    public void Use(ClientInfo client)
    {
        // Switching half way through a request could mix two clients' data.
        if (_client is not null && _client.Id != client.Id)
            throw new InvalidOperationException("The client is already set for this request.");
        _client = client;
    }
}

/// <summary>Finds active clients in the master database.</summary>
public interface IClientDirectory
{
    Task<ClientInfo?> ByIdAsync(int id, CancellationToken ct = default);
    Task<ClientInfo?> ByCodeAsync(string code, CancellationToken ct = default);
    Task<ClientInfo?> ByApiKeyAsync(string key, CancellationToken ct = default);
    ClientInfo ToInfo(Client client);
}

public sealed class ClientDirectory(PlatformDbContext db, ISecretProtector secrets) : IClientDirectory
{
    private IQueryable<Client> Usable => db.Clients.AsNoTracking().Where(c => c.IsActive && c.TablesReadyAt != null);

    public async Task<ClientInfo?> ByIdAsync(int id, CancellationToken ct = default) =>
        Map(await Usable.FirstOrDefaultAsync(c => c.Id == id, ct));

    public async Task<ClientInfo?> ByCodeAsync(string code, CancellationToken ct = default)
    {
        var normalized = code.Trim().ToLowerInvariant();
        return Map(await Usable.FirstOrDefaultAsync(c => c.Code == normalized, ct));
    }

    public async Task<ClientInfo?> ByApiKeyAsync(string key, CancellationToken ct = default)
    {
        var hash = ApiKeys.Hash(key);
        return Map(await Usable.FirstOrDefaultAsync(c => c.ApiKeyHash == hash, ct));
    }

    public ClientInfo ToInfo(Client c) => new(c.Id, c.Code, c.Name, c.TimeZone, secrets.Unprotect(c.ConnectionStringEncrypted));

    private ClientInfo? Map(Client? c) => c is null ? null : ToInfo(c);
}

/// <summary>Selects the client named in the signed-in user's token. Disabled clients are signed out at once.</summary>
public sealed class CurrentClientMiddleware(RequestDelegate next)
{
    public const string Claim = "client";

    public async Task InvokeAsync(HttpContext http, IClientDirectory directory, ICurrentClient current)
    {
        if (http.User.Identity?.IsAuthenticated == true)
        {
            var client = int.TryParse(http.User.FindFirstValue(Claim), out var id)
                ? await directory.ByIdAsync(id, http.RequestAborted)
                : null;
            if (client is null)
            {
                http.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }
            current.Use(client);
        }
        await next(http);
    }
}

/// <summary>Protects the endpoints the dispatch system calls. The X-Api-Key header also selects the client.</summary>
public sealed class DispatchKeyFilter(IClientDirectory directory, ICurrentClient current) : IAsyncAuthorizationFilter
{
    public const string Header = "X-Api-Key";

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var key = context.HttpContext.Request.Headers[Header].ToString();
        var client = key.Length == 0 ? null : await directory.ByApiKeyAsync(key, context.HttpContext.RequestAborted);
        if (client is null)
            throw new UnauthorizedException($"The {Header} header is missing or not valid.");
        current.Use(client);
    }
}
