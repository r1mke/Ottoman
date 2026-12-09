using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Ottoman.Application.Accounts;
using Ottoman.Application.Common;
using Ottoman.Application.Employees;
using Ottoman.Application.Images;
using Ottoman.Contracts;
using Ottoman.Domain;
using Ottoman.Domain.Entities;
using Ottoman.Domain.Scheduling;
using Ottoman.Infrastructure.Identity;
using Ottoman.Infrastructure.Images;
using Ottoman.Infrastructure.Persistence;

namespace Ottoman.Infrastructure.Employees;

public class EmployeeManagement(
    OttomanDbContext db, UserManager<AppUser> users, TimeProvider clock, ImageUrlBuilder images, IEmployeeTitles titles,
    IOutbox outbox, Ottoman.Application.Auth.IAccessGate gate) : IEmployeeService
{
    /// <summary>Barbers that were not deleted: a deleted one is "not found" for every change.</summary>
    private IQueryable<EmployeeProfile> Existing => db.EmployeeProfiles.Where(p => p.DeletedAtUtc == null);

    // ------------------------------------------------------------------ read

    public async Task<IReadOnlyList<EmployeeDto>> ListAsync(bool includeInactive, bool includePrivate, CancellationToken ct)
    {
        var rows = await LoadAsync(p => includeInactive || p.IsActive, ct);
        return rows.Select(x => ToDto(x.Profile, x.User, includePrivate)).ToList();
    }

    public async Task<PagedResult<EmployeeDto>> PageAsync(
        bool includeInactive, bool includePrivate, string? search, PageQuery page, CancellationToken ct)
    {
        var query =
            from p in db.EmployeeProfiles.AsNoTracking()
            join u in db.Users.AsNoTracking() on p.UserId equals u.Id
            where p.DeletedAtUtc == null && (includeInactive || p.IsActive)
            select new { Profile = p, User = u, TitleName = p.Title.Name };
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            // Contact details are searched only by those who may see them (admins).
            query = query.Where(x => (x.User.FirstName + " " + x.User.LastName).Contains(term) || x.TitleName.Contains(term)
                || (includePrivate && x.User.Email!.Contains(term)));
        }

        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(x => x.User.FirstName).ThenBy(x => x.User.LastName).ThenBy(x => x.User.Id)
            .Skip(page.Skip).Take(page.SafePageSize).ToListAsync(ct);

        // One more query for the service ids of just these barbers, not one per barber.
        var ids = rows.Select(x => x.Profile.UserId).ToList();
        var services = await db.EmployeeServices.AsNoTracking().Where(s => ids.Contains(s.EmployeeId))
            .Select(s => new { s.EmployeeId, s.ServiceId }).ToListAsync(ct);
        var byEmployee = services.ToLookup(s => s.EmployeeId, s => s.ServiceId);

        var cityNames = await CityNamesAsync(rows.Select(x => x.User.CityId), ct);

        var items = rows.Select(x => new EmployeeDto(
            x.Profile.UserId, x.User.FirstName, x.User.LastName, x.User.FullName, x.TitleName, x.Profile.Bio,
            images.AvatarUrl(x.Profile.PhotoKey, x.Profile.PhotoZoom), x.Profile.IsActive, byEmployee[x.Profile.UserId].OrderBy(s => s).ToList(),
            includePrivate ? x.User.Email : null, includePrivate ? x.User.PhoneNumber : null,
            x.Profile.Gender?.ToString(), x.Profile.PhotoZoom, x.Profile.TitleId, LockedUntil(x.User, includePrivate),
            includePrivate ? x.User.Address : null, includePrivate ? x.User.CityId : null,
            includePrivate ? cityNames.GetValueOrDefault(x.User.CityId) : null)).ToList();
        return new PagedResult<EmployeeDto>(items, total);
    }

    public async Task<Result<EmployeeDto>> GetAsync(string id, bool includePrivate, CancellationToken ct)
    {
        var rows = await LoadAsync(p => p.UserId == id && (includePrivate || p.IsActive), ct);
        return rows.Count == 0
            ? Result<EmployeeDto>.NotFound()
            : Result<EmployeeDto>.Ok(ToDto(rows[0].Profile, rows[0].User, includePrivate,
                includePrivate ? (await CityNamesAsync([rows[0].User.CityId], ct)).GetValueOrDefault(rows[0].User.CityId) : null));
    }

    private async Task<List<(EmployeeProfile Profile, AppUser User)>> LoadAsync(
        System.Linq.Expressions.Expression<Func<EmployeeProfile, bool>> filter, CancellationToken ct)
    {
        var profiles = await db.EmployeeProfiles.AsNoTracking().Include(p => p.Services).Include(p => p.Title)
            .Where(p => p.DeletedAtUtc == null).Where(filter).ToListAsync(ct);
        var ids = profiles.Select(p => p.UserId).ToList();
        var byId = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, ct);
        return profiles
            .Where(p => byId.ContainsKey(p.UserId))
            .Select(p => (p, byId[p.UserId]))
            .OrderBy(x => x.Item2.FirstName).ThenBy(x => x.Item2.LastName)
            .ToList();
    }

    private async Task<Dictionary<int, string>> CityNamesAsync(IEnumerable<int> ids, CancellationToken ct)
    {
        var wanted = ids.Distinct().ToList();
        return await db.Cities.AsNoTracking().Where(c => wanted.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Name, ct);
    }

    private EmployeeDto ToDto(EmployeeProfile p, AppUser u, bool includePrivate, string? cityName = null) => new(
        p.UserId, u.FirstName, u.LastName, u.FullName, p.Title.Name, p.Bio, images.AvatarUrl(p.PhotoKey, p.PhotoZoom), p.IsActive,
        p.Services.Select(s => s.ServiceId).OrderBy(x => x).ToList(),
        includePrivate ? u.Email : null,
        includePrivate ? u.PhoneNumber : null,
        p.Gender?.ToString(),
        p.PhotoZoom,
        p.TitleId,
        LockedUntil(u, includePrivate),
        includePrivate ? u.Address : null,
        includePrivate ? u.CityId : null,
        includePrivate ? cityName : null);

    /// <summary>Only the admin sees whether a barber is locked out of signing in.</summary>
    private DateTime? LockedUntil(AppUser u, bool includePrivate) =>
        includePrivate ? AccountLock.LockedUntil(u.LockoutEnabled, u.LockoutEnd, clock.GetUtcNow().UtcDateTime) : null;

    // ----------------------------------------------------------------- write

    public async Task<Result<EmployeeDto>> CreateAsync(CreateEmployeeRequest r, CancellationToken ct)
    {
        var email = Ottoman.Application.Auth.EmailAddresses.Normalize(r.Email);
        if (await users.FindByEmailAsync(email) is not null)
            return Result<EmployeeDto>.Conflict("Račun s tom email adresom već postoji.");

        var serviceIds = r.ServiceIds?.Distinct().ToList() ?? [];
        if (!await ServicesExist(serviceIds, ct))
            return Result<EmployeeDto>.Invalid("Jedna ili više odabranih usluga ne postoji.");
        if (!await db.Cities.AnyAsync(c => c.Id == r.CityId, ct)) return Result<EmployeeDto>.Invalid(Ottoman.Application.Auth.PhoneRules.UnknownCity);

        var user = new AppUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            FirstName = r.FirstName.Trim(),
            LastName = r.LastName.Trim(),
            PhoneNumber = r.Phone!.Trim(),
            Address = r.Address!.Trim(),
            CityId = r.CityId!.Value,
            RegisteredAtUtc = clock.GetUtcNow().UtcDateTime,
        };

        // The title must already be on the list (it is managed on its own); an unknown one is refused, not added.
        if (await titles.FindAsync(r.TitleId, r.Title, ct) is not { } titleId)
            return Result<EmployeeDto>.Invalid(EmployeeTitleChoice.Unknown);
        string? failure = null;
        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            var created = await users.CreateAsync(user, r.Password);
            if (!created.Succeeded)
            {
                failure = string.Join(" ", created.Errors.Select(e => e.Description));
                return;
            }
            await users.AddToRoleAsync(user, Roles.Employee);
            db.EmployeeProfiles.Add(new EmployeeProfile
            {
                UserId = user.Id,
                TitleId = titleId,
                Gender = GenderNames.Parse(r.Gender),
                Bio = r.Bio?.Trim(),
                Services = serviceIds.Select(id => new EmployeeService { EmployeeId = user.Id, ServiceId = id }).ToList(),
            });
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        });

        if (failure is not null) return Result<EmployeeDto>.Invalid(failure);
        return await GetAsync(user.Id, true, ct);
    }

    public async Task<ScheduleChangeOutcome<EmployeeDto>> UpdateAsync(string id, UpdateEmployeeRequest r, CancellationToken ct)
    {
        if (!await Existing.AnyAsync(p => p.UserId == id, ct)) return ScheduleChangeOutcome<EmployeeDto>.Of(Result<EmployeeDto>.NotFound());
        if (await titles.FindAsync(r.TitleId, r.Title, ct) is not { } titleId)
            return ScheduleChangeOutcome<EmployeeDto>.Of(Result<EmployeeDto>.Invalid(EmployeeTitleChoice.Unknown));
        var profile = await Existing.FirstOrDefaultAsync(p => p.UserId == id, ct);
        var user = await users.FindByIdAsync(id);
        if (profile is null || user is null) return ScheduleChangeOutcome<EmployeeDto>.Of(Result<EmployeeDto>.NotFound());

        var email = r.Email is null ? null : Ottoman.Application.Auth.EmailAddresses.Normalize(r.Email);
        var emailChanged = email is not null && !string.Equals(email, user.Email, StringComparison.OrdinalIgnoreCase);
        if (emailChanged && await users.FindByEmailAsync(email!) is { } other && other.Id != id)
            return ScheduleChangeOutcome<EmployeeDto>.Of(Result<EmployeeDto>.Conflict("Račun s tom email adresom već postoji."));

        if (r.CityId is { } cityId && !await db.Cities.AnyAsync(c => c.Id == cityId, ct))
            return ScheduleChangeOutcome<EmployeeDto>.Of(Result<EmployeeDto>.Invalid(Ottoman.Application.Auth.PhoneRules.UnknownCity));

        // Deactivating hides the barber from booking; their future bookings would be left with nobody to do them.
        if (profile.IsActive && !r.IsActive)
        {
            var clashes = (await FutureBookingsAsync(id, ct)).Select(b => b.Dto).ToList();
            if (clashes.Count > 0)
                return new ScheduleChangeOutcome<EmployeeDto>(
                    Result<EmployeeDto>.Conflict(ScheduleClashes.Message(clashes, deactivating: true)), clashes);
        }

        if (emailChanged)
        {
            outbox.Enqueue(new Ottoman.Contracts.EmailChanged(
                id, $"{r.FirstName.Trim()} {r.LastName.Trim()}", user.Email!, email!));
            // The user name follows the address only when it was the address; a separate user name stays.
            if (string.Equals(user.UserName, user.Email, StringComparison.OrdinalIgnoreCase)) user.UserName = email;
            user.Email = email;
        }
        user.FirstName = r.FirstName.Trim();
        user.LastName = r.LastName.Trim();
        if (r.Phone is not null) user.PhoneNumber = r.Phone.Trim();
        if (r.Address is not null) user.Address = r.Address.Trim();
        if (r.CityId is { } city) user.CityId = city;
        profile.TitleId = titleId;
        if (r.Gender is not null) profile.Gender = GenderNames.Parse(r.Gender);
        if (r.PhotoZoom is { } zoom) profile.PhotoZoom = zoom;
        profile.Bio = r.Bio?.Trim();
        profile.IsActive = r.IsActive;

        var updated = await users.UpdateAsync(user);
        if (!updated.Succeeded)
            return ScheduleChangeOutcome<EmployeeDto>.Of(
                Result<EmployeeDto>.Invalid(string.Join(" ", updated.Errors.Select(e => e.Description))));
        await db.SaveChangesAsync(ct);
        // A password reset link already sent to the old address must stop working.
        if (emailChanged) await users.UpdateSecurityStampAsync(user);
        if (!r.IsActive)
        {
            // A deactivated barber may not sign in: end the sessions that are open now.
            var now = clock.GetUtcNow().UtcDateTime;
            await db.RefreshTokens.Where(t => t.UserId == id && t.RevokedUtc == null)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedUtc, now), ct);
        }
        gate.Invalidate(id);
        return ScheduleChangeOutcome<EmployeeDto>.Of(await GetAsync(id, true, ct));
    }

    public async Task<ScheduleChangeOutcome<bool>> DeleteAsync(string id, CancellationToken ct)
    {
        var profile = await Existing.FirstOrDefaultAsync(p => p.UserId == id, ct);
        var user = await users.FindByIdAsync(id);
        if (profile is null || user is null) return ScheduleChangeOutcome<bool>.Of(Result<bool>.NotFound());

        var clashes = (await FutureBookingsAsync(id, ct)).Select(b => b.Dto).ToList();
        if (clashes.Count > 0)
            return new ScheduleChangeOutcome<bool>(
                Result<bool>.Conflict(ScheduleClashes.Message(clashes, deactivating: true)), clashes);

        var now = clock.GetUtcNow().UtcDateTime;
        profile.IsActive = false;
        profile.DeletedAtUtc = now;
        profile.DeletedEmail = user.Email;
        // The address and user name become free, so the same person can register again (as a client, or be added as a
        // new barber). The old account keeps the history but has nothing left to sign in with.
        var placeholder = $"obrisan-{user.Id}{DeletedAccount.EmailDomain}";
        user.Email = placeholder;
        user.UserName = placeholder;
        user.PasswordHash = null;
        user.SecurityStamp = Guid.NewGuid().ToString(); // reset links already sent stop working
        // One save for the account and the profile together.
        var updated = await users.UpdateAsync(user);
        if (!updated.Succeeded)
            throw new InvalidOperationException(
                "Deleting the barber failed: " + string.Join("; ", updated.Errors.Select(e => e.Description)));

        // No open session survives, and their phone gets no more pushes.
        await db.RefreshTokens.Where(t => t.UserId == id && t.RevokedUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedUtc, now), ct);
        await db.DeviceTokens.Where(d => d.UserId == id).ExecuteDeleteAsync(ct);
        gate.Invalidate(id);
        return ScheduleChangeOutcome<bool>.Of(Result<bool>.Ok(true));
    }

    public async Task<Result<bool>> UpdateOwnProfileAsync(string userId, UpdateOwnEmployeeProfileRequest r, CancellationToken ct)
    {
        var bio = string.IsNullOrWhiteSpace(r.Bio) ? null : r.Bio.Trim();
        var profile = await db.EmployeeProfiles.FirstOrDefaultAsync(p => p.UserId == userId, ct);
        if (profile is not null)
        {
            if (r.Gender is not null) profile.Gender = GenderNames.Parse(r.Gender);
            if (r.PhotoZoom is { } zoom) profile.PhotoZoom = zoom;
            profile.Bio = bio;
        }
        else
        {
            // No barber profile: the admin's gender and bio live on the account (the route is staff only).
            var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
            if (user is null) return Result<bool>.NotFound("Profil nije pronađen.");
            if (r.Gender is not null) user.Gender = GenderNames.Parse(r.Gender);
            user.Bio = bio;
        }

        await db.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }

    public async Task<Result<EmployeeDto>> SetServicesAsync(string id, IReadOnlyList<int> serviceIds, CancellationToken ct)
    {
        var profile = await Existing.Include(p => p.Services).FirstOrDefaultAsync(p => p.UserId == id, ct);
        if (profile is null) return Result<EmployeeDto>.NotFound();

        var wanted = serviceIds.Distinct().ToList();
        if (!await ServicesExist(wanted, ct))
            return Result<EmployeeDto>.Invalid("Jedna ili više odabranih usluga ne postoji.");

        // The booking keeps its own snapshot, but a future one for a service the barber no longer does could not be moved
        // or kept sensibly: the admin deals with those first (each client is told then).
        var dropped = profile.Services.Where(s => !wanted.Contains(s.ServiceId)).Select(s => s.ServiceId).ToList();
        if (dropped.Count > 0)
        {
            var now = clock.GetUtcNow().UtcDateTime;
            var stranded = await db.ReservationItems.AsNoTracking()
                .Where(i => dropped.Contains(i.ServiceId))
                .Join(db.Reservations, i => i.ReservationId, x => x.Id, (i, x) => new { i.ServiceName, x })
                .Where(j => j.x.EmployeeId == id && j.x.StartUtc > now
                            && (j.x.Status == ReservationStatus.Pending || j.x.Status == ReservationStatus.Confirmed))
                .Select(j => new { j.ServiceName, j.x.Id })
                .ToListAsync(ct);
            if (stranded.Count > 0)
            {
                var names = string.Join(", ", stranded.Select(x => x.ServiceName).Distinct().Take(5));
                var count = stranded.Select(x => x.Id).Distinct().Count();
                return Result<EmployeeDto>.Conflict(
                    $"Uposlenik ima buduće rezervacije ({count}) za usluge koje uklanjate ({names}). " +
                    "Pomjerite ili otkažite te termine (klijenti dobijaju obavijest), pa sačuvajte promjenu ponovo.");
            }
        }

        profile.Services.RemoveAll(s => !wanted.Contains(s.ServiceId));
        foreach (var sid in wanted.Where(w => profile.Services.All(s => s.ServiceId != w)))
            profile.Services.Add(new EmployeeService { EmployeeId = id, ServiceId = sid });

        await db.SaveChangesAsync(ct);
        return await GetAsync(id, true, ct);
    }

    private async Task<bool> ServicesExist(List<int> ids, CancellationToken ct) =>
        ids.Count == 0 || await db.Services.CountAsync(s => ids.Contains(s.Id), ct) == ids.Count;

    // ---------------------------------------------------------- working hours

    public async Task<Result<IReadOnlyList<WorkingHoursDto>>> GetWorkingHoursAsync(string id, CancellationToken ct)
    {
        if (!await Existing.AnyAsync(p => p.UserId == id, ct))
            return Result<IReadOnlyList<WorkingHoursDto>>.NotFound();

        var rows = await db.WorkingHours.AsNoTracking().Where(w => w.EmployeeId == id).OrderBy(w => w.DayOfWeek).ToListAsync(ct);
        return Result<IReadOnlyList<WorkingHoursDto>>.Ok(rows.Select(ToDto).ToList());
    }

    public async Task<ScheduleChangeOutcome<IReadOnlyList<WorkingHoursDto>>> SetWorkingHoursAsync(
        string id, SetWorkingHoursRequest request, CancellationToken ct)
    {
        var profile = await Existing.Include(p => p.WorkingHours).FirstOrDefaultAsync(p => p.UserId == id, ct);
        if (profile is null) return ScheduleChangeOutcome<IReadOnlyList<WorkingHoursDto>>.Of(Result<IReadOnlyList<WorkingHoursDto>>.NotFound());

        // Replaces the whole week: days that are absent from the request are days off.
        var week = new Dictionary<DayOfWeek, WorkingDay>();
        foreach (var d in request.Days)
        {
            HhMm.TryParse(d.Start, out var start);
            HhMm.TryParse(d.End, out var end);
            TimeOnly? bs = HhMm.TryParse(d.BreakStart, out var b1) ? b1 : null;
            TimeOnly? be = HhMm.TryParse(d.BreakEnd, out var b2) ? b2 : null;
            week[d.DayOfWeek] = new WorkingDay(start, end, bs, be);
        }

        // A barber cannot work while the salon is closed: every day must lie inside the salon's opening time.
        var opening = await db.SalonOpeningHours.AsNoTracking().ToListAsync(ct);
        foreach (var (day, w) in week)
        {
            var row = opening.FirstOrDefault(h => h.Day == day);
            var window = OpeningWindow.FromMinutes(row?.OpenMinutes, row?.CloseMinutes);
            var name = OpeningWindow.DayName(day);
            if (window is null)
                return ScheduleChangeOutcome<IReadOnlyList<WorkingHoursDto>>.Of(
                    Result<IReadOnlyList<WorkingHoursDto>>.Invalid($"Salon ne radi ({name}). Frizer ne može imati radno vrijeme tog dana."));
            if (!window.Value.Contains(w))
                return ScheduleChangeOutcome<IReadOnlyList<WorkingHoursDto>>.Of(
                    Result<IReadOnlyList<WorkingHoursDto>>.Invalid(
                        $"Radno vrijeme frizera ({name}) mora biti unutar radnog vremena salona ({window.Value})."));
        }

        // Before anything is saved: future bookings the new week no longer covers are listed, not silently stranded.
        var future = await FutureBookingsAsync(id, ct);
        var misfits = ScheduleFit.Misfits(future.Select(b => b.Local), week).ToHashSet();
        var clashes = future.Where(b => misfits.Contains(b.Local.Id)).Select(b => b.Dto).ToList();
        if (clashes.Count > 0)
            return new ScheduleChangeOutcome<IReadOnlyList<WorkingHoursDto>>(
                Result<IReadOnlyList<WorkingHoursDto>>.Conflict(ScheduleClashes.Message(clashes, deactivating: false)), clashes);

        profile.WorkingHours.Clear();
        foreach (var (day, w) in week)
            profile.WorkingHours.Add(new WorkingHours
            {
                EmployeeId = id,
                DayOfWeek = day,
                Start = w.Start,
                End = w.End,
                BreakStart = w.BreakStart,
                BreakEnd = w.BreakEnd,
            });
        await db.SaveChangesAsync(ct);
        return ScheduleChangeOutcome<IReadOnlyList<WorkingHoursDto>>.Of(await GetWorkingHoursAsync(id, ct));
    }

    private sealed record FutureBooking(LocalAppointment Local, TimeOffClashDto Dto);

    /// <summary>The barber's pending or confirmed bookings that have not started yet, in salon-local time.</summary>
    private async Task<IReadOnlyList<FutureBooking>> FutureBookingsAsync(string employeeId, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var rows = await db.Reservations.AsNoTracking()
            .Where(x => x.EmployeeId == employeeId && x.StartUtc > now
                        && (x.Status == ReservationStatus.Pending || x.Status == ReservationStatus.Confirmed))
            .OrderBy(x => x.StartUtc)
            .Join(db.Users, x => x.ClientId, u => u.Id,
                (x, u) => new { x.Id, x.StartUtc, x.EndUtc, u.FirstName, u.LastName })
            .ToListAsync(ct);
        if (rows.Count == 0) return [];

        var zoneId = await db.SalonSettings.AsNoTracking().Select(s => s.TimeZoneId).FirstAsync(ct);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        return rows.Select(x =>
        {
            var start = LocalTime.ToLocal(x.StartUtc, zone);
            return new FutureBooking(
                new LocalAppointment(x.Id, start, LocalTime.ToLocal(x.EndUtc, zone)),
                new TimeOffClashDto(x.Id, $"{x.FirstName} {x.LastName}".Trim(),
                    DateTime.SpecifyKind(x.StartUtc, DateTimeKind.Utc), DateTime.SpecifyKind(x.EndUtc, DateTimeKind.Utc),
                    start.ToString("dd.MM.yyyy. HH:mm", System.Globalization.CultureInfo.InvariantCulture)));
        }).ToList();
    }

    private static WorkingHoursDto ToDto(WorkingHours w) => new(
        w.DayOfWeek, HhMm.Format(w.Start), HhMm.Format(w.End),
        w.BreakStart is { } bs ? HhMm.Format(bs) : null,
        w.BreakEnd is { } be ? HhMm.Format(be) : null);

    // --------------------------------------------------------------- time off

    public async Task<Result<PagedResult<TimeOffDto>>> PageTimeOffAsync(string id, PageQuery page, CancellationToken ct)
    {
        if (!await Existing.AnyAsync(p => p.UserId == id, ct))
            return Result<PagedResult<TimeOffDto>>.NotFound();

        var now = clock.GetUtcNow().UtcDateTime;
        var query = db.TimeOff.AsNoTracking().Where(t => t.EmployeeId == id && t.EndUtc > now);
        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(t => t.StartUtc).ThenBy(t => t.Id).Skip(page.Skip).Take(page.SafePageSize).ToListAsync(ct);
        return Result<PagedResult<TimeOffDto>>.Ok(
            new PagedResult<TimeOffDto>(rows.Select(t => new TimeOffDto(t.Id, t.StartUtc, t.EndUtc, t.Reason)).ToList(), total));
    }

    public async Task<TimeOffOutcome> AddTimeOffAsync(string id, CreateTimeOffRequest r, CancellationToken ct)
    {
        if (!await Existing.AnyAsync(p => p.UserId == id, ct))
            return new TimeOffOutcome(Result<TimeOffDto>.NotFound(), []);

        var start = DateTime.SpecifyKind(r.StartUtc, DateTimeKind.Utc);
        var end = DateTime.SpecifyKind(r.EndUtc, DateTimeKind.Utc);
        // Time off that is already over blocks nothing and only clutters the list.
        if (end <= clock.GetUtcNow().UtcDateTime)
            return new TimeOffOutcome(Result<TimeOffDto>.Invalid("Odsustvo mora završiti u budućnosti."), []);
        var clashes = await ClashesAsync(id, start, end, ct);
        if (clashes.Count > 0 && !r.Force)
        {
            var listed = clashes.Select(c => c.Dto).ToList();
            return new TimeOffOutcome(Result<TimeOffDto>.Conflict(TimeOffClashes.Message(listed)), listed);
        }

        var t = new TimeOff { EmployeeId = id, StartUtc = start, EndUtc = end, Reason = r.Reason?.Trim() };
        db.TimeOff.Add(t);
        // Forced over bookings: they are cancelled (the held time is freed) and each client is asked to book again.
        // All of it, the notices included (outbox), is saved together with the time off.
        if (clashes.Count > 0)
        {
            var ids = clashes.Select(c => c.ReservationId).ToList();
            var now = clock.GetUtcNow().UtcDateTime;
            var bookings = await db.Reservations.Include(x => x.Slots).Where(x => ids.Contains(x.Id)).ToListAsync(ct);
            foreach (var b in bookings)
            {
                b.Status = ReservationStatus.Cancelled;
                b.CancelledAtUtc = now;
                b.CancelledBy = "Admin";
                b.CancelReason = "Frizer je odsutan u to vrijeme.";
                db.ReservationSlots.RemoveRange(b.Slots);
                outbox.Enqueue(new ReservationCancelledByTimeOff(b.Id, b.ClientId, id, b.StartUtc));
            }
        }
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new TimeOffOutcome(Result<TimeOffDto>.Conflict("Neka rezervacija je u međuvremenu promijenjena. Pokušajte ponovo."), []);
        }
        return new TimeOffOutcome(
            Result<TimeOffDto>.Ok(new TimeOffDto(t.Id, t.StartUtc, t.EndUtc, t.Reason)),
            clashes.Select(c => c.Dto).ToList());
    }

    private sealed record Clash(int ReservationId, string ClientId, DateTime StartUtc, TimeOffClashDto Dto);

    /// <summary>The barber's pending or confirmed bookings that overlap [start, end).</summary>
    private async Task<IReadOnlyList<Clash>> ClashesAsync(string employeeId, DateTime start, DateTime end, CancellationToken ct)
    {
        var rows = await db.Reservations.AsNoTracking()
            .Where(x => x.EmployeeId == employeeId
                        && (x.Status == ReservationStatus.Pending || x.Status == ReservationStatus.Confirmed)
                        && x.StartUtc < end && x.EndUtc > start)
            .OrderBy(x => x.StartUtc)
            .Join(db.Users, x => x.ClientId, u => u.Id,
                (x, u) => new { x.Id, x.ClientId, x.StartUtc, x.EndUtc, u.FirstName, u.LastName })
            .ToListAsync(ct);
        if (rows.Count == 0) return [];

        var zoneId = await db.SalonSettings.AsNoTracking().Select(s => s.TimeZoneId).FirstAsync(ct);
        var zone = TimeZoneInfo.FindSystemTimeZoneById(zoneId);
        return rows.Select(x => new Clash(x.Id, x.ClientId, x.StartUtc, new TimeOffClashDto(
            x.Id, $"{x.FirstName} {x.LastName}".Trim(), x.StartUtc, x.EndUtc,
            LocalTime.ToLocal(x.StartUtc, zone).ToString("dd.MM.yyyy. HH:mm", System.Globalization.CultureInfo.InvariantCulture))))
            .ToList();
    }

    public async Task<Result<bool>> RemoveTimeOffAsync(string id, int timeOffId, CancellationToken ct)
    {
        // Scoped by employee so one employee's id can never delete another's time off.
        var removed = await db.TimeOff.Where(t => t.Id == timeOffId && t.EmployeeId == id).ExecuteDeleteAsync(ct);
        return removed == 0 ? Result<bool>.NotFound() : Result<bool>.Ok(true);
    }
}
