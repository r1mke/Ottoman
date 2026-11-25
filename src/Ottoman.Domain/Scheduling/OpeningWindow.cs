namespace Ottoman.Domain.Scheduling;

/// <summary>
/// The salon's opening time for one weekday (local time). A barber cannot work, and nobody can book, outside it.
/// </summary>
public readonly record struct OpeningWindow(TimeOnly Open, TimeOnly Close)
{
    /// <summary>Builds the window from the stored minutes after midnight; null when the salon is closed that day.</summary>
    public static OpeningWindow? FromMinutes(int? open, int? close)
    {
        if (open is not { } o || close is not { } c || c <= o) return null;
        return new OpeningWindow(Minutes(o), Minutes(c));
    }

    // 24:00 cannot be a TimeOnly; the last representable minute is close enough for "until midnight".
    private static TimeOnly Minutes(int m) => m >= 24 * 60 ? new TimeOnly(23, 59) : new TimeOnly(m / 60, m % 60);

    /// <summary>True when the whole working day lies inside the opening time.</summary>
    public bool Contains(WorkingDay day) => day.Start >= Open && day.End <= Close;

    /// <summary>
    /// The part of the working day that falls inside the opening time, or null when none does. A break stays only
    /// if it is still inside what is left (a break outside opening time is simply moot).
    /// </summary>
    public WorkingDay? Clip(WorkingDay day)
    {
        var start = day.Start > Open ? day.Start : Open;
        var end = day.End < Close ? day.End : Close;
        if (end <= start) return null;
        TimeOnly? bs = day.BreakStart, be = day.BreakEnd;
        if (bs is { } s && be is { } e)
        {
            if (e <= start || s >= end) { bs = null; be = null; }
            else { bs = s < start ? start : s; be = e > end ? end : e; }
        }
        return new WorkingDay(start, end, bs, be);
    }

    /// <summary>The weekday as people say it in Bosnian, for messages.</summary>
    public static string DayName(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => "ponedjeljak",
        DayOfWeek.Tuesday => "utorak",
        DayOfWeek.Wednesday => "srijeda",
        DayOfWeek.Thursday => "četvrtak",
        DayOfWeek.Friday => "petak",
        DayOfWeek.Saturday => "subota",
        _ => "nedjelja",
    };

    public override string ToString() => $"{Open:HH\\:mm}–{Close:HH\\:mm}";
}
