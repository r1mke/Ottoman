namespace Ottoman.Domain.Reservations;

public static class SlotGrid
{
    /// <summary>
    /// The booking steps an appointment occupies: one entry per step from <paramref name="startUtc"/>
    /// (inclusive) up to its end (exclusive). These become <c>ReservationSlot</c> rows whose unique
    /// index makes the database reject overlapping bookings.
    /// </summary>
    public static IReadOnlyList<DateTime> Occupied(DateTime startUtc, int durationMinutes, int stepMinutes)
    {
        if (durationMinutes <= 0 || stepMinutes <= 0)
            throw new ArgumentOutOfRangeException(nameof(durationMinutes), "Duration and step must be positive.");
        if (durationMinutes % stepMinutes != 0)
            throw new ArgumentException($"Duration {durationMinutes} is not a multiple of the {stepMinutes}-minute step.");

        var slots = new List<DateTime>(durationMinutes / stepMinutes);
        for (var offset = 0; offset < durationMinutes; offset += stepMinutes)
            slots.Add(DateTime.SpecifyKind(startUtc.AddMinutes(offset), DateTimeKind.Utc));
        return slots;
    }

    /// <summary>
    /// The steps a no-show gives back: those that have not started yet. Availability already ignores no-shows, so the
    /// rest of the time is offered to other clients; releasing exactly those steps lets the database accept such a
    /// booking (the unique step index would refuse it otherwise). Steps already under way or past stay with the record,
    /// which keeps its NoShow status as history.
    /// </summary>
    public static IReadOnlyList<DateTime> ToRelease(IEnumerable<DateTime> occupiedSteps, DateTime nowUtc) =>
        occupiedSteps.Where(step => step >= nowUtc).ToList();
}
