using FluentAssertions;
using Ottoman.Domain.Reservations;

namespace Ottoman.Domain.Tests;

/// <summary>Who may move a booking to another time, and what its status becomes.</summary>
public class ReservationRescheduleTests
{
    private static readonly DateTime Now = new(2030, 1, 7, 8, 0, 0, DateTimeKind.Utc);
    private const int Window = 120;

    private static Transition Move(ReservationStatus from, ActorKind actor, double hoursToStart) =>
        ReservationStateMachine.CanReschedule(from, actor, Now, Now.AddHours(hoursToStart), Window);

    [Theory]
    [InlineData(ReservationStatus.Pending)]
    [InlineData(ReservationStatus.Confirmed)]
    public void A_client_moves_an_open_booking_well_before_it_starts(ReservationStatus status) =>
        Move(status, ActorKind.Client, 5).Allowed.Should().BeTrue();

    [Fact]
    public void A_client_cannot_move_it_inside_the_cancellation_window_or_after_the_start()
    {
        Move(ReservationStatus.Confirmed, ActorKind.Client, 1).Reason.Should().Contain("najkasnije 2 h");
        Move(ReservationStatus.Confirmed, ActorKind.Client, -0.5).Allowed.Should().BeFalse();
    }

    [Theory]
    [InlineData(ReservationStatus.Completed)]
    [InlineData(ReservationStatus.Cancelled)]
    [InlineData(ReservationStatus.NoShow)]
    public void A_closed_booking_is_never_moved(ReservationStatus status)
    {
        Move(status, ActorKind.Client, 5).Allowed.Should().BeFalse();
        Move(status, ActorKind.Admin, 5).Allowed.Should().BeFalse();
    }

    [Fact]
    public void The_admin_may_move_at_short_notice_but_a_barber_does_not_move_bookings()
    {
        Move(ReservationStatus.Confirmed, ActorKind.Admin, 0.25).Allowed.Should().BeTrue();
        Move(ReservationStatus.Confirmed, ActorKind.Employee, 5).Allowed.Should().BeFalse();
    }

    [Fact]
    public void A_client_s_new_time_waits_for_the_salon_only_when_the_salon_confirms_by_hand()
    {
        ReservationStateMachine.StatusAfterReschedule(ReservationStatus.Confirmed, ActorKind.Client, autoConfirm: false)
            .Should().Be(ReservationStatus.Pending);
        ReservationStateMachine.StatusAfterReschedule(ReservationStatus.Confirmed, ActorKind.Client, autoConfirm: true)
            .Should().Be(ReservationStatus.Confirmed);
        ReservationStateMachine.StatusAfterReschedule(ReservationStatus.Confirmed, ActorKind.Admin, autoConfirm: false)
            .Should().Be(ReservationStatus.Confirmed);
        ReservationStateMachine.StatusAfterReschedule(ReservationStatus.Pending, ActorKind.Client, autoConfirm: false)
            .Should().Be(ReservationStatus.Pending);
    }
}
