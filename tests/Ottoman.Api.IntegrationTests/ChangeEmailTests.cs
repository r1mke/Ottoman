using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Ottoman.Application.Auth;
using Ottoman.Infrastructure.Persistence;

namespace Ottoman.Api.IntegrationTests;

[Collection("api")]
public class ChangeEmailTests(ApiFixture api)
{
    private const string Url = "/api/v1/me/change-email";

    private async Task<(HttpClient Http, string Email, string Id)> NewClient()
    {
        var email = TestClient.UniqueEmail("mail");
        (await api.CreateClient().Register(email)).IsSuccessStatusCode.Should().BeTrue();
        var auth = await api.CreateClient().LoginOk(email, TestClient.StrongPassword);
        return (api.CreateClient().As(auth), email, auth.User.Id);
    }

    private async Task<List<string>> Events(string type, string userId)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<OttomanDbContext>();
        return await db.Set<Ottoman.Domain.Entities.OutboxMessage>().AsNoTracking()
            .Where(o => o.Type == type && o.PayloadJson.Contains(userId)).Select(o => o.PayloadJson).ToListAsync();
    }

    [Fact]
    public async Task A_client_changes_the_address_signs_in_with_it_and_both_addresses_are_told()
    {
        var (http, old, id) = await NewClient();
        var next = TestClient.UniqueEmail("novi");

        (await http.PostAsJsonAsync(Url, new ChangeEmailRequest(next, TestClient.StrongPassword)))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await http.GetFromJsonAsync<UserDto>("/api/v1/me"))!.Email.Should().BeEquivalentTo(next);
        (await api.CreateClient().LoginOk(next, TestClient.StrongPassword)).User.Id.Should().Be(id);
        (await api.CreateClient().Login(old, TestClient.StrongPassword)).IsSuccessStatusCode.Should().BeFalse();
        (await Events("EmailChanged", id)).Single().ToLowerInvariant().Should()
            .Contain(old.ToLowerInvariant()).And.Contain(next.ToLowerInvariant());
    }

    [Fact]
    public async Task A_wrong_password_a_taken_or_the_same_address_change_nothing()
    {
        var (http, mine, id) = await NewClient();
        var (_, theirs, _) = await NewClient();

        foreach (var request in new[]
                 {
                     new ChangeEmailRequest(TestClient.UniqueEmail("x"), "Wrong_Pass9!"),
                     new ChangeEmailRequest(theirs, TestClient.StrongPassword),
                     new ChangeEmailRequest(mine, TestClient.StrongPassword),
                     new ChangeEmailRequest("nije-adresa", TestClient.StrongPassword),
                 })
            (await http.PostAsJsonAsync(Url, request)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await http.GetFromJsonAsync<UserDto>("/api/v1/me"))!.Email.Should().BeEquivalentTo(mine);
        (await Events("EmailChanged", id)).Should().BeEmpty();
    }

    [Fact]
    public async Task Staff_cannot_use_it_and_nobody_signed_out_can()
    {
        var admin = api.CreateClient().As(await api.CreateClient().LoginOk(ApiFixture.AdminEmail, ApiFixture.AdminPassword));
        var request = new ChangeEmailRequest(TestClient.UniqueEmail("staff"), ApiFixture.AdminPassword);

        (await admin.PostAsJsonAsync(Url, request)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await api.CreateClient().PostAsJsonAsync(Url, request)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Changing_the_password_queues_a_notice()
    {
        var (http, _, id) = await NewClient();

        (await http.PostAsJsonAsync("/api/v1/me/change-password",
            new ChangePasswordRequest(TestClient.StrongPassword, "Druga_Lozinka1!"))).EnsureSuccessStatusCode();

        (await Events("PasswordChanged", id)).Single().Should().Contain("Self");
    }
}
