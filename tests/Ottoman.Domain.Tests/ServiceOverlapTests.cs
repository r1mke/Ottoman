using FluentAssertions;
using Ottoman.Domain.Catalog;

namespace Ottoman.Domain.Tests;

public class ServiceOverlapTests
{
    // 2 = "Šišanje & brada" contains 1 = "Šišanje" and 3 = "Brada"; 4 = "Paket" contains 2.
    private static readonly Dictionary<int, IReadOnlyList<int>> Map = new() { [2] = [1, 3], [4] = [2] };

    [Fact]
    public void A_combination_and_a_service_it_contains_are_refused() =>
        ServiceOverlap.Find([1, 2], Map).Should().Be((2, 1));

    [Fact]
    public void The_order_of_the_choice_does_not_matter() =>
        ServiceOverlap.Find([3, 1, 2], Map).Should().NotBeNull();

    [Fact]
    public void Unrelated_services_and_a_lone_combination_are_fine()
    {
        ServiceOverlap.Find([1, 3], Map).Should().BeNull();
        ServiceOverlap.Find([2], Map).Should().BeNull();
        ServiceOverlap.Find([1, 5], Map).Should().BeNull();
    }

    [Fact]
    public void Containing_through_another_combination_counts() =>
        ServiceOverlap.Find([4, 1], Map).Should().Be((4, 1));

    [Fact]
    public void A_service_cannot_end_up_containing_itself()
    {
        ServiceOverlap.WouldLoop(1, [1], Map).Should().BeTrue();
        ServiceOverlap.WouldLoop(1, [2], Map).Should().BeTrue("2 already contains 1");
        ServiceOverlap.WouldLoop(3, [4], Map).Should().BeTrue("4 contains 2 which contains 3");
        ServiceOverlap.WouldLoop(5, [1, 2], Map).Should().BeFalse();
    }

    [Fact]
    public void A_cycle_in_the_data_does_not_hang()
    {
        var cyclic = new Dictionary<int, IReadOnlyList<int>> { [1] = [2], [2] = [1] };
        ServiceOverlap.Contained(1, cyclic).Should().BeEquivalentTo(new[] { 2 });
    }
}
