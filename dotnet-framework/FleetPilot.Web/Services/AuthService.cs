using System;
using System.Data.Entity;
using System.Linq;
using FleetPilot.Web.Api;
using FleetPilot.Web.Data;
using FleetPilot.Web.Platform;

namespace FleetPilot.Web.Services
{
    public class AuthService
    {
        public const string WrongLogin = "Client code, email or password is incorrect.";
        public const string Expired = "Session expired. Please sign in again.";
        private const int RefreshDays = 30;

        private readonly ClientContext _context;
        private readonly ClientDb _db;

        public AuthService(ClientContext context)
        {
            _context = context;
            _db = context.Db;
        }

        public AuthResponse Login(LoginRequest request)
        {
            var email = request.Email.Trim().ToLowerInvariant();
            var user = _db.Users.FirstOrDefault(u => u.Email == email && !u.IsDeleted);
            if (user == null || !Passwords.Verify(request.Password, user.PasswordHash)) throw AppError.Unauthorized(WrongLogin);
            if (!user.IsActive) throw AppError.Unauthorized("This account is disabled. Contact your administrator.");
            return Issue(user, null);
        }

        public AuthResponse Refresh(string token)
        {
            var hash = Tokens.Hash(token);
            var stored = _db.RefreshTokens.Include(t => t.User).FirstOrDefault(t => t.TokenHash == hash);
            if (stored == null) throw AppError.Unauthorized(Expired);
            if (stored.RevokedAt != null)
            {
                // A replaced token was used again: treat it as stolen and end all of this user's sessions.
                RevokeAll(stored.UserId);
                throw AppError.Unauthorized(Expired);
            }
            if (stored.ExpiresAt <= DateTime.UtcNow || stored.User.IsDeleted || !stored.User.IsActive) throw AppError.Unauthorized(Expired);
            return Issue(stored.User, stored);
        }

        public void Logout(string token)
        {
            var hash = Tokens.Hash(token);
            var stored = _db.RefreshTokens.FirstOrDefault(t => t.TokenHash == hash && t.RevokedAt == null);
            if (stored == null) return;
            stored.RevokedAt = DateTime.UtcNow;
            _db.SaveChanges();
        }

        public UserDto Me()
        {
            var user = _db.Users.FirstOrDefault(u => u.Id == _context.Caller.Id && !u.IsDeleted);
            if (user == null) throw AppError.Unauthorized("Account not found.");
            return new UserDto(user);
        }

        public void ChangePassword(ChangePasswordRequest request)
        {
            var user = _db.Users.First(u => u.Id == _context.Caller.Id);
            if (!Passwords.Verify(request.CurrentPassword, user.PasswordHash)) throw AppError.Rule("Current password is incorrect.");
            user.PasswordHash = Passwords.Hash(request.NewPassword);
            RevokeAll(user.Id);
        }

        /// <summary>The client number in front says which database to look in when the token comes back.</summary>
        public static int? ClientIdOf(string refreshToken)
        {
            var dot = (refreshToken ?? "").IndexOf('.');
            return dot > 0 && int.TryParse(refreshToken.Substring(0, dot), out var id) ? id : (int?)null;
        }

        private AuthResponse Issue(User user, RefreshToken replacing)
        {
            var clientId = _context.Client.Id;
            var access = AccessTokens.Create(user, clientId, out var accessExpires);
            var refresh = clientId + "." + Tokens.Create(48);
            var now = DateTime.UtcNow;
            var stored = new RefreshToken { UserId = user.Id, TokenHash = Tokens.Hash(refresh), CreatedAt = now, ExpiresAt = now.AddDays(RefreshDays) };
            _db.RefreshTokens.Add(stored);
            if (replacing != null) replacing.RevokedAt = now;
            _db.SaveChanges();
            if (replacing != null)
            {
                replacing.ReplacedByTokenId = stored.Id;
                _db.SaveChanges();
            }
            return new AuthResponse
            {
                AccessToken = access,
                AccessTokenExpiresAt = accessExpires,
                RefreshToken = refresh,
                RefreshTokenExpiresAt = stored.ExpiresAt,
                User = new UserDto(user),
                ClientName = _context.Client.Name,
            };
        }

        private void RevokeAll(int userId)
        {
            foreach (var t in _db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null)) t.RevokedAt = DateTime.UtcNow;
            _db.SaveChanges();
        }
    }
}
