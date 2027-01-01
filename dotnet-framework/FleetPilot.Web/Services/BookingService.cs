using System;
using System.Data.Entity;
using System.Data.Entity.Infrastructure;
using System.Data.SqlClient;
using System.Globalization;
using System.Linq;
using FleetPilot.Web.Api;
using FleetPilot.Web.Data;
using FleetPilot.Web.Platform;

namespace FleetPilot.Web.Services
{
    public class BookingService
    {
        private readonly ClientContext _context;
        private readonly ClientDb _db;

        public BookingService(ClientContext context)
        {
            _context = context;
            _db = context.Db;
        }

        // ---------- dispatch system ----------

        public BookingDto Push(PushBookingRequest r)
        {
            var reference = r.Reference.Trim();
            var driver = FindDriver(r);
            var booking = _db.BookingsWithDetails.FirstOrDefault(b => b.Reference == reference);
            if (booking == null)
            {
                booking = new Booking { Reference = reference };
                Assign(booking, driver);
                _db.Bookings.Add(booking);
            }
            else if (booking.Status == BookingStatus.Completed)
            {
                throw AppError.Conflict("Booking " + reference + " is already finished and cannot be changed.");
            }
            else if (booking.DriverId != driver.UserId || booking.Status == BookingStatus.Cancelled)
            {
                // A new driver, or a cancelled booking that is back on, has to be accepted again.
                Assign(booking, driver);
            }

            booking.PickupTime = _context.Time.ToUtc(r.PickupTime);
            booking.PickupLocation = r.PickupLocation.Trim();
            booking.DropoffLocation = r.DropoffLocation?.Trim();
            booking.PassengerName = r.PassengerName?.Trim();
            booking.PassengerPhone = r.PassengerPhone?.Trim();
            booking.Passengers = r.Passengers;
            booking.Notes = r.Notes?.Trim();
            Save();
            return new BookingDto(booking);
        }

        public BookingDto Cancel(string reference)
        {
            reference = reference.Trim();
            var booking = _db.BookingsWithDetails.FirstOrDefault(b => b.Reference == reference);
            if (booking == null) throw AppError.NotFound("Booking " + reference + " was not found.");
            if (booking.Status == BookingStatus.Cancelled) return new BookingDto(booking);
            if (booking.Status == BookingStatus.Completed)
                throw AppError.Conflict("Booking " + reference + " is already finished and cannot be cancelled.");
            booking.Status = BookingStatus.Cancelled;
            booking.CancelledAt = DateTime.UtcNow;
            Save();
            return new BookingDto(booking);
        }

        /// <summary>One booking, or everything changed since a time. Oldest change first.</summary>
        public Paged<BookingDto> Changes(DispatchChangesQuery query)
        {
            var q = _db.BookingsWithDetails.AsNoTracking();
            if (!string.IsNullOrWhiteSpace(query.Reference))
            {
                var reference = query.Reference.Trim();
                q = q.Where(b => b.Reference == reference);
            }
            if (!string.IsNullOrWhiteSpace(query.ChangedSince))
            {
                if (!DateTime.TryParse(query.ChangedSince, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var since))
                    new Checks().Fail("changedSince", "Send a time such as 2027-01-02T09:00:00Z.").Done();
                var utc = _context.Time.ToUtc(since);
                q = q.Where(b => b.UpdatedAt >= utc);
            }
            return q.OrderBy(b => b.UpdatedAt).ThenBy(b => b.Id).Page(query, b => new BookingDto(b));
        }

        // ---------- app ----------

