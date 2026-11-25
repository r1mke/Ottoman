using FluentAssertions;
using Ottoman.Application.Common;
using Ottoman.Domain;

namespace Ottoman.Application.Tests;

public class SearchTextTests
{
    [Fact]
    public void A_search_may_be_empty_or_up_to_the_limit_after_trimming()
    {
        SearchText.Problem(null).Should().BeNull();
        SearchText.Problem("").Should().BeNull();
        SearchText.Problem(new string('a', FieldLimits.Search)).Should().BeNull();
        SearchText.Problem("  " + new string('a', FieldLimits.Search) + "  ").Should().BeNull();
    }

    [Fact]
    public void A_longer_search_is_refused_in_bosnian()
    {
        SearchText.Problem(new string('a', FieldLimits.Search + 1))
            .Should().Be($"Pretraga može imati najviše {FieldLimits.Search} znakova.");
    }
}
