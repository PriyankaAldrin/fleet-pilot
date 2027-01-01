using System;
using System.Data.Entity;
using System.Globalization;
using System.Linq;
using FleetPilot.Web.Api;
using FleetPilot.Web.Data;
using FleetPilot.Web.Platform;

namespace FleetPilot.Web.Services
{
    /// <summary>A client's admins and drivers.</summary>
    public class PeopleService
    {
        private readonly ClientDb _db;
        private readonly Caller _caller;
        private readonly ClientContext _context;

        public PeopleService(ClientContext context)
        {
            _context = context;
            _db = context.Db;
            _caller = context.Caller;
        }

        private IQueryable<User> Admins => _db.Users.Where(u => !u.IsDeleted && u.Role == Roles.Admin);
        private IQueryable<Driver> Drivers => _db.Drivers.Include(d => d.User).Where(d => !d.User.IsDeleted);

        // ---------- admins ----------

        public Paged<AdminDto> ListAdmins(UserListQuery query)
        {
            var q = Admins;
            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var s = query.Search.Trim();
                q = q.Where(u => u.Name.Contains(s) || u.Email.Contains(s) || u.Phone.Contains(s));
            }
            if (query.IsActive != null) q = q.Where(u => u.IsActive == query.IsActive);
            return q.OrderBy(u => u.Name).ThenBy(u => u.Id).Page(query, u => new AdminDto(u));
        }

        public AdminDto GetAdmin(int id) => new AdminDto(LoadAdmin(id));

        public AdminDto AddAdmin(AdminRequest request)
        {
            var user = new User { Role = Roles.Admin, PasswordHash = Passwords.Hash(request.Password) };
            Fill(user, request);
            _db.Users.Add(user);
            _db.SaveChanges();
            return new AdminDto(user);
        }

        public AdminDto ChangeAdmin(int id, AdminRequest request)
        {
            var user = LoadAdmin(id);
            if (id == _caller.Id && !request.IsActive) throw AppError.Rule("You cannot deactivate your own account.");
            if (user.IsActive && !request.IsActive) EnsureAnotherAdmin(id);
            Fill(user, request);
            if (!string.IsNullOrEmpty(request.NewPassword)) user.PasswordHash = Passwords.Hash(request.NewPassword);
            _db.SaveChanges();
            return new AdminDto(user);
        }

        public void DeleteAdmin(int id)
        {
            if (id == _caller.Id) throw AppError.Rule("You cannot delete your own account.");
            var user = LoadAdmin(id);
            EnsureAnotherAdmin(id);
            Hide(user);
        }

        // ---------- drivers ----------

        public Paged<DriverDto> ListDrivers(UserListQuery query)
        {
            DispatchSync.TryRun(_context);
            var q = Drivers;
            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var s = query.Search.Trim();
                q = q.Where(d => d.User.Name.Contains(s) || d.User.Email.Contains(s) || d.LicenseNo.Contains(s) || d.User.Phone.Contains(s));
            }
            if (query.IsActive != null) q = q.Where(d => d.User.IsActive == query.IsActive);
            return q.OrderBy(d => d.User.Name).ThenBy(d => d.UserId).Page(query, d => new DriverDto(d));
        }

        public DriverDto GetDriver(int id) => new DriverDto(LoadDriver(id));

        public DriverDto AddDriver(DriverRequest request)
        {
            if (_context.Tables != null) throw AppError.Rule("Add the driver in the dispatch system. They then appear here.");
            var driver = new Driver { User = new User { Role = Roles.Driver, PasswordHash = Passwords.Hash(request.Password) } };
            Fill(driver, request);
            _db.Drivers.Add(driver);
            _db.SaveChanges();
            return new DriverDto(driver);
        }

        public DriverDto ChangeDriver(int id, DriverRequest request)
        {
            var driver = LoadDriver(id);
            if (driver.ExternalId == null) Fill(driver, request);
            else
            {
                // The rest comes from the dispatch system and would be replaced again.
                driver.User.IsActive = request.IsActive;
                FillLicense(driver, request);
            }
            if (!string.IsNullOrEmpty(request.NewPassword) && DriverPasswords.InDispatch(_context, driver)) throw AppError.Rule(DriverPasswords.ChangeThere);
            if (!string.IsNullOrEmpty(request.NewPassword)) driver.User.PasswordHash = Passwords.Hash(request.NewPassword);
            _db.SaveChanges();
            return new DriverDto(driver);
        }

        public void DeleteDriver(int id)
        {
            var driver = LoadDriver(id);
            if (driver.ExternalId != null) throw AppError.Rule("This driver comes from the dispatch system. Turn off Active instead.");
            if (_db.Shifts.Any(s => s.DriverId == id && s.Status == ShiftStatus.Active))
                throw AppError.Rule("This driver has an active shift. End it before deleting the driver.");
            Hide(driver.User);
        }

        // ---------- helpers ----------

        private void Fill(User user, AdminRequest request)
        {
            var email = request.Email.Trim().ToLowerInvariant();
            if (_db.Users.Any(u => !u.IsDeleted && u.Email == email && u.Id != user.Id))
                throw AppError.Conflict("A user with email " + email + " already exists.");
            user.Name = request.Name.Trim();
            user.Email = email;
            user.Phone = request.Phone?.Trim();
            user.IsActive = request.IsActive;
        }

        private void Fill(Driver driver, DriverRequest request)
        {
            var code = string.IsNullOrWhiteSpace(request.DispatchCode) ? null : request.DispatchCode.Trim();
            if (code != null && Drivers.Any(d => d.DispatchCode == code && d.UserId != driver.UserId))
                throw AppError.Conflict("Another driver already has the dispatch code " + code + ".");
            Fill(driver.User, request);
            FillLicense(driver, request);
            driver.DispatchCode = code;
        }

        public bool FromDispatch(int driverId) => _db.Drivers.Any(d => d.UserId == driverId && d.ExternalId != null);

        private static void FillLicense(Driver driver, DriverRequest request)
        {
            driver.LicenseNo = (request.LicenseNo ?? "").Trim();
            driver.LicenseExpiry = string.IsNullOrEmpty(request.LicenseExpiry)
                ? (DateTime?)null
                : DateTime.ParseExact(request.LicenseExpiry, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        /// <summary>Deleted people are kept, so their shifts stay in the reports.</summary>
        private void Hide(User user)
        {
            user.IsDeleted = true;
            user.DeletedAt = DateTime.UtcNow;
            _db.SaveChanges();
        }

        private User LoadAdmin(int id) =>
            Admins.FirstOrDefault(u => u.Id == id) ?? throw AppError.NotFound("Admin " + id + " was not found.");

        private Driver LoadDriver(int id) =>
            Drivers.FirstOrDefault(d => d.UserId == id) ?? throw AppError.NotFound("Driver " + id + " was not found.");

        private void EnsureAnotherAdmin(int exceptId)
        {
            if (!Admins.Any(u => u.Id != exceptId && u.IsActive)) throw AppError.Rule("At least one active admin must remain.");
        }
    }
}
