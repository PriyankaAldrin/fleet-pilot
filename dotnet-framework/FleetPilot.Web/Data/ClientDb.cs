using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Data.Entity;
using System.Data.Entity.Infrastructure;
using System.Linq;
using System.Reflection;
using FleetPilot.Web.Api;
using Newtonsoft.Json;

namespace FleetPilot.Web.Data
{
    /// <summary>One client's own database. All times are stored in UTC.</summary>
    public class ClientDb : DbContext
    {
        private readonly Caller _caller;

        static ClientDb() => Database.SetInitializer<ClientDb>(null); // the tables come from App_Data/Sql

        public ClientDb(string connectionString, Caller caller) : base(connectionString)
        {
            _caller = caller;
            Configuration.LazyLoadingEnabled = false;
            Configuration.ProxyCreationEnabled = false;
            Configuration.ValidateOnSaveEnabled = false; // requests are checked before they get here
            ((IObjectContextAdapter)this).ObjectContext.ObjectMaterialized += (s, e) => MarkUtc(e.Entity);
        }

        public DbSet<User> Users { get; set; }
        public DbSet<Driver> Drivers { get; set; }
        public DbSet<Vehicle> Vehicles { get; set; }
        public DbSet<Shift> Shifts { get; set; }
        public DbSet<Booking> Bookings { get; set; }
        public DbSet<RefreshToken> RefreshTokens { get; set; }
        public DbSet<AuditLog> AuditLogs { get; set; }

        public IQueryable<Shift> ShiftsWithDetails => Shifts.Include(s => s.Driver.User).Include(s => s.Vehicle);
        public IQueryable<Booking> BookingsWithDetails => Bookings.Include(b => b.Driver.User).Include(b => b.Shift.Vehicle);

        protected override void OnModelCreating(DbModelBuilder b)
        {
            b.HasDefaultSchema("fleetpilot");
            b.Properties<DateTime>().Configure(p => p.HasColumnType("datetime2"));

            b.Entity<Driver>().HasKey(d => d.UserId).HasRequired(d => d.User).WithOptional(u => u.Driver);
            b.Entity<Driver>().Property(d => d.LicenseExpiry).HasColumnType("date");
            b.Entity<Shift>().HasRequired(s => s.Driver).WithMany().HasForeignKey(s => s.DriverId).WillCascadeOnDelete(false);
            b.Entity<Shift>().HasRequired(s => s.Vehicle).WithMany().HasForeignKey(s => s.VehicleId).WillCascadeOnDelete(false);
            b.Entity<Booking>().HasRequired(k => k.Driver).WithMany().HasForeignKey(k => k.DriverId).WillCascadeOnDelete(false);
            b.Entity<Booking>().HasOptional(k => k.Shift).WithMany().HasForeignKey(k => k.ShiftId);
            // Checked on every update, so a driver cannot accept a booking that dispatch just moved or cancelled.
            b.Entity<Booking>().Property(k => k.Status).IsConcurrencyToken();
            b.Entity<Booking>().Property(k => k.DriverId).IsConcurrencyToken();
            b.Entity<RefreshToken>().HasRequired(t => t.User).WithMany().HasForeignKey(t => t.UserId);
        }

        public override int SaveChanges()
        {
            var now = DateTime.UtcNow;
            SetTimes(now);
            // Only admins' changes are kept: what drivers do is already on the shift or booking.
            var audit = _caller != null && _caller.IsAdmin ? Audit() : new List<PendingAudit>();
            if (audit.Count == 0) return base.SaveChanges();

            using (var transaction = Database.CurrentTransaction == null ? Database.BeginTransaction() : null)
            {
                var saved = base.SaveChanges();
                foreach (var a in audit)
                {
                    AuditLogs.Add(new AuditLog
                    {
                        UserId = _caller.Id,
                        UserEmail = _caller.Email,
                        Action = a.Action,
                        EntityType = a.Entry.Entity.GetType().Name,
                        EntityId = Convert.ToString(a.Entry.CurrentValues[a.Entry.Entity is Driver ? "UserId" : "Id"]),
                        Changes = JsonConvert.SerializeObject(a.Changes),
                        Timestamp = now,
                    });
                }
                base.SaveChanges(); // needs the ids from the first save
                transaction?.Commit();
                return saved;
            }
        }

        private void SetTimes(DateTime now)
        {
            foreach (var entry in ChangeTracker.Entries().Where(e => e.State == EntityState.Added || e.State == EntityState.Modified))
            {
                var added = entry.State == EntityState.Added;
                switch (entry.Entity)
                {
                    case User u: if (added) u.CreatedAt = now; else u.UpdatedAt = now; break;
                    case Vehicle v: if (added) v.CreatedAt = now; else v.UpdatedAt = now; break;
                    case Shift s: if (added) s.CreatedAt = now; else s.UpdatedAt = now; break;
                    case Booking k: if (added) k.CreatedAt = now; k.UpdatedAt = now; break;
                }
            }
        }

        private class PendingAudit
        {
            public DbEntityEntry Entry;
            public string Action;
            public Dictionary<string, object> Changes;
        }

        private List<PendingAudit> Audit()
        {
            var list = new List<PendingAudit>();
            foreach (var entry in ChangeTracker.Entries().Where(e => e.Entity is IAuditable).ToList())
            {
                if (entry.State == EntityState.Added)
                {
                    list.Add(new PendingAudit
                    {
                        Entry = entry,
                        Action = "Create",
                        Changes = entry.CurrentValues.PropertyNames.Where(p => p != "PasswordHash" && p != "Id" && p != "UserId")
                            .ToDictionary(p => p, p => entry.CurrentValues[p]),
                    });
                }
                else if (entry.State == EntityState.Modified)
                {
                    var changes = entry.CurrentValues.PropertyNames
                        .Where(p => !Equals(entry.OriginalValues[p], entry.CurrentValues[p]))
                        .ToDictionary(p => p, p => p == "PasswordHash"
                            ? (object)"(changed)"
                            : new { from = entry.OriginalValues[p], to = entry.CurrentValues[p] });
                    if (changes.Count == 0) continue;
                    var deleted = changes.ContainsKey("IsDeleted") && Equals(entry.CurrentValues["IsDeleted"], true);
                    list.Add(new PendingAudit { Entry = entry, Action = deleted ? "Delete" : "Update", Changes = changes });
                }
            }
            return list;
        }

        // SQL Server returns times without a zone. Without this the phone would read them as its own local time.
        private static readonly ConcurrentDictionary<Type, PropertyInfo[]> Times = new ConcurrentDictionary<Type, PropertyInfo[]>();

        private static void MarkUtc(object entity)
        {
            var properties = Times.GetOrAdd(entity.GetType(), t => t.GetProperties()
                .Where(p => p.PropertyType == typeof(DateTime) || p.PropertyType == typeof(DateTime?)).ToArray());
            foreach (var p in properties)
                if (p.GetValue(entity) is DateTime d && d.Kind == DateTimeKind.Unspecified)
                    p.SetValue(entity, DateTime.SpecifyKind(d, DateTimeKind.Utc));
        }
    }
}
