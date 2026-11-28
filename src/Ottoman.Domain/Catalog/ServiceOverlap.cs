namespace Ottoman.Domain.Catalog;

/// <summary>
/// A combined service ("Šišanje &amp; brada") includes simpler ones. Booking both the combination and something it already
/// contains would charge for the same work twice, so such a choice is refused. Pure: no database.
/// </summary>
public static class ServiceOverlap
{
    /// <summary>Everything a service contains, directly or through other combinations (never the service itself).</summary>
    public static HashSet<int> Contained(int serviceId, IReadOnlyDictionary<int, IReadOnlyList<int>> includes)
    {
        var seen = new HashSet<int>();
        var pending = new Stack<int>();
        pending.Push(serviceId);
        while (pending.Count > 0)
            if (includes.TryGetValue(pending.Pop(), out var direct))
                foreach (var id in direct)
                    if (id != serviceId && seen.Add(id)) pending.Push(id);
        return seen;
    }

    /// <summary>The first chosen combination that contains another chosen service, or null when the choice is sound.</summary>
    public static (int Combination, int Included)? Find(IReadOnlyCollection<int> chosen, IReadOnlyDictionary<int, IReadOnlyList<int>> includes)
    {
        foreach (var combo in chosen)
        {
            var inside = Contained(combo, includes);
            foreach (var other in chosen)
                if (other != combo && inside.Contains(other)) return (combo, other);
        }
        return null;
    }

    /// <summary>True when making <paramref name="included"/> part of <paramref name="serviceId"/> would make a service contain itself.</summary>
    public static bool WouldLoop(int serviceId, IReadOnlyCollection<int> included, IReadOnlyDictionary<int, IReadOnlyList<int>> includes) =>
        included.Any(i => i == serviceId || Contained(i, includes).Contains(serviceId));
}
