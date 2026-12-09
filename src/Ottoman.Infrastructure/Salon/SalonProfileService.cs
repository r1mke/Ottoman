using Microsoft.EntityFrameworkCore;
using Ottoman.Application.Common;
using Ottoman.Application.Salon;
using Ottoman.Domain.Entities;
using Ottoman.Domain.Scheduling;
using Ottoman.Infrastructure.Images;
using Ottoman.Infrastructure.Persistence;

namespace Ottoman.Infrastructure.Salon;

public class SalonProfileService(OttomanDbContext db, ImageUrlBuilder images) : ISalonProfileService
{
    public async Task<SalonProfileDto> GetAsync(CancellationToken ct)
    {
        var s = await db.SalonSettings.AsNoTracking().SingleAsync(ct);
        var hours = await db.SalonOpeningHours.AsNoTracking().ToListAsync(ct);
        return ToDto(s, hours);
    }

    public async Task<Result<SalonProfileDto>> UpdateAsync(UpdateSalonProfileRequest r, CancellationToken ct)
    {
        if (await BarbersOutsideAsync(r.Hours, ct) is { } problem) return Result<SalonProfileDto>.Invalid(problem);
        var s = await db.SalonSettings.SingleAsync(ct);
        s.Name = r.Name.Trim();
        s.Description = Blank(r.Description);
        s.Address = Blank(r.Address);
        s.Phone = Blank(r.Phone);
        s.MapsUrl = Blank(r.MapsUrl);
        s.InstagramUrl = Blank(r.InstagramUrl);
        s.FacebookUrl = Blank(r.FacebookUrl);
        if (r.AutoConfirmReservations is { } auto) s.AutoConfirmReservations = auto;
        s.Latitude = r.Latitude;
        s.Longitude = r.Longitude;
        // Pasting a Google Maps link is enough: the pin comes out of the link unless coordinates were typed.
        if (s.Latitude is null && s.MapsUrl is not null
            && MapsLink.TryExtractCoordinates(s.MapsUrl, out var lat, out var lng))
        {
            s.Latitude = lat;
            s.Longitude = lng;
        }

        var hours = await db.SalonOpeningHours.ToListAsync(ct);
        foreach (var day in r.Hours)
        {
            var row = hours.FirstOrDefault(h => (int)h.Day == day.Day);
            if (row is null)
            {
                row = new SalonOpeningHours { Day = (DayOfWeek)day.Day };
                db.SalonOpeningHours.Add(row);
                hours.Add(row);
            }
            row.OpenMinutes = day.OpenMinutes;
            row.CloseMinutes = day.CloseMinutes;
        }
        await db.SaveChangesAsync(ct);
        return Result<SalonProfileDto>.Ok(ToDto(s, hours));
    }

    /// <summary>
    /// A barber works inside the salon's opening time (the barber's own hours are checked against it). Narrowing or closing a
    /// day would strand barbers, and with them their bookings, so it is refused until their hours are changed first.
    /// </summary>
    private async Task<string?> BarbersOutsideAsync(IReadOnlyList<OpeningHoursDto> hours, CancellationToken ct)
    {
        var rows = await db.WorkingHours.AsNoTracking()
            .Where(w => db.EmployeeProfiles.Any(p => p.UserId == w.EmployeeId && p.IsActive && p.DeletedAtUtc == null))
            .Join(db.Users, w => w.EmployeeId, u => u.Id, (w, u) => new { w.DayOfWeek, w.Start, w.End, u.FirstName, u.LastName })
            .ToListAsync(ct);
        var found = new List<string>();
        foreach (var w in rows.OrderBy(x => x.FirstName).ThenBy(x => x.LastName))
        {
            var day = hours.FirstOrDefault(h => h.Day == (int)w.DayOfWeek);
            if (day is null) continue;
            var window = OpeningWindow.FromMinutes(day.OpenMinutes, day.CloseMinutes);
            if (window is null || !window.Value.Contains(new WorkingDay(w.Start, w.End)))
                found.Add($"{w.FirstName} {w.LastName} ({OpeningWindow.DayName(w.DayOfWeek)})".Trim());
        }
        if (found.Count == 0) return null;
        const int shown = 5;
        var more = found.Count > shown ? $" i još {found.Count - shown}" : "";
        return "Novo radno vrijeme salona ne pokriva radno vrijeme frizera: " + string.Join("; ", found.Take(shown)) + more +
               ". Prvo promijenite njihovo radno vrijeme.";
    }

    private static string? Blank(string? v) => string.IsNullOrWhiteSpace(v) ? null : v.Trim();

    private SalonProfileDto ToDto(SalonSettings s, List<SalonOpeningHours> hours) => new(
        s.Name, s.Description, s.Address, s.Phone, s.MapsUrl, images.Url(s.LogoKey),
        s.Latitude, s.Longitude,
        // Monday first, the way people read a week; the day number stays 0 = Sunday.
        Enumerable.Range(1, 7).Select(i => i % 7)
            .Select(d => hours.FirstOrDefault(h => (int)h.Day == d) is { } h
                ? new OpeningHoursDto(d, h.OpenMinutes, h.CloseMinutes)
                : new OpeningHoursDto(d, null, null)).ToList(),
        s.InstagramUrl, s.FacebookUrl, s.AutoConfirmReservations);
}
