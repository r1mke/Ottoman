namespace Ottoman.Domain.Orders;

/// <summary>Where a delivered order goes.</summary>
public readonly record struct DeliveryAddress(string Address, string City, string Phone);

/// <summary>
/// Pure rules for how an order reaches the client. Pickup in the salon needs nothing more; a delivery needs a street
/// address, a city and a phone for the courier. The server keeps only what the chosen method needs.
/// </summary>
public static class DeliveryRules
{
    public const int MinAddressLength = 5;
    public const int MaxAddressLength = 200;
    public const int MinCityLength = 2;
    public const int MaxCityLength = 80;

    public static string? AddressProblem(string? address)
    {
        var a = address?.Trim() ?? "";
        if (a.Length < MinAddressLength) return "Unesite adresu za dostavu (ulica i broj).";
        return a.Length > MaxAddressLength ? $"Adresa može imati najviše {MaxAddressLength} znakova." : null;
    }

    public static string? CityProblem(string? city)
    {
        var c = city?.Trim() ?? "";
        if (c.Length < MinCityLength) return "Unesite grad za dostavu.";
        return c.Length > MaxCityLength ? $"Grad može imati najviše {MaxCityLength} znakova." : null;
    }

    /// <summary>
    /// What is saved with the order: the trimmed address for a delivery, nothing for pickup (an address sent along with
    /// a pickup order is ignored). Returns the error text instead when a delivery lacks something.
    /// </summary>
    public static (DeliveryAddress? Address, string? Error) Resolve(
        FulfilmentType fulfilment, string? address, string? city, string? phone)
    {
        if (fulfilment != FulfilmentType.Delivery) return (null, null);
        var problem = AddressProblem(address) ?? CityProblem(city)
                      ?? (string.IsNullOrWhiteSpace(phone) ? "Unesite broj telefona za dostavu." : null);
        return problem is not null
            ? (null, problem)
            : (new DeliveryAddress(address!.Trim(), city!.Trim(), phone!.Trim()), null);
    }

    /// <summary>"Preuzimanje u salonu" or "Dostava na adresu ..." — how the order is described to people.</summary>
    public static string Describe(FulfilmentType fulfilment, string? address, string? city) =>
        fulfilment == FulfilmentType.Delivery
            ? $"dostava na adresu {address}, {city}"
            : "preuzimanje u salonu";
}
