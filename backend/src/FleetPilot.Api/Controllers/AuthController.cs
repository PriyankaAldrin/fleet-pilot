using FleetPilot.Api.Common;
using FleetPilot.Api.Dtos;
using FleetPilot.Api.Platform;
using FleetPilot.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace FleetPilot.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(IClientDirectory clients, ICurrentClient currentClient) : ControllerBase
{
    // Resolved on use: the service opens the client's database, so the client has to be known first.
    private IAuthService Auth => HttpContext.RequestServices.GetRequiredService<IAuthService>();

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    public async Task<AuthResponse> Login(LoginRequest request, CancellationToken ct)
    {
        currentClient.Use(await clients.ByCodeAsync(request.ClientCode, ct)
            ?? throw new UnauthorizedException("Client code, email or password is incorrect."));
        return await Auth.LoginAsync(request, ct);
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    public async Task<AuthResponse> Refresh(RefreshRequest request, CancellationToken ct)
    {
        if (!await UseClientOfAsync(request.RefreshToken, ct))
            throw new UnauthorizedException("Session expired. Please sign in again.");
        return await Auth.RefreshAsync(request.RefreshToken, ct);
    }

    [HttpPost("logout")]
    [AllowAnonymous]
    public async Task<IActionResult> Logout(RefreshRequest request, CancellationToken ct)
    {
        if (await UseClientOfAsync(request.RefreshToken, ct)) await Auth.LogoutAsync(request.RefreshToken, ct);
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    public Task<UserDto> Me(CancellationToken ct) => Auth.MeAsync(ct);

    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct)
    {
        await Auth.ChangePasswordAsync(request, ct);
        return NoContent();
    }

    private async Task<bool> UseClientOfAsync(string refreshToken, CancellationToken ct)
    {
        if (TokenService.ClientIdOf(refreshToken) is not { } id || await clients.ByIdAsync(id, ct) is not { } client) return false;
        currentClient.Use(client);
        return true;
    }
}
