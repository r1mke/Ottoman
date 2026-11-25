namespace Ottoman.Domain.Scheduling;

/// <summary>An appointment in salon-local wall-clock time.</summary>
public readonly record struct LocalAppointment(int Id, DateTime LocalStart, DateTime LocalEnd);

/// <summary>
/// Pure check whether booked appointments still fit a barber's weekly hours. Used before the admin saves new working
/// hours, so a shortened shift cannot leave a confirmed appointment in time the barber no longer works.
/// </summary>
public static class ScheduleFit
{
    /// <summary>Whether [<paramref name="localStart"/>, <paramref name="localEnd"/>) lies inside the working day and
    /// does not touch its break. No working day (a day off) fits nothing.</summary>
    public static bool Fits(DateTime localStart, DateTime localEnd, WorkingDay? day)
    {
        if (day is null) return false;
        if (localEnd.Date != localStart.Date) return false; // a shift never runs past midnight
        var start = TimeOnly.FromDateTime(localStart);
        var end = TimeOnly.FromDateTime(localEnd);
        if (start < day.Start || end > day.End) return false;
        return !(day.BreakStart is { } bs && day.BreakEnd is { } be && start < be && end > bs);
    }

    /// <summary>The ids of the appointments that the new weekly hours (one working day per weekday at most) no longer cover.</summary>
    public static IReadOnlyList<int> Misfits(IEnumerable<LocalAppointment> appointments, IReadOnlyDictionary<DayOfWeek, WorkingDay> week) =>
        appointments
            .Where(a => !Fits(a.LocalStart, a.LocalEnd, week.GetValueOrDefault(a.LocalStart.DayOfWeek)))
            .Select(a => a.Id)
            .ToList();
}
