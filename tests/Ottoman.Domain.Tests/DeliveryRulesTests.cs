using FluentAssertions;
using Ottoman.Domain.Orders;

namespace Ottoman.Domain.Tests;

public class DeliveryRulesTests
{
    [Fact]
    public void Pickup_needs_nothing_and_keeps_no_address()
    {
        var (address, error) = DeliveryRules.Resolve(FulfilmentType.Pickup, "Ferhadija 12", 1, "061 123 456");
        address.Should().BeNull();
        error.Should().BeNull();
    }

    [Fact]
    public void A_delivery_keeps_the_trimmed_address()
    {
        var (address, error) = DeliveryRules.Resolve(FulfilmentType.Delivery, "  Ferhadija 12 ", 1, "061 123 456 ");
        error.Should().BeNull();
        address.Should().Be(new DeliveryAddress("Ferhadija 12", 1, "061 123 456"));
    }

    [Theory]
    [InlineData(null, 1, "061 123 456", "adresu")]
    [InlineData("Ul", 1, "061 123 456", "adresu")]
    [InlineData("Ferhadija 12", null, "061 123 456", "grad")]
    [InlineData("Ferhadija 12", 0, "061 123 456", "grad")]
    [InlineData("Ferhadija 12", 1, "", "telefona")]
    public void A_delivery_without_address_city_or_phone_says_what_is_missing(string? a, int? c, string? p, string word)
    {
        var (address, error) = DeliveryRules.Resolve(FulfilmentType.Delivery, a, c, p);
        address.Should().BeNull();
        error.Should().Contain(word);
    }

    [Fact]
    public void An_overlong_address_is_refused() =>
        DeliveryRules.AddressProblem(new string('a', DeliveryRules.MaxAddressLength + 1)).Should().NotBeNull();
}
