using Microsoft.EntityFrameworkCore;
using Ottoman.Application.Catalog;
using Ottoman.Application.Common;
using Ottoman.Application.Images;
using Ottoman.Domain.Catalog;
using Ottoman.Domain.Entities;
using Ottoman.Infrastructure.Images;
using Ottoman.Infrastructure.Persistence;

namespace Ottoman.Infrastructure.Catalog;

public class ServiceCatalog(OttomanDbContext db, ImageUrlBuilder images) : IServiceCatalog
{
    public async Task<IReadOnlyList<ServiceDto>> ListAsync(string? employeeId, bool includeInactive, CancellationToken ct)
    {
        var query = db.Services.AsNoTracking().AsQueryable();
        if (!includeInactive) query = query.Where(s => s.IsActive);
        if (employeeId is not null)
            query = query.Where(s => db.EmployeeServices.Any(es => es.ServiceId == s.Id && es.EmployeeId == employeeId));

        var rows = await query.OrderBy(s => s.Name).ToListAsync(ct);
        var inc = await IncludesOfAsync(rows.Select(r => r.Id), ct);
        return rows.Select(s => ToDto(s, inc)).ToList();
    }

    public async Task<PagedResult<ServiceDto>> PageAsync(
        string? employeeId, bool includeInactive, string? search, PageQuery page, CancellationToken ct)
    {
        var query = db.Services.AsNoTracking().AsQueryable();
        if (!includeInactive) query = query.Where(s => s.IsActive);
        if (employeeId is not null)
            query = query.Where(s => db.EmployeeServices.Any(es => es.ServiceId == s.Id && es.EmployeeId == employeeId));
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(s => s.Name.Contains(term) || (s.Description != null && s.Description.Contains(term)));
        }

        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(s => s.Name).ThenBy(s => s.Id).Skip(page.Skip).Take(page.SafePageSize).ToListAsync(ct);
        var inc = await IncludesOfAsync(rows.Select(r => r.Id), ct);
        return new PagedResult<ServiceDto>(rows.Select(s => ToDto(s, inc)).ToList(), total);
    }

    public async Task<Result<ServiceDto>> GetAsync(int id, CancellationToken ct)
    {
        var s = await db.Services.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return s is null ? Result<ServiceDto>.NotFound() : Result<ServiceDto>.Ok(ToDto(s, await IncludesOfAsync([s.Id], ct)));
    }

    public async Task<Result<ServiceDto>> CreateAsync(ServiceUpsertRequest r, CancellationToken ct)
    {
        var name = r.Name.Trim();
        if (await db.Services.AnyAsync(s => s.Name == name, ct))
            return Result<ServiceDto>.Conflict("Usluga s tim nazivom već postoji.");

        // A new service cannot be contained by anything yet, so only the existence of what it contains can be wrong.
        if (r.IncludedServiceIds is { } wanted && wanted.Distinct().Count() != await db.Services.CountAsync(x => wanted.Contains(x.Id), ct))
            return Result<ServiceDto>.Invalid("Jedna od uključenih usluga ne postoji.");

        var s = new Service
        {
            Name = name,
            Description = r.Description?.Trim(),
            Price = r.Price,
            DurationMinutes = r.DurationMinutes,
            IsActive = r.IsActive,
        };
        db.Services.Add(s);
        await db.SaveChangesAsync(ct);
        if (r.IncludedServiceIds is { } included) await SetIncludesAsync(s.Id, included, ct);
        return Result<ServiceDto>.Ok(ToDto(s, await IncludesOfAsync([s.Id], ct)));
    }

    public async Task<Result<ServiceDto>> UpdateAsync(int id, ServiceUpsertRequest r, CancellationToken ct)
    {
        var s = await db.Services.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s is null) return Result<ServiceDto>.NotFound();

        var name = r.Name.Trim();
        if (await db.Services.AnyAsync(x => x.Id != id && x.Name == name, ct))
            return Result<ServiceDto>.Conflict("Usluga s tim nazivom već postoji.");

        // Price/duration changes affect new bookings only: reservations store their own snapshot.
        s.Name = name;
        s.Description = r.Description?.Trim();
        s.Price = r.Price;
        s.DurationMinutes = r.DurationMinutes;
        s.IsActive = r.IsActive;
        if (r.IncludedServiceIds is { } included && await SetIncludesAsync(s.Id, included, ct, save: false) is { } refused)
            return Result<ServiceDto>.Invalid(refused);
        await db.SaveChangesAsync(ct);
        return Result<ServiceDto>.Ok(ToDto(s, await IncludesOfAsync([s.Id], ct)));
    }

    public async Task<Result<bool>> DeactivateAsync(int id, CancellationToken ct)
    {
        var s = await db.Services.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s is null) return Result<bool>.NotFound();
        s.IsActive = false;
        await db.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }

    private ServiceDto ToDto(Service s, IReadOnlyDictionary<int, IReadOnlyList<int>> includes) =>
        new(s.Id, s.Name, s.Description, s.Price, s.DurationMinutes, images.Url(s.ImageKey), s.IsActive,
            includes.TryGetValue(s.Id, out var inside) ? inside : []);

    private async Task<Dictionary<int, IReadOnlyList<int>>> IncludesOfAsync(IEnumerable<int> ids, CancellationToken ct)
    {
        var wanted = ids.ToList();
        var rows = await db.ServiceIncludes.AsNoTracking().Where(i => wanted.Contains(i.ServiceId)).ToListAsync(ct);
        return rows.GroupBy(i => i.ServiceId).ToDictionary(g => g.Key, g => (IReadOnlyList<int>)g.Select(i => i.IncludedServiceId).OrderBy(x => x).ToList());
    }

    /// <summary>Replaces what a service contains. Returns the reason when the list is refused, otherwise null.</summary>
    private async Task<string?> SetIncludesAsync(int id, IReadOnlyList<int> wanted, CancellationToken ct, bool save = true)
    {
        var ids = wanted.Distinct().ToList();
        if (ids.Contains(id)) return "Usluga ne može sadržavati samu sebe.";
        if (ids.Count != await db.Services.CountAsync(x => ids.Contains(x.Id), ct)) return "Jedna od uključenih usluga ne postoji.";

        var all = await db.ServiceIncludes.AsNoTracking().Where(i => i.ServiceId != id).ToListAsync(ct);
        var map = all.GroupBy(i => i.ServiceId).ToDictionary(g => g.Key, g => (IReadOnlyList<int>)g.Select(i => i.IncludedServiceId).ToList());
        if (ServiceOverlap.WouldLoop(id, ids, map)) return "Usluge se ne mogu uključivati u krug: jedna od odabranih već sadrži ovu uslugu.";

        var current = await db.ServiceIncludes.Where(i => i.ServiceId == id).ToListAsync(ct);
        db.ServiceIncludes.RemoveRange(current.Where(c => !ids.Contains(c.IncludedServiceId)));
        foreach (var add in ids.Where(x => current.All(c => c.IncludedServiceId != x)))
            db.ServiceIncludes.Add(new ServiceInclude { ServiceId = id, IncludedServiceId = add });
        if (save) await db.SaveChangesAsync(ct);
        return null;
    }
}
