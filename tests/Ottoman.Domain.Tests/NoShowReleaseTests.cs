using FluentAssertions;
using Ottoman.Domain.Reservations;

namespace Ottoman.Domain.Tests;

/// <summary>A no-show frees exactly the steps that have not started, the same rule availability uses.</summary>
public class NoShowReleaseTests
{
    private static readonly DateTime Start = new(2030, 1, 7, 9, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Steps_from_now_on_are_released_and_the_ones_under_way_stay()
    {
        var steps = SlotGrid.Occupied(Start, 60, 15); // 9:00, 9:15, 9:30, 9:45
        var released = SlotGrid.ToRelease(steps, Start.AddMinutes(20));
        released.Should().Equal(Start.AddMinutes(30), Start.AddMinutes(45));
    }

    [Fact]
    public void A_step_starting_exactly_now_is_released()
    {
        var steps = SlotGrid.Occupied(Start, 30, 15);
        SlotGrid.ToRelease(steps, Start.AddMinutes(15)).Should().Equal(Start.AddMinutes(15));
    }

    [Fact]
    public void After_the_end_nothing_is_left_to_release()
    {
        var steps = SlotGrid.Occupied(Start, 30, 15);
        SlotGrid.ToRelease(steps, Start.AddHours(2)).Should().BeEmpty();
    }
}
