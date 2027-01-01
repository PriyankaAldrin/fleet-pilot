using FleetPilot.Api.Common;
using FleetPilot.Api.Domain;
using FleetPilot.Api.Dtos;
using FleetPilot.Api.Repositories;
using Microsoft.EntityFrameworkCore;

namespace FleetPilot.Api.Services;

public interface IBookingService
{
    Task<BookingDto> PushAsync(PushBookingRequest request, CancellationToken ct = default);
    Task<BookingDto> CancelAsync(string reference, CancellationToken ct = default);
    Task<PagedResult<BookingDto>> ChangesAsync(DispatchChangesQuery query, CancellationToken ct = default);
    Task<PagedResult<BookingDto>> ListAsync(BookingListQuery query, CancellationToken ct = default);
    Task<BookingDto> AcceptAsync(int id, CancellationToken ct = default);
    Task<BookingDto> FinishAsync(int id, CancellationToken ct = default);
}

public sealed class BookingService(
    IRepository<Booking> bookings,
    IRepository<Driver> drivers,
    IRepository<Shift> shifts,
    IUnitOfWork uow,
    ICurrentUser currentUser,
    IClock clock,
    CompanyTime companyTime) : IBookingService
{
    private IQueryable<Booking> WithDetails => bookings.Query()
        .Include(b => b.Driver).ThenInclude(d => d.User)
        .Include(b => b.Shift).ThenInclude(s => s!.Vehicle);

    // ---------- dispatch system ----------

    public async Task<BookingDto> PushAsync(PushBookingRequest r, CancellationToken ct = default)
    {
        var reference = r.Reference.Trim();
        var driver = await FindDriverAsync(r, ct);
        var booking = await WithDetails.FirstOrDefaultAsync(b => b.Reference == reference, ct);

        if (booking is null)
        {
            booking = new Booking { Reference = reference };
            Assign(booking, driver);
            bookings.Add(booking);
        }
        else if (booking.Status == BookingStatus.Completed)
        {
            throw new ConflictException($"Booking {reference} is already finished and cannot be changed.");
        }
        else if (booking.DriverId != driver.UserId || booking.Status == BookingStatus.Cancelled)
        {
            // A new driver, or a cancelled booking that is back on, has to be accepted again.
            Assign(booking, driver);
        }

        booking.PickupTime = companyTime.ToUtc(r.PickupTime);
        booking.PickupLocation = r.PickupLocation.Trim();
        booking.DropoffLocation = r.DropoffLocation?.Trim();
        booking.PassengerName = r.PassengerName?.Trim();
        booking.PassengerPhone = r.PassengerPhone?.Trim();
        booking.Passengers = r.Passengers;
        booking.Notes = r.Notes?.Trim();
        await SaveAsync(ct);
        return booking.ToDto();
    }

    public async Task<BookingDto> CancelAsync(string reference, CancellationToken ct = default)
    {
        reference = reference.Trim();
        var booking = await WithDetails.FirstOrDefaultAsync(b => b.Reference == reference, ct)
            ?? throw NotFoundException.For("Booking", reference);
        if (booking.Status == BookingStatus.Cancelled) return booking.ToDto();
        if (booking.Status == BookingStatus.Completed)
            throw new ConflictException($"Booking {reference} is already finished and cannot be cancelled.");
        booking.Status = BookingStatus.Cancelled;
        booking.CancelledAt = clock.UtcNow;
        await SaveAsync(ct);
        return booking.ToDto();
    }

    public async Task<PagedResult<BookingDto>> ChangesAsync(DispatchChangesQuery query, CancellationToken ct = default)
    {
        var q = WithDetails.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(query.Reference))
        {
            var reference = query.Reference.Trim();
            q = q.Where(b => b.Reference == reference);
        }
        if (query.ChangedSince is { } since)
        {
            var utc = companyTime.ToUtc(since);
            q = q.Where(b => b.UpdatedAt >= utc);
        }
        return await PageAsync(q.OrderBy(b => b.UpdatedAt).ThenBy(b => b.Id), query, ct);
    }

    // ---------- app ----------

    public async Task<PagedResult<BookingDto>> ListAsync(BookingListQuery query, CancellationToken ct = default)
    {
        var q = WithDetails.AsNoTracking();
        // Drivers only ever see their own bookings.
        var driverId = currentUser.IsAdmin ? query.DriverId : currentUser.RequireId();
        if (driverId is { } d) q = q.Where(b => b.DriverId == d);
        if (query.Status is { } st) q = q.Where(b => b.Status == st);
        if (query.Open == true) q = q.Where(b => b.Status == BookingStatus.Assigned || b.Status == BookingStatus.Accepted);
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var s = query.Search.Trim();
            q = q.Where(b => b.Reference.Contains(s) || b.Driver.User.Name.Contains(s)
                             || (b.PassengerName != null && b.PassengerName.Contains(s)));
        }
        // Open rides in the order they happen; history newest first.
        q = query.Open == true
            ? q.OrderBy(b => b.PickupTime).ThenBy(b => b.Id)
            : q.OrderByDescending(b => b.PickupTime).ThenByDescending(b => b.Id);
        return await PageAsync(q, query, ct);
    }

    public async Task<BookingDto> AcceptAsync(int id, CancellationToken ct = default)
    {
        var booking = await LoadOwnAsync(id, ct);
        if (booking.Status == BookingStatus.Accepted) return booking.ToDto();
        if (booking.Status != BookingStatus.Assigned)
            throw new ConflictException($"This ride is already {booking.Status.ToString().ToLowerInvariant()}.");
        booking.Status = BookingStatus.Accepted;
        booking.AcceptedAt = clock.UtcNow;
        await SaveAsync(ct);
        return booking.ToDto();
    }

    public async Task<BookingDto> FinishAsync(int id, CancellationToken ct = default)
    {
        var booking = await LoadOwnAsync(id, ct);
        if (booking.Status == BookingStatus.Completed) return booking.ToDto();
        if (booking.Status == BookingStatus.Cancelled) throw new ConflictException("This ride was cancelled by dispatch.");
        if (booking.Status != BookingStatus.Accepted) throw new BusinessRuleException("Accept the ride before finishing it.");
        booking.Status = BookingStatus.Completed;
        booking.CompletedAt = clock.UtcNow;
        booking.Shift = await shifts.Query().Include(s => s.Vehicle)
            .FirstOrDefaultAsync(s => s.DriverId == booking.DriverId && s.Status == ShiftStatus.Active, ct);
        await SaveAsync(ct);
        return booking.ToDto();
    }

    private void Assign(Booking b, Driver driver)
    {
        b.Driver = driver;
        b.DriverId = driver.UserId;
        b.Status = BookingStatus.Assigned;
        b.AssignedAt = clock.UtcNow;
        b.AcceptedAt = null;
        b.CancelledAt = null;
    }

    private async Task<Driver> FindDriverAsync(PushBookingRequest r, CancellationToken ct)
    {
        var active = drivers.Query().Include(d => d.User).Where(d => !d.User.IsDeleted && d.User.IsActive);
        if (!string.IsNullOrWhiteSpace(r.DriverCode))
        {
            var code = r.DriverCode.Trim();
            return await active.FirstOrDefaultAsync(d => d.DispatchCode == code, ct)
                ?? throw new BusinessRuleException($"No active driver has the dispatch code '{code}'. Set it on the driver in the app.");
        }
        var email = r.DriverEmail!.Trim().ToLowerInvariant();
        return await active.FirstOrDefaultAsync(d => d.User.Email == email, ct)
            ?? throw new BusinessRuleException($"No active driver has the email '{email}'.");
    }

    private async Task<Booking> LoadOwnAsync(int id, CancellationToken ct)
    {
        var driverId = currentUser.RequireId();
        return await WithDetails.FirstOrDefaultAsync(b => b.Id == id && b.DriverId == driverId, ct)
            ?? throw new NotFoundException("This ride is no longer assigned to you.");
    }

    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await uow.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("This ride was just changed by someone else. Refresh and try again.");
        }
        catch (DbUpdateException ex) when (IsDuplicate(ex))
        {
            throw new ConflictException("This booking is being saved by another request. Send it again.");
        }
    }

    private static bool IsDuplicate(DbUpdateException ex) =>
        ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 };

    private static async Task<PagedResult<BookingDto>> PageAsync(IQueryable<Booking> q, PageQuery query, CancellationToken ct)
    {
        var page = await q.ToPagedAsync(query, ct);
        return new(page.Items.Select(b => b.ToDto()).ToList(), page.Page, page.PageSize, page.TotalCount);
    }
}
