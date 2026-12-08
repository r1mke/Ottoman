using Microsoft.EntityFrameworkCore;
using Ottoman.Application.Catalog;
using Ottoman.Application.Common;
using Ottoman.Application.Images;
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
        var of = await CategoriesOfAsync(rows.Select(r => r.Id), ct);
        return rows.Select(s => ToDto(s, of)).ToList();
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
        var of = await CategoriesOfAsync(rows.Select(r => r.Id), ct);
        return new PagedResult<ServiceDto>(rows.Select(s => ToDto(s, of)).ToList(), total);
    }

    public async Task<Result<ServiceDto>> GetAsync(int id, CancellationToken ct)
    {
        var s = await db.Services.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return s is null ? Result<ServiceDto>.NotFound() : Result<ServiceDto>.Ok(ToDto(s, await CategoriesOfAsync([s.Id], ct)));
    }

    public async Task<Result<ServiceDto>> CreateAsync(ServiceUpsertRequest r, CancellationToken ct)
    {
        var name = r.Name.Trim();
        if (await db.Services.AnyAsync(s => s.Name == name, ct))
            return Result<ServiceDto>.Conflict("Usluga s tim nazivom već postoji.");

        if (await UnknownCategoryAsync(r.CategoryIds, ct)) return Result<ServiceDto>.Invalid(NoSuchCategory);

        var s = new Service
        {
            Name = name,
            Description = r.Description?.Trim(),
            Price = r.Price,
            DurationMinutes = r.DurationMinutes,
            IsActive = r.IsActive,
            Categories = (r.CategoryIds ?? []).Distinct().Select(id => new ServiceCategoryLink { CategoryId = id }).ToList(),
        };
        db.Services.Add(s);
        await db.SaveChangesAsync(ct);
        return Result<ServiceDto>.Ok(ToDto(s, await CategoriesOfAsync([s.Id], ct)));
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
        if (r.CategoryIds is { } wanted)
        {
            if (await UnknownCategoryAsync(wanted, ct)) return Result<ServiceDto>.Invalid(NoSuchCategory);
            var current = await db.ServiceCategoryLinks.Where(x => x.ServiceId == id).ToListAsync(ct);
            db.ServiceCategoryLinks.RemoveRange(current.Where(x => !wanted.Contains(x.CategoryId)));
            db.ServiceCategoryLinks.AddRange(wanted.Distinct().Where(c => current.All(x => x.CategoryId != c))
                .Select(c => new ServiceCategoryLink { ServiceId = id, CategoryId = c }));
        }
        await db.SaveChangesAsync(ct);
        return Result<ServiceDto>.Ok(ToDto(s, await CategoriesOfAsync([s.Id], ct)));
    }

    public async Task<Result<bool>> DeactivateAsync(int id, CancellationToken ct)
    {
        var s = await db.Services.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (s is null) return Result<bool>.NotFound();
        s.IsActive = false;
        await db.SaveChangesAsync(ct);
        return Result<bool>.Ok(true);
    }

    private const string NoSuchCategory = "Jedna od odabranih kategorija ne postoji.";

    private async Task<bool> UnknownCategoryAsync(IReadOnlyList<int>? ids, CancellationToken ct) =>
        ids is not null && ids.Distinct().Count() != await db.ServiceCategories.CountAsync(c => ids.Contains(c.Id), ct);

    private ServiceDto ToDto(Service s, IReadOnlyDictionary<int, IReadOnlyList<int>> categories) =>
        new(s.Id, s.Name, s.Description, s.Price, s.DurationMinutes, images.Url(s.ImageKey), s.IsActive,
            categories.TryGetValue(s.Id, out var of) ? of : []);

    private async Task<Dictionary<int, IReadOnlyList<int>>> CategoriesOfAsync(IEnumerable<int> ids, CancellationToken ct)
    {
        var wanted = ids.ToList();
        var rows = await db.ServiceCategoryLinks.AsNoTracking().Where(x => wanted.Contains(x.ServiceId)).ToListAsync(ct);
        return rows.GroupBy(x => x.ServiceId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<int>)g.Select(x => x.CategoryId).OrderBy(x => x).ToList());
    }
}
