namespace Ottoman.Domain.Catalog;

/// <summary>
/// One appointment takes at most one service of each category: two haircuts, or a haircut together with a combination
/// that already has one, would charge for the same work twice. Pure: no database.
/// </summary>
public static class ServiceOverlap
{
    /// <summary>The first two chosen services that share a category, or null when the choice is sound.</summary>
    public static (int First, int Second, int Category)? Find(
        IReadOnlyCollection<int> chosen, IReadOnlyDictionary<int, IReadOnlyList<int>> categoriesOf)
    {
        var taken = new Dictionary<int, int>(); // category -> the service that has it
        foreach (var service in chosen.Distinct())
        {
            if (!categoriesOf.TryGetValue(service, out var categories)) continue;
            foreach (var category in categories)
            {
                if (taken.TryGetValue(category, out var other)) return (other, service, category);
                taken[category] = service;
            }
        }
        return null;
    }
}
