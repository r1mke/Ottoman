using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Ottoman.Application.Auth;
using Ottoman.Application.Catalog;

namespace Ottoman.Api.IntegrationTests;

/// <summary>Phone, street and city: required of every account, and the city comes from the list.</summary>
[Collection("api")]
public class ContactDetailsTests(ApiFixture api)
{
    private async Task<HttpClient> Admin() =>
        api.CreateClient().As(await api.CreateClient().LoginOk(ApiFixture.AdminEmail, ApiFixture.AdminPassword));

    [Fact]
    public async Task The_registration_form_gets_the_cities_without_signing_in_but_nothing_else()
    {
        var anon = api.CreateClient();

        var cities = await anon.GetFromJsonAsync<List<ReferenceDto>>("/api/v1/auth/register/cities");

        cities.Should().Contain(c => c.Name == "Sarajevo").And.OnlyContain(c => c.InUse == 0);
        (await anon.GetAsync("/api/v1/cities")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(null, "Testna 1", 1)]
    [InlineData("061 123 456", null, 1)]
    [InlineData("061 123 456", "Ul", 1)]
    [InlineData("061 123 456", "Testna 1", null)]
    [InlineData("061 123 456", "Testna 1", 999999)]
    public async Task Registration_needs_a_phone_a_street_and_a_listed_city(string? phone, string? address, int? cityId)
    {
        var res = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(
            "Ana", "Anić", TestClient.UniqueEmail(), phone, TestClient.StrongPassword, address, cityId));

        res.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task The_profile_shows_the_city_and_cannot_be_emptied()
    {
        var (_, auth) = await api.CreateClient().NewClient();
        var client = api.CreateClient().As(auth);
        auth.User.CityName.Should().Be("Sarajevo");
        auth.User.Address.Should().Be("Testna 1");

        var changed = await client.PutAsJsonAsync("/api/v1/me",
            new UpdateProfileRequest("Ana", "Anić", "062 111 222", " Titova 5 ", 2));
        var me = (await changed.Content.ReadFromJsonAsync<UserDto>())!;
        (me.Address, me.CityId, me.Phone).Should().Be(("Titova 5", 2, "062 111 222"));

        foreach (var bad in new[]
                 {
                     new UpdateProfileRequest("Ana", "Anić", "", "Titova 5", 2),
                     new UpdateProfileRequest("Ana", "Anić", "062 111 222", "", 2),
                     new UpdateProfileRequest("Ana", "Anić", "062 111 222", "Titova 5", null),
                     new UpdateProfileRequest("Ana", "Anić", "062 111 222", "Titova 5", 999999),
                 })
            (await client.PutAsJsonAsync("/api/v1/me", bad)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_city_people_live_in_cannot_be_deleted()
    {
        var admin = await Admin();
        var added = await admin.PostAsJsonAsync("/api/v1/cities", new ReferenceRequest($"Selo {Guid.NewGuid():N}"[..16]));
        var city = (await added.Content.ReadFromJsonAsync<ReferenceDto>())!;
        var email = TestClient.UniqueEmail();
        (await api.CreateClient().PostAsJsonAsync("/api/v1/auth/register", new RegisterRequest(
            "Ana", "Anić", email, "061 123 456", TestClient.StrongPassword, "Testna 1", city.Id))).EnsureSuccessStatusCode();

        (await admin.DeleteAsync($"/api/v1/cities/{city.Id}")).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }
}
