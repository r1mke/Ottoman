using FluentAssertions;
using Ottoman.Domain.Scheduling;

namespace Ottoman.Domain.Tests;

public class ScheduleFitTests
{
    private static readonly WorkingDay Day = new(new TimeOnly(9, 0), new TimeOnly(17, 0), new TimeOnly(12, 0), new TimeOnly(12, 30));
    private static DateTime At(int h, int m = 0) => new(2030, 1, 7, h, m, 0); // a Monday

    [Theory]
    [InlineData(9, 0, 9, 30, true)]    // first slot of the day
    [InlineData(16, 30, 17, 0, true)]  // ends exactly when the shift ends
    [InlineData(8, 45, 9, 15, false)]  // starts before the shift
    [InlineData(16, 45, 17, 15, false)] // runs past the end
    [InlineData(11, 45, 12, 15, false)] // touches the break
    [InlineData(12, 30, 13, 0, true)]  // right after the break
    public void An_appointment_fits_only_inside_the_shift_and_outside_the_break(int sh, int sm, int eh, int em, bool fits) =>
        ScheduleFit.Fits(At(sh, sm), At(eh, em), Day).Should().Be(fits);

    [Fact]
    public void Nothing_fits_a_day_off() =>
        ScheduleFit.Fits(At(10), At(10, 30), null).Should().BeFalse();

    [Fact]
    public void A_shortened_shift_reports_exactly_the_appointments_it_no_longer_covers()
    {
        var week = new Dictionary<DayOfWeek, WorkingDay> { [DayOfWeek.Monday] = Day with { End = new TimeOnly(15, 0) } };
        var appointments = new[]
        {
            new LocalAppointment(1, At(10), At(10, 30)),
            new LocalAppointment(2, At(15, 30), At(16)),            // after the new end
            new LocalAppointment(3, At(10).AddDays(1), At(10, 30).AddDays(1)), // Tuesday is now a day off
        };
        ScheduleFit.Misfits(appointments, week).Should().Equal(2, 3);
    }
}
