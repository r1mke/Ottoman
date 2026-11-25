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
    public static List<ShopTileDto> PickTiles(IReadOnlyList<int> pickedIds, int maxItems, IReadOnlyList<ShopTileDto> all) =>
        pickedIds.Count > 0
            ? pickedIds.Select(id => all.FirstOrDefault(t => t.Id == id)).OfType<ShopTileDto>().ToList()
            : all.Take(maxItems).ToList();
}
