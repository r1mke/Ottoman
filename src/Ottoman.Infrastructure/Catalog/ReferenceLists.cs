using Microsoft.EntityFrameworkCore;
using Ottoman.Application.Catalog;
using Ottoman.Application.Common;
using Ottoman.Domain.Entities;
using Ottoman.Infrastructure.Persistence;

namespace Ottoman.Infrastructure.Catalog;

/// <summary>The messages of one reference list.</summary>
public record ReferenceMessages(string Duplicate, string Missing, string InUse);

public abstract class ReferenceList<T>(OttomanDbContext db, ReferenceMessages text) : IReferenceList
    where T : class, IReferenceEntry, new()
{
    protected OttomanDbContext Db => db;

    /// <summary>How many records point at each of these entries (entries nothing uses may be left out).</summary>
    protected abstract Task<Dictionary<int, int>> UsedAsync(IReadOnlyList<int> ids, CancellationToken ct);

    public async Task<PagedResult<ReferenceDto>> ListAsync(PageQuery page, CancellationToken ct)
    {
        var set = db.Set<T>().AsNoTracking();
        var total = await set.CountAsync(ct);
        var rows = await set.OrderBy(x => x.Name).ThenBy(x => x.Id).Skip(page.Skip).Take(page.SafePageSize).ToListAsync(ct);
        var used = await UsedAsync(rows.Select(x => x.Id).ToList(), ct);
        return new PagedResult<ReferenceDto>(rows.Select(x => new ReferenceDto(x.Id, x.Name, used.GetValueOrDefault(x.Id))).ToList(), total);
    }

    public async Task<Result<ReferenceDto>> AddAsync(string name, CancellationToken ct)
    {
        var clean = name.Trim();
        if (await db.Set<T>().AnyAsync(x => x.Name == clean, ct)) return Result<ReferenceDto>.Conflict(text.Duplicate);
        var entry = new T { Name = clean };
        db.Set<T>().Add(entry);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Result<ReferenceDto>.Conflict(text.Duplicate); } // added at the same moment
        return Result<ReferenceDto>.Ok(new ReferenceDto(entry.Id, entry.Name, 0));
    }

    public async Task<Result<ReferenceDto>> UpdateAsync(int id, string name, CancellationToken ct)
    {
        var clean = name.Trim();
        var entry = await db.Set<T>().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entry is null) return Result<ReferenceDto>.NotFound(text.Missing);
        if (await db.Set<T>().AnyAsync(x => x.Id != id && x.Name == clean, ct)) return Result<ReferenceDto>.Conflict(text.Duplicate);
        entry.Name = clean;
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Result<ReferenceDto>.Conflict(text.Duplicate); }
        return Result<ReferenceDto>.Ok(new ReferenceDto(id, clean, (await UsedAsync([id], ct)).GetValueOrDefault(id)));
    }

    public async Task<Result<bool>> DeleteAsync(int id, CancellationToken ct)
    {
        var entry = await db.Set<T>().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entry is null) return Result<bool>.NotFound(text.Missing);
        if ((await UsedAsync([id], ct)).GetValueOrDefault(id) > 0) return Result<bool>.Conflict(text.InUse);
        db.Set<T>().Remove(entry);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Result<bool>.Conflict(text.InUse); } // taken into use at the same moment
        return Result<bool>.Ok(true);
    }
}

public class ServiceCategories(OttomanDbContext db) : ReferenceList<ServiceCategory>(db, new ReferenceMessages(
    "Ta kategorija već postoji.", "Kategorija nije pronađena.", "Kategorija se ne može obrisati dok je koriste usluge.")),
    IServiceCategories
{
    protected override Task<Dictionary<int, int>> UsedAsync(IReadOnlyList<int> ids, CancellationToken ct) =>
        Db.ServiceCategoryLinks.Where(x => ids.Contains(x.CategoryId))
            .GroupBy(x => x.CategoryId).Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count, ct);
}

public class Cities(OttomanDbContext db) : ReferenceList<City>(db, new ReferenceMessages(
    "Taj grad već postoji.", "Grad nije pronađen.", "Grad se ne može obrisati jer ga koriste korisnici ili narudžbe.")),
    ICities
{
    protected override async Task<Dictionary<int, int>> UsedAsync(IReadOnlyList<int> ids, CancellationToken ct)
    {
        var orders = await Db.Orders.Where(x => x.DeliveryCityId != null && ids.Contains(x.DeliveryCityId.Value))
            .GroupBy(x => x.DeliveryCityId!.Value).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        var people = await Db.Users.Where(x => ids.Contains(x.CityId))
            .GroupBy(x => x.CityId).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);
        return orders.Concat(people).GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.Sum(x => x.Count));
    }
}
