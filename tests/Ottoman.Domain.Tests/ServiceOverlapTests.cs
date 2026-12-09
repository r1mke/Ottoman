using FluentAssertions;
using Ottoman.Domain.Catalog;

namespace Ottoman.Domain.Tests;

public class ServiceOverlapTests
{
    // 1 haircut, 2 long hair, 3 haircut & beard, 4 beard, 5 without a category. Categories: 10 hair, 20 beard.
    private static readonly Dictionary<int, IReadOnlyList<int>> Of = new()
    {
        [1] = [10],
        [2] = [10],
        [3] = [10, 20],
        [4] = [20],
    };

    [Theory]
    [InlineData(1, 2, 10)]
    [InlineData(1, 3, 10)]
    [InlineData(2, 3, 10)]
    [InlineData(4, 3, 20)]
    public void Two_services_of_one_category_cannot_be_booked_together(int a, int b, int category) =>
        ServiceOverlap.Find([a, b], Of).Should().Be((a, b, category));

    [Theory]
    [InlineData(1, 4)]
    [InlineData(2, 4)]
    [InlineData(3, 5)]
    [InlineData(5, 5)]
    public void One_service_per_category_is_fine(int a, int b) => ServiceOverlap.Find([a, b], Of).Should().BeNull();
}
