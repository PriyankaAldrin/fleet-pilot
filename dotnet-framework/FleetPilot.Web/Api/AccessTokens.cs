using System;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using FleetPilot.Web.Data;
using FleetPilot.Web.Platform;
using Microsoft.IdentityModel.Tokens;

namespace FleetPilot.Web.Api
{
    /// <summary>The short-lived token the app sends with every request.</summary>
    public static class AccessTokens
    {
        private const string Issuer = "FleetPilot";
        private const string Audience = "FleetPilot.App";
        private const string ClientClaim = "client";
        private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

        private static SymmetricSecurityKey Key => new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Settings.JwtSigningKey));

        public static string Create(User user, int clientId, out DateTime expires)
        {
            var now = DateTime.UtcNow;
            expires = now.Add(Lifetime);
            var claims = new[]
            {
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Email, user.Email),
                new Claim(ClaimTypes.Name, user.Name),
                new Claim(ClaimTypes.Role, user.Role),
                new Claim(ClientClaim, clientId.ToString()),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            };
            return new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
                Issuer, Audience, claims, now, expires, new SigningCredentials(Key, SecurityAlgorithms.HmacSha256)));
        }

        /// <summary>Null when the token is missing, changed or expired.</summary>
        public static Caller Read(string token, out int clientId)
        {
            clientId = 0;
            if (string.IsNullOrEmpty(token)) return null;
            var handler = new JwtSecurityTokenHandler();
            handler.InboundClaimTypeMap.Clear();
            ClaimsPrincipal user;
            try
            {
                user = handler.ValidateToken(token, new TokenValidationParameters
                {
                    ValidIssuer = Issuer,
                    ValidAudience = Audience,
                    IssuerSigningKey = Key,
                    ClockSkew = TimeSpan.FromSeconds(30),
                }, out _);
            }
            catch (Exception ex) when (ex is SecurityTokenException || ex is ArgumentException)
            {
                return null;
            }
            if (!int.TryParse(user.FindFirst(ClientClaim)?.Value, out clientId)) return null;
            if (!int.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var id)) return null;
            return new Caller { Id = id, Email = user.FindFirst(ClaimTypes.Email)?.Value, Role = user.FindFirst(ClaimTypes.Role)?.Value };
        }
    }
}
