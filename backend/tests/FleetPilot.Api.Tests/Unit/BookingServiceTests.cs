using FleetPilot.Api.Common;
using FleetPilot.Api.Domain;
using FleetPilot.Api.Dtos;
using FleetPilot.Api.Tests.Support;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace FleetPilot.Api.Tests.Unit;

public class BookingServiceTests : IDisposable
{
    private readonly TestDb _t = new();

    public void Dispose() => _t.Dispose();

    private static PushBookingRequest Push(string email, string pickup = "Airport", string reference = "B1") =>
        new(reference, null, email, new DateTime(2026, 3, 10, 18, 0, 0), pickup, null, null, null, null, null);

    [Fact]
    public async Task Same_reference_updates_and_keeps_the_acceptance()
    {
        var d = _t.AddDriver();
        var b = await _t.Bookings().PushAsync(Push(d.User.Email));
        _t.CurrentUser.SignIn(d.User);
        await _t.Bookings().AcceptAsync(b.Id);

        var updated = await _t.Bookings().PushAsync(Push(d.User.Email, "Hotel"));

        updated.Id.Should().Be(b.Id);
        updated.PickupLocation.Should().Be("Hotel");
        updated.Status.Should().Be(BookingStatus.Accepted);
    }

    [Fact]
    public async Task Moving_to_another_driver_needs_a_new_acceptance()
    {
        var first = _t.AddDriver();
        var second = _t.AddDriver("two@test.local", "Two");
        var b = await _t.Bookings().PushAsync(Push(first.User.Email));
        _t.CurrentUser.SignIn(first.User);
        await _t.Bookings().AcceptAsync(b.Id);

        var moved = await _t.Bookings().PushAsync(Push(second.User.Email));

        moved.Status.Should().Be(BookingStatus.Assigned);
        moved.AcceptedAt.Should().BeNull();
        (await _t.Bookings().ListAsync(new BookingListQuery())).Items.Should().BeEmpty();
        await FluentActions.Awaiting(() => _t.Bookings().FinishAsync(b.Id)).Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Ride_steps_are_enforced()
    {
        var d = _t.AddDriver();
        var b = await _t.Bookings().PushAsync(Push(d.User.Email));
        _t.CurrentUser.SignIn(d.User);
        await FluentActions.Awaiting(() => _t.Bookings().FinishAsync(b.Id)).Should().ThrowAsync<BusinessRuleException>();

        await _t.Bookings().CancelAsync("B1");
        await FluentActions.Awaiting(() => _t.Bookings().AcceptAsync(b.Id)).Should().ThrowAsync<ConflictException>();

        // Dispatch puts it back on, and the driver completes it.
        (await _t.Bookings().PushAsync(Push(d.User.Email))).Status.Should().Be(BookingStatus.Assigned);
        await _t.Bookings().AcceptAsync(b.Id);
        (await _t.Bookings().FinishAsync(b.Id)).Status.Should().Be(BookingStatus.Completed);
        await FluentActions.Awaiting(() => _t.Bookings().CancelAsync("B1")).Should().ThrowAsync<ConflictException>();
        await FluentActions.Awaiting(() => _t.Bookings().PushAsync(Push(d.User.Email))).Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Driver_cannot_accept_a_booking_that_changed_meanwhile()
    {
        var d = _t.AddDriver();
        var b = await _t.Bookings().PushAsync(Push(d.User.Email));
        _t.CurrentUser.SignIn(d.User);
        // Another request cancels it after this one loaded it.
        await _t.Db.Database.ExecuteSqlRawAsync("UPDATE Bookings SET Status = 'Cancelled'");

        await FluentActions.Awaiting(() => _t.Bookings().AcceptAsync(b.Id)).Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Unknown_driver_is_refused() =>
        await FluentActions.Awaiting(() => _t.Bookings().PushAsync(Push("nobody@x.io"))).Should().ThrowAsync<BusinessRuleException>();
}