        /// <summary>Admins see every booking; drivers see only their own.</summary>
        public Paged<BookingDto> List(BookingListQuery query)
        {
            var q = _db.BookingsWithDetails.AsNoTracking();
            var driverId = _context.Caller.IsAdmin ? query.DriverId : _context.Caller.Id;
            if (driverId != null) q = q.Where(b => b.DriverId == driverId);
            if (!string.IsNullOrEmpty(query.Status)) q = q.Where(b => b.Status == query.Status);
            if (query.Open == true) q = q.Where(b => b.Status == BookingStatus.Assigned || b.Status == BookingStatus.Accepted);
            if (!string.IsNullOrWhiteSpace(query.Search))
            {
                var s = query.Search.Trim();
                q = q.Where(b => b.Reference.Contains(s) || b.Driver.User.Name.Contains(s) || b.PassengerName.Contains(s));
            }
            // Open rides in the order they happen; history newest first.
            var ordered = query.Open == true
                ? q.OrderBy(b => b.PickupTime).ThenBy(b => b.Id)
                : q.OrderByDescending(b => b.PickupTime).ThenByDescending(b => b.Id);
            return ordered.Page(query, b => new BookingDto(b));
        }

        public BookingDto Accept(int id)
        {
            var booking = LoadOwn(id);
            if (booking.Status == BookingStatus.Accepted) return new BookingDto(booking);
            if (booking.Status != BookingStatus.Assigned)
                throw AppError.Conflict("This ride is already " + booking.Status.ToLowerInvariant() + ".");
            booking.Status = BookingStatus.Accepted;
            booking.AcceptedAt = DateTime.UtcNow;
            Save();
            return new BookingDto(booking);
        }

        public BookingDto Finish(int id)
        {
            var booking = LoadOwn(id);
            if (booking.Status == BookingStatus.Completed) return new BookingDto(booking);
            if (booking.Status == BookingStatus.Cancelled) throw AppError.Conflict("This ride was cancelled by dispatch.");
            if (booking.Status != BookingStatus.Accepted) throw AppError.Rule("Accept the ride before finishing it.");
            booking.Status = BookingStatus.Completed;
            booking.CompletedAt = DateTime.UtcNow;
            booking.Shift = _db.Shifts.Include(s => s.Vehicle)
                .FirstOrDefault(s => s.DriverId == booking.DriverId && s.Status == ShiftStatus.Active);
            Save();
            return new BookingDto(booking);
        }

        private static void Assign(Booking b, Driver driver)
        {
            b.Driver = driver;
            b.DriverId = driver.UserId;
            b.Status = BookingStatus.Assigned;
            b.AssignedAt = DateTime.UtcNow;
            b.AcceptedAt = null;
            b.CancelledAt = null;
        }

        private Driver FindDriver(PushBookingRequest r)
        {
            var active = _db.Drivers.Include(d => d.User).Where(d => !d.User.IsDeleted && d.User.IsActive);
            if (!string.IsNullOrWhiteSpace(r.DriverCode))
            {
                var code = r.DriverCode.Trim();
                return active.FirstOrDefault(d => d.DispatchCode == code)
                    ?? throw AppError.Rule("No active driver has the dispatch code '" + code + "'. Set it on the driver in the app.");
            }
            var email = r.DriverEmail.Trim().ToLowerInvariant();
            return active.FirstOrDefault(d => d.User.Email == email)
                ?? throw AppError.Rule("No active driver has the email '" + email + "'.");
        }

        private Booking LoadOwn(int id)
        {
            var driverId = _context.Caller.Id;
            return _db.BookingsWithDetails.FirstOrDefault(b => b.Id == id && b.DriverId == driverId)
                ?? throw AppError.NotFound("This ride is no longer assigned to you.");
        }

        private void Save()
        {
            try
            {
                _db.SaveChanges();
            }
            catch (DbUpdateConcurrencyException)
            {
                throw AppError.Conflict("This ride was just changed by someone else. Refresh and try again.");
            }
            catch (DbUpdateException ex) when (Sql.IsDuplicate(ex))
            {
                throw AppError.Conflict("This booking is being saved by another request. Send it again.");
            }
        }
    }

    internal static class Sql
    {
        /// <summary>A unique index refused the change.</summary>
        public static bool IsDuplicate(Exception ex) =>
            ex.GetBaseException() is SqlException sql && (sql.Number == 2601 || sql.Number == 2627);
    }
}
