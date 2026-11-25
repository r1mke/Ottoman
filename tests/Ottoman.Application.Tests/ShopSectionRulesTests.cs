using FluentAssertions;
using Ottoman.Application.Shop;

namespace Ottoman.Application.Tests;

public class ShopSectionRulesTests
{
    private static readonly ShopTileDto[] All =
    [
        new(1, "Pomade", 10, null), new(2, "Brada", 8, null), new(3, "Šamponi", 5, null),
    ];

    [Fact]
    public void A_single_category_is_shown_instead_of_an_empty_block() =>
        ShopSectionRules.PickTiles([], 6, [All[0]]).Select(t => t.Id).Should().Equal(1);

    [Fact]
    public void An_odd_number_of_tiles_keeps_the_last_one() =>
        ShopSectionRules.PickTiles([], 6, All).Should().HaveCount(3);

    [Fact]
    public void The_automatic_block_takes_the_first_ones_up_to_its_limit() =>
        ShopSectionRules.PickTiles([], 2, All).Select(t => t.Id).Should().Equal(1, 2);

    [Fact]
    public void Hand_picked_tiles_keep_their_order_and_drop_those_without_products() =>
        ShopSectionRules.PickTiles([3, 99, 1], 6, All).Select(t => t.Id).Should().Equal(3, 1);
}
