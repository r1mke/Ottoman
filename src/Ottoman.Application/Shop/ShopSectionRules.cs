namespace Ottoman.Application.Shop;

/// <summary>Pure rules for what the shop's front-page blocks show (no database: easy to test).</summary>
public static class ShopSectionRules
{
    /// <summary>
    /// The tiles a category or brand block shows: the admin's picks in their order, or else the first
    /// <paramref name="maxItems"/> of <paramref name="all"/> (the busiest first). Only tiles that have products are in
    /// <paramref name="all"/>, so a pick without products drops out. Every valid tile is returned, also when their
    /// number is odd: the app lets the last row of its two-column grid hold a single card.
    /// </summary>
    /// <summary>A product of a section as the list page needs it to search, sort and page.</summary>
    public readonly record struct ListedProduct(int Id, string Name, string? Brand, decimal PayPrice);

    /// <summary>
    /// One page of a section's products, computed over the WHOLE set the section resolves to (not a capped preview).
    /// <paramref name="inSectionOrder"/> holds those products in the section's own order; a search term matches the
    /// name or the brand (case and Bosnian letters ignored); <paramref name="sort"/> null keeps the section's order.
    /// Returns the ids of the page and how many products match in total.
    /// </summary>
    public static (IReadOnlyList<int> PageIds, int Total) Page(
        IReadOnlyList<ListedProduct> inSectionOrder, string? search, ProductSort? sort, int skip, int take)
    {
        var term = Fold(search?.Trim() ?? "");
        IEnumerable<ListedProduct> rows = term.Length == 0
            ? inSectionOrder
            : inSectionOrder.Where(p => Fold(p.Name).Contains(term, StringComparison.Ordinal)
                                        || Fold(p.Brand ?? "").Contains(term, StringComparison.Ordinal));
        rows = sort switch
        {
            ProductSort.Name => rows.OrderBy(p => Fold(p.Name), StringComparer.Ordinal).ThenBy(p => p.Id),
            ProductSort.PriceAsc => rows.OrderBy(p => p.PayPrice).ThenBy(p => p.Id),
            ProductSort.PriceDesc => rows.OrderByDescending(p => p.PayPrice).ThenBy(p => p.Id),
            ProductSort.Newest => rows.OrderByDescending(p => p.Id),
            _ => rows,
        };
        var all = rows.ToList();
        return (all.Skip(skip).Take(take).Select(p => p.Id).ToList(), all.Count);
    }

    /// <summary>Lower case without č ć ž š đ, so "sampon" finds "Šampon".</summary>
    public static string Fold(string s)
    {
        var chars = s.ToLowerInvariant().ToCharArray();
        for (var i = 0; i < chars.Length; i++)
            chars[i] = chars[i] switch { 'č' or 'ć' => 'c', 'ž' => 'z', 'š' => 's', 'đ' => 'd', _ => chars[i] };
        return new string(chars);
    }

    public static List<ShopTileDto> PickTiles(IReadOnlyList<int> pickedIds, int maxItems, IReadOnlyList<ShopTileDto> all) =>
        pickedIds.Count > 0
            ? pickedIds.Select(id => all.FirstOrDefault(t => t.Id == id)).OfType<ShopTileDto>().ToList()
            : all.Take(maxItems).ToList();
}
