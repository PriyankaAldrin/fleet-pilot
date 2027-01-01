using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using FleetPilot.Api.Common;
using FleetPilot.Api.Domain;
using FleetPilot.Api.Options;
using FleetPilot.Api.Platform;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace FleetPilot.Api.Services;

public interface ITokenService
{
    (string Token, DateTime ExpiresAt) CreateAccessToken(User user, int clientId);
    (string Token, string Hash, DateTime ExpiresAt) CreateRefreshToken(int clientId);
    string HashRefreshToken(string token);
}

public sealed class TokenService(IOptions<JwtOptions> options, IClock clock) : ITokenService
{
    private readonly JwtOptions _opt = options.Value;

    public (string Token, DateTime ExpiresAt) CreateAccessToken(User user, int clientId)
    {
        var now = clock.UtcNow;
        var expires = now.AddMinutes(_opt.AccessTokenMinutes);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(ClaimTypes.Name, user.Name),
            new Claim(ClaimTypes.Role, user.Role.ToString()),
            new Claim(CurrentClientMiddleware.Claim, clientId.ToString()),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
        };
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_opt.SigningKey));
        var token = new JwtSecurityToken(
            _opt.Issuer,
            _opt.Audience,
            claims,
            notBefore: now,
            expires: expires,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }

    public (string Token, string Hash, DateTime ExpiresAt) CreateRefreshToken(int clientId)
    {
        // The client id in front tells us which database to look in when the token comes back.
        var token = $"{clientId}." + Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(48));
        return (token, HashRefreshToken(token), clock.UtcNow.AddDays(_opt.RefreshTokenDays));
    }

    /// <summary>The client a refresh token belongs to, or null when it is malformed.</summary>
    public static int? ClientIdOf(string refreshToken) =>
        int.TryParse(refreshToken.Split('.', 2)[0], out var id) && refreshToken.Contains('.') ? id : null;

    public string HashRefreshToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
