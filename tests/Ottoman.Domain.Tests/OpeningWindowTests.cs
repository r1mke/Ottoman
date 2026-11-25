using FluentAssertions;
using Ottoman.Domain.Scheduling;

namespace Ottoman.Domain.Tests;

public class OpeningWindowTests
{
    private static readonly OpeningWindow Nine19 = new(new TimeOnly(9, 0), new TimeOnly(19, 0));

    private static TimeOnly T(int h, int m = 0) => new(h, m);

    [Fact]
    public void A_closed_day_has_no_window()
    {
        OpeningWindow.FromMinutes(null, null).Should().BeNull();
        OpeningWindow.FromMinutes(9 * 60, null).Should().BeNull();
        OpeningWindow.FromMinutes(600, 600).Should().BeNull("it closes the moment it opens");
    }

    [Fact]
    public void A_day_inside_the_opening_time_fits_and_one_that_reaches_outside_does_not()
    {
        Nine19.Contains(new WorkingDay(T(9), T(18))).Should().BeTrue();
        Nine19.Contains(new WorkingDay(T(9), T(19))).Should().BeTrue("touching the closing time is still inside");
        Nine19.Contains(new WorkingDay(T(9), T(20))).Should().BeFalse("a barber cannot work until 20h when the salon closes at 19h");
        Nine19.Contains(new WorkingDay(T(8), T(17))).Should().BeFalse();
    }

    [Fact]
    public void Clipping_cuts_a_day_that_reaches_outside_to_the_opening_time()
    {
        Nine19.Clip(new WorkingDay(T(8), T(20)))!.Should().Be(new WorkingDay(T(9), T(19)));
        Nine19.Clip(new WorkingDay(T(10), T(14)))!.Should().Be(new WorkingDay(T(10), T(14)), "a day inside is left alone");
    }

    [Fact]
    public void Clipping_a_day_that_is_entirely_outside_leaves_nothing()
    {
        Nine19.Clip(new WorkingDay(T(19), T(22))).Should().BeNull();
        Nine19.Clip(new WorkingDay(T(5), T(9))).Should().BeNull();
    }

    [Fact]
    public void A_break_survives_clipping_only_as_far_as_it_is_still_inside()
    {
        Nine19.Clip(new WorkingDay(T(9), T(20), T(12), T(12, 30)))!.Should().Be(new WorkingDay(T(9), T(19), T(12), T(12, 30)));
        Nine19.Clip(new WorkingDay(T(9), T(22), T(20), T(21)))!.Should().Be(new WorkingDay(T(9), T(19)), "a break after closing is moot");
        Nine19.Clip(new WorkingDay(T(8), T(17), T(8, 30), T(9, 30)))!.Should().Be(new WorkingDay(T(9), T(17), T(9), T(9, 30)));
    }
}
