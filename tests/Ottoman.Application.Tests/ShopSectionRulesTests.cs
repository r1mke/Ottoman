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

    private static readonly ShopSectionRules.ListedProduct[] Section =
    [
        new(5, "Vosak mat", "Dandy", 12m), new(2, "Šampon za bradu", "Reuzel", 5m), new(9, "Ulje", "Dandy", 20m),
    ];

    [Fact]
    public void Pages_are_counted_over_the_whole_section_in_its_own_order()
    {
        var (ids, total) = ShopSectionRules.Page(Section, null, null, skip: 2, take: 2);
        ids.Should().Equal(9);
        total.Should().Be(3);
    }

    [Fact]
    public void The_search_ignores_case_and_bosnian_letters_and_looks_at_the_brand_too()
    {
        ShopSectionRules.Page(Section, "SAMPON", null, 0, 20).PageIds.Should().Equal(2);
        ShopSectionRules.Page(Section, "dandy", null, 0, 20).PageIds.Should().Equal(5, 9);
        ShopSectionRules.Page(Section, "nema", null, 0, 20).Total.Should().Be(0);
    }

    [Fact]
    public void Sorting_applies_to_the_whole_set_before_paging()
    {
        ShopSectionRules.Page(Section, null, ProductSort.PriceDesc, 0, 1).PageIds.Should().Equal(9);
        ShopSectionRules.Page(Section, null, ProductSort.PriceAsc, 0, 3).PageIds.Should().Equal(2, 5, 9);
        ShopSectionRules.Page(Section, null, ProductSort.Name, 0, 3).PageIds.Should().Equal(2, 9, 5);
    }

    [Fact]
    public void Hand_picked_tiles_keep_their_order_and_drop_those_without_products() =>
        ShopSectionRules.PickTiles([3, 99, 1], 6, All).Select(t => t.Id).Should().Equal(3, 1);
}
