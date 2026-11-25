using System.Net;
using FluentAssertions;
using Ottoman.Domain;

namespace Ottoman.Api.IntegrationTests;

/// <summary>Every list search is held to the same length as the apps' search fields.</summary>
[Collection("api")]
public class SearchLengthTests(ApiFixture api)
{
    [Theory]
    [InlineData("/api/v1/reviews/all")]
    [InlineData("/api/v1/products")]
    [InlineData("/api/v1/services")]
    [InlineData("/api/v1/clients")]
    public async Task A_search_longer_than_the_limit_is_a_400_and_the_limit_itself_works(string path)
    {
        var admin = api.CreateClient().As(await api.CreateClient().LoginOk(ApiFixture.AdminEmail, ApiFixture.AdminPassword));

        var ok = await admin.GetAsync($"{path}?search={new string('a', FieldLimits.Search)}");
        ok.StatusCode.Should().Be(HttpStatusCode.OK);

        var tooLong = await admin.GetAsync($"{path}?search={new string('a', FieldLimits.Search + 1)}");
        tooLong.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await tooLong.Content.ReadAsStringAsync()).Should().Contain($"Pretraga može imati najviše {FieldLimits.Search} znakova.");
    }
}
